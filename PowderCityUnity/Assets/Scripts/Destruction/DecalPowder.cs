// DecalPowder —— 粉末切口 / 粉尘贴花（Quad 贴片 + 对象池）
//
// 为什么不用 URP DecalProjector：移动端 Screen-Space Decal 有额外 RT 开销，
// 且手写 Shader 与 URP Decal 管线的匹配容易踩坑。
// 这里用最稳的方案：在命中点贴一张微偏移的 Quad（沿法线偏移 1cm），
// 透明混合、噪声边缘、寿命末段淡出。效果对「粉末切口」足够，性能最好。
using System.Collections.Generic;
using UnityEngine;

namespace PowderCity
{
    public class DecalPowder : MonoBehaviour
    {
        public static DecalPowder Instance { get; private set; }

        [Header("贴花材质（Shader: PowderCity/DecalPowder）")]
        public Material bladeDecalMat;    // 刀口：细长粉化切口
        public Material bulletDecalMat;   // 子弹：小圆粉点
        public Material blastDecalMat;    // 爆炸：大粉斑
        public Material dustDecalMat;     // 地面 / 墙面浮尘

        [Header("池配置")]
        public int maxDecals = 48;
        public float defaultLife = 22f;
        public float fadeStart = 0.7f;     // 寿命 70% 之后再淡出
        public float surfaceOffset = 0.012f; // 沿法线偏移（防 Z-fighting）

        [Header("默认尺寸（米）")]
        public float bulletSize = 0.16f;
        public float bladeWidth = 0.08f;
        public float blastSize = 2.2f;

        class Entry
        {
            public GameObject go;
            public Transform tr;
            public MeshRenderer mr;
            public Material instMat;
            public float life;
            public float age;
            public bool active;
        }

        readonly List<Entry> _pool = new List<Entry>();
        int _cursor;
        static Mesh _quad;

        static readonly int ColorID = Shader.PropertyToID("_DecalColor");
        static readonly int AlphaID = Shader.PropertyToID("_DecalAlpha");

        void Awake()
        {
            Instance = this;
            if (_quad == null) _quad = BuildQuad();
        }

        static Mesh BuildQuad()
        {
            var m = new Mesh();
            m.name = "PowderDecalQuad";
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0),
                new Vector3(-0.5f,  0.5f, 0), new Vector3(0.5f,  0.5f, 0)
            };
            m.uv = new[]
            {
                new Vector2(0,0), new Vector2(1,0), new Vector2(0,1), new Vector2(1,1)
            };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.RecalculateBounds();
            return m;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < _pool.Count; i++)
            {
                var e = _pool[i];
                if (!e.active || e.go == null) continue;
                e.age += dt;
                float t = e.age / Mathf.Max(0.01f, e.life);
                if (t >= 1f)
                {
                    e.active = false;
                    e.go.SetActive(false);
                    continue;
                }
                if (t > fadeStart && e.instMat != null)
                {
                    float a = 1f - (t - fadeStart) / (1f - fadeStart);
                    e.instMat.SetFloat(AlphaID, a);
                }
            }
        }

        // ================= 对外 API =================

        /// <summary>刀口：沿墙面切线方向贴一条细长粉末切口</summary>
        public void SpawnSlice(Vector3 point, Vector3 normal, Vector3 tangent, float width, float length,
            PowderMaterial material)
        {
            Vector3 up = tangent.sqrMagnitude > 0.001f ? tangent.normalized : Vector3.up;
            Vector3 n = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            // Quad 的本地 +Z 朝向 n，本地 +Y 沿切线（切口方向）
            Quaternion q = Quaternion.LookRotation(n, up);
            SpawnQuad(bladeDecalMat, point + n * surfaceOffset, q, new Vector3(width, length, 1f),
                defaultLife, ColorOf(material));
        }

        /// <summary>子弹 / 颗粒命中点</summary>
        public void SpawnBulletMark(Vector3 point, Vector3 normal, float size, PowderMaterial material)
        {
            Vector3 n = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            Quaternion q = Quaternion.LookRotation(n, Vector3.up);
            SpawnQuad(bulletDecalMat, point + n * surfaceOffset, q,
                new Vector3(size, size, 1f), defaultLife * 0.8f, ColorOf(material));
        }

        /// <summary>爆炸 / 大范围粉斑（法线朝上贴地，或贴在墙面）</summary>
        public void SpawnBlastMark(Vector3 point, Vector3 normal, float size, PowderMaterial material)
        {
            Vector3 n = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            Quaternion q = Quaternion.LookRotation(n, Vector3.up);
            SpawnQuad(blastDecalMat, point + n * surfaceOffset, q,
                new Vector3(size, size, 1f), defaultLife * 1.4f, ColorOf(material));
        }

        /// <summary>地面粉末堆积</summary>
        public void SpawnGroundDust(Vector3 point, float radius, PowderMaterial material)
        {
            Quaternion q = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            SpawnQuad(dustDecalMat, point + Vector3.up * surfaceOffset, q,
                new Vector3(radius * 2f, radius * 2f, 1f), defaultLife * 2.5f, ColorOf(material));
        }

        // ================= 内部池 =================
        void SpawnQuad(Material mat, Vector3 pos, Quaternion rot, Vector3 scale, float life, Color tint)
        {
            if (mat == null) return;

            Entry e = GetFree();
            if (e.go == null)
            {
                e.go = new GameObject("Decal_" + mat.name);
                e.go.transform.SetParent(transform, false);
                e.tr = e.go.transform;
                var mf = e.go.AddComponent<MeshFilter>();
                mf.sharedMesh = _quad;
                e.mr = e.go.AddComponent<MeshRenderer>();
                e.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                e.mr.receiveShadows = false;
            }

            e.go.SetActive(true);
            e.tr.position = pos;
            e.tr.rotation = rot;
            e.tr.localScale = scale;

            if (e.instMat != null) Destroy(e.instMat);
            e.instMat = new Material(mat);
            e.instMat.SetColor(ColorID, tint);
            e.instMat.SetFloat(AlphaID, 1f);
            e.mr.sharedMaterial = e.instMat;

            e.life = life;
            e.age = 0f;
            e.active = true;
        }

        Entry GetFree()
        {
            // 1) 找空闲或已过期的
            for (int i = 0; i < _pool.Count; i++)
            {
                int idx = (_cursor + i) % _pool.Count;
                var en = _pool[idx];
                if (!en.active || en.age >= en.life)
                {
                    _cursor = (idx + 1) % _pool.Count;
                    return en;
                }
            }
            // 2) 新建
            if (_pool.Count < maxDecals)
            {
                var e = new Entry();
                _pool.Add(e);
                return e;
            }
            // 3) 池满：覆盖最旧的
            int oldest = 0;
            float best = -1f;
            for (int i = 0; i < _pool.Count; i++)
            {
                float t = _pool[i].age / Mathf.Max(0.01f, _pool[i].life);
                if (t > best) { best = t; oldest = i; }
            }
            return _pool[oldest];
        }

        public static Color ColorOf(PowderMaterial m)
        {
            switch (m)
            {
                case PowderMaterial.Glass: return new Color(0.78f, 0.88f, 0.95f);
                case PowderMaterial.Steel: return new Color(0.42f, 0.40f, 0.38f);
                case PowderMaterial.Tile:  return new Color(0.86f, 0.84f, 0.78f);
                case PowderMaterial.Powder:return new Color(0.80f, 0.78f, 0.72f);
                case PowderMaterial.Wood:  return new Color(0.62f, 0.46f, 0.30f);
                default:                   return new Color(0.72f, 0.70f, 0.66f);
            }
        }
    }
}
