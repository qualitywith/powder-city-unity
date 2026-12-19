// PowderParticleSystem —— 移动端 GPU 粒子池：粉尘 / 碎粒 / 粉末堆积
// 三类粒子：
//   1) 体积粉尘（BigPuff）：大尺寸、半透明、慢扩散、受光（用 URP 粒子 Lit/Unlit 材质）
//   2) 细颗粒（Grit）：小颗粒受重力，会落地
//   3) 落地粉末（GroundDust）：贴地扩散的扁平粉尘层
// 用对象池管理 ParticleSystem，避免运行时 Instantiate 卡顿。
using System.Collections.Generic;
using UnityEngine;

namespace PowderCity
{
    public class PowderParticleSystem : MonoBehaviour
    {
        public static PowderParticleSystem Instance { get; private set; }

        [Header("粒子预制体（ParticleSystem 预制体）")]
        public ParticleSystem puffPrefab;       // 体积粉尘（Burst 发射）
        public ParticleSystem gritPrefab;       // 细碎颗粒
        public ParticleSystem groundDustPrefab; // 贴地粉尘
        public ParticleSystem sparkPrefab;      // 金属火花（可选）

        [Header("池上限（移动端）")]
        public int maxPuffs = 40;
        public int maxGrits = 30;
        public int maxGroundDusts = 16;
        public int maxSparks = 12;

        [Header("材质颜色")]
        public Color concreteColor = new Color(0.72f, 0.70f, 0.66f);
        public Color glassColor = new Color(0.78f, 0.88f, 0.95f);
        public Color steelColor = new Color(0.42f, 0.40f, 0.38f);
        public Color tileColor = new Color(0.86f, 0.84f, 0.78f);
        public Color woodColor = new Color(0.62f, 0.46f, 0.30f);

        [Header("全局限流")]
        [Tooltip("每帧最多触发的粉尘发射次数")]
        public int burstsPerFrame = 6;
        [Tooltip("世界空间粉尘浓度（0-1），用于镜头粉尘遮罩")]
        public float worldDustDensity = 0f;

        class PSItem
        {
            public ParticleSystem ps;
            public float age;
            public float life;     // 最长复用时间，用来自动回收
        }

        readonly List<PSItem> _puffPool = new List<PSItem>();
        readonly List<PSItem> _gritPool = new List<PSItem>();
        readonly List<PSItem> _groundPool = new List<PSItem>();
        readonly List<PSItem> _sparkPool = new List<PSItem>();
        int _puffCursor, _gritCursor, _groundCursor, _sparkCursor;
        int _burstBudget;

        public int ActivePuffCount { get { int n = 0; foreach (var p in _puffPool) if (p.ps.isPlaying) n++; return n; } }
        public int PoolCount => _puffPool.Count + _gritPool.Count + _groundPool.Count + _sparkPool.Count;

        void Awake()
        {
            Instance = this;
        }

        void Update()
        {
            _burstBudget = burstsPerFrame;
            float dt = Time.deltaTime;
            TickPool(_puffPool, dt);
            TickPool(_gritPool, dt);
            TickPool(_groundPool, dt);
            TickPool(_sparkPool, dt);
            // 粉尘浓度缓慢衰减
            worldDustDensity = Mathf.MoveTowards(worldDustDensity, 0f, 0.05f * dt);
        }

        void TickPool(List<PSItem> pool, float dt)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                var it = pool[i];
                if (it.ps == null) continue;
                it.age += dt;
                if (it.ps.isPlaying && it.age > it.life)
                {
                    it.ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        // ---------------- 对外 API ----------------

        /// <summary>粉末化爆发：一次命中点的完整粉尘反馈</summary>
        public void SpawnPowderBurst(Vector3 pos, Vector3 normal, float radius, PowderMaterial material, float strength)
        {
            if (_burstBudget <= 0) return;
            _burstBudget--;

            Color c = ColorOf(material);
            worldDustDensity = Mathf.Clamp01(worldDustDensity + radius * strength * 0.18f);

            // 1) 体积粉尘（核心，2~3 团）
            SpawnPuff(pos, normal, radius * 2.2f, c, strength);
            if (radius > 0.5f)
            {
                SpawnPuff(pos + Random.insideUnitSphere * radius * 0.6f, normal, radius * 3.0f, c, strength * 0.8f);
            }

            // 2) 细碎颗粒（10~30 个，朝法线外侧飞溅）
            int grits = Mathf.Clamp(Mathf.RoundToInt(radius * 24f * strength) + 6, 6, 36);
            SpawnGrit(pos, normal, grits, radius, c, strength);

            // 3) 贴地粉尘（爆炸时更明显）
            if (radius > 0.8f)
            {
                SpawnGroundDust(new Vector3(pos.x, Mathf.Max(0.05f, pos.y - 0.3f), pos.z), radius * 3.0f, c);
            }

            // 4) 金属火花
            if (material == PowderMaterial.Steel && _burstBudget > 0)
            {
                _burstBudget--;
                SpawnSpark(pos, normal);
            }
        }

        /// <summary>刀口：一条很窄的粉尘线</summary>
        public void SpawnSliceDust(Vector3 from, Vector3 to, PowderMaterial material, float strength)
        {
            Color c = ColorOf(material);
            Vector3 mid = (from + to) * 0.5f;
            Vector3 dir = (to - from).normalized;
            float len = Vector3.Distance(from, to);
            int count = Mathf.Clamp(Mathf.CeilToInt(len * 2.4f), 2, 6);
            for (int i = 0; i < count; i++)
            {
                if (_burstBudget <= 0) break;
                _burstBudget--;
                Vector3 p = Vector3.Lerp(from, to, (i + 0.5f) / count);
                SpawnPuff(p, -dir, 0.22f, c, strength * 0.55f);
            }
        }

        /// <summary>爆炸：大范围粉尘柱</summary>
        public void SpawnBlastDust(Vector3 pos, float radius, PowderMaterial material)
        {
            Color c = ColorOf(material);
            worldDustDensity = Mathf.Clamp01(worldDustDensity + radius * 0.09f);
            int n = Mathf.Clamp(Mathf.RoundToInt(radius * 0.8f), 3, 8);
            for (int i = 0; i < n; i++)
            {
                Vector3 d = Random.onUnitSphere;
                Vector3 p = pos + new Vector3(d.x, 0f, d.z) * radius * 0.4f;
                SpawnPuff(p, Vector3.up, radius * 1.3f, c, 1f);
            }
            SpawnGrit(pos, Vector3.up, 40, radius * 0.5f, c, 1.3f);
            SpawnGroundDust(new Vector3(pos.x, 0.05f, pos.z), radius * 2.4f, c);
        }

        // ---------------- 具体发射 ----------------
        void SpawnPuff(Vector3 pos, Vector3 normal, float size, Color color, float strength)
        {
            if (puffPrefab == null) return;
            PSItem it = Acquire(_puffPool, puffPrefab, maxPuffs, ref _puffCursor, 4.5f);
            if (it == null) return;

            it.ps.transform.position = pos;
            it.ps.transform.rotation = Quaternion.LookRotation(normal.sqrMagnitude > 0.01f ? normal : Vector3.up);
            var main = it.ps.main;
            main.startColor = color;
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.55f, size * 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(size * 0.45f * strength, size * 1.0f * strength);
            var col = it.ps.colorOverLifetime;
            col.enabled = true;
            it.age = 0f;
            it.ps.Play(true);
        }

        void SpawnGrit(Vector3 pos, Vector3 normal, int count, float radius, Color color, float strength)
        {
            if (gritPrefab == null) return;
            PSItem it = Acquire(_gritPool, gritPrefab, maxGrits, ref _gritCursor, 3.5f);
            if (it == null) return;

            it.ps.transform.position = pos;
            it.ps.transform.rotation = Quaternion.LookRotation(normal.sqrMagnitude > 0.01f ? normal : Vector3.up);
            var main = it.ps.main;
            main.startColor = color * 0.9f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 1.8f * strength, radius * 4.5f * strength);
            var em = it.ps.emission;
            em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)count) });
            it.age = 0f;
            it.ps.Play(true);
        }

        void SpawnGroundDust(Vector3 pos, float radius, Color color)
        {
            if (groundDustPrefab == null) return;
            PSItem it = Acquire(_groundPool, groundDustPrefab, maxGroundDusts, ref _groundCursor, 5.5f);
            if (it == null) return;

            it.ps.transform.position = pos;
            it.ps.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            var main = it.ps.main;
            main.startColor = new Color(color.r, color.g, color.b, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(radius * 0.7f, radius * 1.3f);
            it.age = 0f;
            it.ps.Play(true);
        }

        void SpawnSpark(Vector3 pos, Vector3 normal)
        {
            if (sparkPrefab == null) return;
            PSItem it = Acquire(_sparkPool, sparkPrefab, maxSparks, ref _sparkCursor, 1.2f);
            if (it == null) return;
            it.ps.transform.position = pos;
            it.ps.transform.rotation = Quaternion.LookRotation(normal);
            it.age = 0f;
            it.ps.Play(true);
        }

        PSItem Acquire(List<PSItem> pool, ParticleSystem prefab, int max, ref int cursor, float life)
        {
            // 1) 找已存在但不播放的
            for (int i = 0; i < pool.Count; i++)
            {
                int idx = (cursor + i) % pool.Count;
                if (pool[idx].ps != null && !pool[idx].ps.isPlaying)
                {
                    cursor = (idx + 1) % pool.Count;
                    pool[idx].life = life;
                    return pool[idx];
                }
            }
            // 2) 新建（不超过上限）
            if (pool.Count < max)
            {
                var ps = Instantiate(prefab, transform);
                ps.gameObject.SetActive(true);
                ps.playOnAwake = false;
                var it = new PSItem { ps = ps, life = life, age = 0f };
                pool.Add(it);
                cursor = pool.Count % max;
                return it;
            }
            // 3) 满了：复用最旧的
            PSItem oldest = pool[0];
            float maxAge = -1f;
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i].age > maxAge) { maxAge = pool[i].age; oldest = pool[i]; }
            }
            oldest.ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            oldest.life = life;
            return oldest;
        }

        public static Color ColorOf(PowderMaterial m)
        {
            switch (m)
            {
                case PowderMaterial.Glass: return new Color(0.78f, 0.88f, 0.95f);
                case PowderMaterial.Steel: return new Color(0.42f, 0.40f, 0.38f);
                case PowderMaterial.Tile:  return new Color(0.86f, 0.84f, 0.78f);
                case PowderMaterial.Wood:  return new Color(0.62f, 0.46f, 0.30f);
                default:                   return new Color(0.72f, 0.70f, 0.66f);
            }
        }
    }
}
