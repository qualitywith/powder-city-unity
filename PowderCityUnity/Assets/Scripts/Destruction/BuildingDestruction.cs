// BuildingDestruction —— 一栋可粉碎的高楼
//
// 结构（重要，非体素）：
//   建筑 = 一整块高模网格（Nanite 风格，不启用 Nanite 也能用）
//        + 若干"预切割碎块"（Pre-cut chunks，每块是独立的高模不规则碎块，不是方块）
//   平时：整栋楼只显示"完整外壳"（high-poly shell），预切割碎块全部隐藏/不参与物理。
//   受击：命中的区块 → 外壳对应部分隐藏（hide-and-replace），激活附近的预切割碎块：
//         给最多 N 个碎块挂 Rigidbody 施加冲量（物理飞溅），其余碎块直接转成粉尘（粒子 + 贴花）。
//   承重：每层楼"承重点"（角柱/承重墙）累计伤害，超过阈值就标记失效；
//         每 0.35s 从地面做一次 BFS 连通性检测，断开的楼层 = 悬空 → 整层逐块释放下落（连锁坍塌）。
//   最终：整栋楼完整度归零 → 所有外壳隐藏，地面生成粉末堆（贴花 + 粉末堆网格）。
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PowderCity
{
    public class BuildingDestruction : MonoBehaviour
    {
        public static event Action<BuildingDestruction> OnAnyBuildingRegistered;

        [Serializable]
        public class ChunkInfo
        {
            public Transform t;
            public MeshRenderer renderer;
            public MeshCollider collider;
            public Rigidbody rb;
            public int floor;
            public float mass = 40f;
            public bool released;
            public Vector3 localCenter;
            public float releaseTime;
            [HideInInspector] public Vector3[] meshNormals; // 简单缓存，用于判断朝向
        }

        [Serializable]
        public class FloorInfo
        {
            public int index;
            public float height = 3.2f;
            public Transform shellRoot;               // 这一层的"完整外壳"
            public float integrity = 1f;
            public List<int> chunkIndices = new List<int>();   // 属于这层的碎块索引
            public List<int> nodeIndices = new List<int>();    // 属于这层的承重点索引
        }

        [Serializable]
        public class StructuralNode
        {
            public Vector3 localPos;
            public int floor;
            public bool loadBearing = true;     // 是否为承重节点（角柱/承重墙）
            public float damage = 0f;           // 0-1
            public List<int> links = new List<int>();
            public int linkedChunk = -1;        // 这个节点对应的可视碎块（可选）
        }

        [Header("建筑材质")]
        public PowderMaterial defaultMaterial = PowderMaterial.Concrete;

        [Header("楼层（留空则由子物体自动构建）")]
        public List<FloorInfo> floors = new List<FloorInfo>();

        [Header("预切割碎块（留空则自动查找名为 Chunk_* 的子物体）")]
        public List<ChunkInfo> chunks = new List<ChunkInfo>();

        [Header("结构承重点（留空则自动生成：每层4角柱+楼板中心）")]
        public List<StructuralNode> nodes = new List<StructuralNode>();

        [Header("坍塌参数")]
        public float floorHeight = 3.2f;
        public float collapseStressThreshold = 0.85f;
        [Tooltip("每次坍塌最多释放的碎块数")]
        public int collapseReleasePerTick = 6;
        [Tooltip("每层楼完整度阈值，低于此值视为坍塌")]
        public float floorCollapseIntegrity = 0.18f;

        [Header("粉末堆")]
        public GameObject powderPilePrefab;
        public Material groundDustDecal;

        [Header("外观")]
        [Tooltip("是否启用 Dissolve 材质在受击时做'粉末化消失'")]
        public bool usePowderDissolve = true;

        // ---- 运行时 ----
        public float collapseStress;          // 累计结构应力
        public bool fullyCollapsed;
        bool[] _nodeSupported;
        readonly Queue<int> _pendingRelease = new Queue<int>();
        readonly List<int> _bootstrapOrder = new List<int>();
        float _supportCheckTimer;
        float _lastCheckTime;
        float _chunkBaseVolume = 1f;
        bool _initialized;
        Bounds _worldBounds;
        MaterialPropertyBlock _mpb;
        int _dissolveID = -1, _dissolveRadiusID = -1, _dissolvePointID = -1;

        public float SqrDistanceTo(Vector3 p)
        {
            return (_worldBounds.ClosestPoint(p) - p).sqrMagnitude;
        }

        public float OverallIntegrity
        {
            get
            {
                if (floors.Count == 0) return 1f;
                float s = 0f;
                for (int i = 0; i < floors.Count; i++) s += floors[i].integrity;
                return s / floors.Count;
            }
        }

        void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            _dissolveID = Shader.PropertyToID("_DissolveAmount");
            _dissolveRadiusID = Shader.PropertyToID("_DissolveRadius");
            _dissolvePointID = Shader.PropertyToID("_DissolvePoint");
            Initialize();
        }

        void OnEnable()
        {
            OnAnyBuildingRegistered?.Invoke(this);
        }

        // =========================================================
        // 初始化：自动构建楼层 / 碎块 / 结构骨架
        // =========================================================
        /// <summary>强制重新分析子物体（Bootstrap 运行时代码生成建筑后调用）</summary>
        public void ForceReinitialize()
        {
            _initialized = false;
            floors.Clear();
            chunks.Clear();
            nodes.Clear();
            _pendingRelease.Clear();
            _nodeSupported = null;
            collapseStress = 0f;
            fullyCollapsed = false;
            Initialize();
        }

        public void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            ComputeBounds();
            RebuildFloorListIfNeeded();
            RebuildChunkListIfNeeded();
            RebuildNodeListIfNeeded();
            _nodeSupported = new bool[nodes.Count];
            for (int i = 0; i < _nodeSupported.Length; i++) _nodeSupported[i] = true;
        }

        void ComputeBounds()
        {
            var rends = GetComponentsInChildren<MeshRenderer>(true);
            if (rends.Length == 0)
            {
                _worldBounds = new Bounds(transform.position, Vector3.one * 10f);
                return;
            }
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            _worldBounds = b;
        }

        void RebuildFloorListIfNeeded()
        {
            if (floors.Count > 0) return;
            // 依据建筑高度自动切楼层
            float height = _worldBounds.size.y;
            int count = Mathf.Max(1, Mathf.RoundToInt(height / floorHeight));
            for (int i = 0; i < count; i++)
            {
                var f = new FloorInfo();
                f.index = i;
                f.height = floorHeight;
                f.integrity = 1f;
                floors.Add(f);
            }
        }

        void RebuildChunkListIfNeeded()
        {
            if (chunks.Count > 0) return;

            // 自动收集所有 MeshRenderer 的子物体（可选：名字以 Chunk 开头）
            var all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == transform) continue;
                if (!t.name.StartsWith("Chunk")) continue;

                var mr = t.GetComponent<MeshRenderer>();
                var mc = t.GetComponent<MeshCollider>();
                if (mr == null) continue;
                var c = new ChunkInfo
                {
                    t = t,
                    renderer = mr,
                    collider = mc,
                    floor = Mathf.Clamp(Mathf.FloorToInt((t.position.y - _worldBounds.min.y) / floorHeight), 0, floors.Count - 1),
                    localCenter = t.localPosition,
                    mass = Mathf.Max(5f, EstimateMass(mr))
                };
                chunks.Add(c);
                floors[c.floor].chunkIndices.Add(chunks.Count - 1);
            }

            // 初始状态：碎块隐藏（只显示外壳），不参与物理
            for (int i = 0; i < chunks.Count; i++) SetChunkInitialState(chunks[i]);
        }

        float EstimateMass(Renderer r)
        {
            Vector3 size = r.localBounds.size;
            float vol = Mathf.Max(0.01f, size.x * size.y * size.z);
            return vol * 2300f;
        }

        void SetChunkInitialState(ChunkInfo c)
        {
            if (c.renderer != null) c.renderer.enabled = false;
            if (c.collider != null) c.collider.enabled = false;
            if (c.rb != null) { c.rb.isKinematic = true; c.rb.useGravity = false; }
            c.released = false;
        }

        void RebuildNodeListIfNeeded()
        {
            if (nodes.Count > 0) return;

            // 每层：4 根角柱 + 楼板中心
            Vector3 min = _worldBounds.min, max = _worldBounds.max;
            Vector3 center = _worldBounds.center;
            float halfX = (max.x - min.x) * 0.5f * 0.85f;
            float halfZ = (max.z - min.z) * 0.5f * 0.85f;

            int perFloor = 5;
            for (int f = 0; f < floors.Count; f++)
            {
                float zWorld = min.y + (f + 0.5f) * floorHeight;
                Vector3 centerWorld = new Vector3(center.x, zWorld, center.z);

                var c = new StructuralNode
                {
                    localPos = transform.InverseTransformPoint(centerWorld),
                    floor = f,
                    loadBearing = (f == 0),
                    damage = 0f
                };
                nodes.Add(c);
                int cIdx = nodes.Count - 1;
                floors[f].nodeIndices.Add(cIdx);

                for (int k = 0; k < 4; k++)
                {
                    float sx = (k % 2 == 0) ? -halfX : halfX;
                    float sz = (k / 2 == 0) ? -halfZ : halfZ;
                    var cn = new StructuralNode
                    {
                        localPos = transform.InverseTransformPoint(new Vector3(center.x + sx, zWorld, center.z + sz)),
                        floor = f,
                        loadBearing = (f == 0),
                        damage = 0f
                    };
                    nodes.Add(cn);
                    int nIdx = nodes.Count - 1;
                    floors[f].nodeIndices.Add(nIdx);

                    // 与中心相连
                    nodes[cIdx].links.Add(nIdx);
                    nodes[nIdx].links.Add(cIdx);

                    // 与上一层同位置柱相连
                    if (f > 0)
                    {
                        int prevFloorFirst = (f - 1) * perFloor;
                        int prevCorner = prevFloorFirst + 1 + k;
                        nodes[nIdx].links.Add(prevCorner);
                        nodes[prevCorner].links.Add(nIdx);
                    }
                }
                // 电梯井/楼板中心竖向
                if (f > 0)
                {
                    int prevCenter = (f - 1) * perFloor;
                    nodes[cIdx].links.Add(prevCenter);
                    nodes[prevCenter].links.Add(cIdx);
                }
            }
        }

        // =========================================================
        // 伤害入口
        // =========================================================

        /// <summary>局部破碎：命中点附近碎块被"释放"，并以命中点为中心产生粉尘</summary>
        public void ApplyLocalFracture(Vector3 point, Vector3 normal, float radius, float energy)
        {
            Initialize();

            // 1) 找半径内的碎块
            float r = radius * 1.35f;   // 释放范围略大于粉化半径，让边缘也有碎块
            float rSqr = r * r;
            int releasedThisHit = 0;
            int maxReleaseNow = MobilePerformanceManager.Instance != null
                ? MobilePerformanceManager.Instance.GetRemainingRigidbodyBudget()
                : 8;

            for (int i = 0; i < chunks.Count && releasedThisHit < maxReleaseNow; i++)
            {
                var c = chunks[i];
                if (c.released || c.t == null) continue;
                float d2 = (c.t.position - point).sqrMagnitude;
                if (d2 > rSqr) continue;

                ReleaseChunk(i, point, normal, energy, true);
                releasedThisHit++;
            }

            // 2) 外壳被破坏 → Dissolve 出"粉末化缺口"
            ApplyShellDissolve(point, normal, radius * 1.1f);

            // 3) 结构节点累积伤害
            DamageNodes(point, radius, energy);

            // 4) 楼层完整度下降
            int floorIdx = Mathf.Clamp(Mathf.FloorToInt((point.y - _worldBounds.min.y) / floorHeight), 0, floors.Count - 1);
            float integrityLoss = Mathf.Clamp01(radius / 2.5f) * Mathf.Clamp01(energy / 60000f) * 0.35f;
            floors[floorIdx].integrity = Mathf.Clamp(floors[floorIdx].integrity - integrityLoss, 0f, 1f);

            // 5) 坍塌检测触发（节流）
            if (Time.time - _lastCheckTime > 0.1f) CheckSupport();
        }

        /// <summary>刀口：沿 from→to 释放一条线性范围内的碎块，外壳做细槽 Dissolve</summary>
        public void ApplySlice(Vector3 from, Vector3 to, Vector3 normal, float depth, float energy)
        {
            Initialize();
            Vector3 dir = (to - from);
            float len = dir.magnitude;
            if (len < 0.001f) return;
            dir /= len;

            // 沿线段每 0.12m 采样，释放附近的碎块
            int steps = Mathf.Max(2, Mathf.CeilToInt(len / 0.12f));
            float r = Mathf.Max(0.1f, depth * 2.5f);
            float rSqr = r * r;
            var releasedSet = new HashSet<int>();

            float budget = MobilePerformanceManager.Instance != null
                ? MobilePerformanceManager.Instance.GetRemainingRigidbodyBudget()
                : 6;

            for (int s = 0; s < steps; s++)
            {
                Vector3 p = Vector3.Lerp(from, to, (s + 0.5f) / steps);
                for (int i = 0; i < chunks.Count; i++)
                {
                    var c = chunks[i];
                    if (c.released || c.t == null || releasedSet.Contains(i)) continue;
                    if ((c.t.position - p).sqrMagnitude > rSqr) continue;
                    if (budget <= 0f) break;

                    // 只释放"小碎块"（体积小于阈值），大块留作结构
                    ReleaseChunk(i, p, normal, energy * 0.4f + 400f, true);
                    releasedSet.Add(i);
                    budget -= 1f;
                }
            }

            // 外壳：细长条 Dissolve（多次小点位）
            for (int s = 0; s < steps; s++)
            {
                Vector3 p = Vector3.Lerp(from, to, (s + 0.5f) / steps);
                ApplyShellDissolve(p, normal, depth * 1.2f);
            }

            DamageNodes((from + to) * 0.5f, Mathf.Max(depth, 0.15f), energy * 0.35f);
            if (Time.time - _lastCheckTime > 0.1f) CheckSupport();
        }

        /// <summary>爆炸：半径内碎块全部释放，靠近的彻底粉末化，中心楼层外壳 Dissolve</summary>
        public void ApplyBlast(Vector3 center, float radius, float energy)
        {
            Initialize();

            // 对每个碎块：距离决定处理方式
            float r2 = radius * radius;
            float blast2 = radius * 2.6f * radius * 2.6f;

            for (int i = 0; i < chunks.Count; i++)
            {
                var c = chunks[i];
                if (c.released || c.t == null) continue;
                float d2 = (c.t.position - center).sqrMagnitude;

                if (d2 < r2 * 0.55f)
                {
                    // 中心 → 直接粉末化（不生成刚体，节省性能），外壳也会被 Dissolve
                    c.released = true;
                    c.t.gameObject.SetActive(false);
                    if (MobilePerformanceManager.Instance != null)
                        MobilePerformanceManager.Instance.ReportChunkDestroyed();
                }
                else if (d2 < blast2)
                {
                    Vector3 n = (c.t.position - center).normalized;
                    float falloff = 1f - Mathf.Clamp01(Mathf.Sqrt(d2) / (radius * 2.6f));
                    ReleaseChunk(i, center, n, energy * falloff + 3000f, true);
                }
            }

            // 外壳 Dissolve 大范围
            ApplyShellDissolve(center, Vector3.up, radius * 1.5f);

            // 结构伤害
            DamageNodes(center, radius * 1.6f, energy);

            // 累计应力 + 立即检查
            collapseStress = Mathf.Clamp(collapseStress + energy / 90000f, 0f, 1.6f);
            CheckSupport();
        }

        // =========================================================
        // 碎块释放
        // =========================================================
        void ReleaseChunk(int index, Vector3 origin, Vector3 normal, float energy, bool impulse)
        {
            var c = chunks[index];
            if (c.released || c.t == null) return;
            c.released = true;
            c.releaseTime = Time.time;

            if (c.renderer != null) c.renderer.enabled = true;
            if (c.collider != null) c.collider.enabled = true;
            c.t.gameObject.SetActive(true);

            Rigidbody rb = c.rb;
            if (rb == null)
            {
                rb = c.t.gameObject.AddComponent<Rigidbody>();
                c.rb = rb;
            }

            if (MobilePerformanceManager.Instance != null &&
                !MobilePerformanceManager.Instance.RequestRigidbodySlot(c.t.gameObject))
            {
                // 刚体预算已经满 → 直接把它变成粉末（隐藏 + 粒子），不让它占物理
                c.t.gameObject.SetActive(false);
                if (MobilePerformanceManager.Instance != null)
                    MobilePerformanceManager.Instance.ReportChunkDestroyed();
                return;
            }

            rb.isKinematic = false;
            rb.useGravity = true;
            rb.mass = c.mass;
            rb.interpolation = RigidbodyInterpolation.None;   // 移动端关闭插值，省性能
            rb.collisionDetectionMode = CollisionDetectionMode.Discrete;

            if (impulse)
            {
                Vector3 dir = (c.t.position - origin);
                if (dir.sqrMagnitude < 0.0001f) dir = normal;
                dir = (dir.normalized * 0.65f + normal * 0.55f + Vector3.up * 0.25f).normalized;
                float strength = Mathf.Clamp(energy / 600f, 2f, 60f);
                rb.AddForce(dir * strength * c.mass * 0.05f, ForceMode.Impulse);
                rb.AddTorque(UnityEngine.Random.insideUnitSphere * strength * 0.6f, ForceMode.Impulse);
            }

            // 注册给性能管理器（用于淘汰和落地检测）
            if (MobilePerformanceManager.Instance != null)
                MobilePerformanceManager.Instance.RegisterActiveChunk(this, index);
        }

        /// <summary>外壳（完整高模）Dissolve：让命中点出现粉末化缺口</summary>
        void ApplyShellDissolve(Vector3 worldPoint, Vector3 normal, float radius)
        {
            if (!usePowderDissolve) return;

            for (int f = 0; f < floors.Count; f++)
            {
                var floor = floors[f];
                if (floor.shellRoot == null) continue;
                float fy = floor.shellRoot.position.y;
                if (Mathf.Abs(worldPoint.y - fy) > floorHeight * 1.1f) continue;

                var rends = floor.shellRoot.GetComponentsInChildren<MeshRenderer>(false);
                for (int r = 0; r < rends.Length; r++)
                {
                    var mr = rends[r];
                    if (mr == null) continue;
                    if (mr.bounds.SqrDistance(worldPoint) > radius * radius * 4f) continue;

                    mr.GetPropertyBlock(_mpb);
                    Vector3 localPoint = mr.transform.InverseTransformPoint(worldPoint);
                    _mpb.SetVector(_dissolvePointID, new Vector4(localPoint.x, localPoint.y, localPoint.z, 0f));
                    _mpb.SetFloat(_dissolveRadiusID, radius);
                    // 增加溶解量（重复受击会累积溶解）
                    float cur = _mpb.GetFloat(_dissolveID);
                    cur = Mathf.Clamp01(cur + 0.35f + radius * 0.15f);
                    _mpb.SetFloat(_dissolveID, cur);
                    mr.SetPropertyBlock(_mpb);
                }
            }
        }

        // =========================================================
        // 结构节点伤害 + 承重
        // =========================================================
        void DamageNodes(Vector3 point, float radius, float energy)
        {
            float r = radius * 4f;
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                Vector3 wpos = transform.TransformPoint(n.localPos);
                float d = Vector3.Distance(wpos, point);
                if (d > r) continue;
                float falloff = 1f - (d / r);
                float add = Mathf.Clamp01(energy / 9000f) * falloff;
                n.damage = Mathf.Clamp01(n.damage + add);
                if (n.damage >= 1f) n.loadBearing = false;
            }
        }

        void Update()
        {
            // 节流：每 0.35s 检查一次承重
            if (Time.time - _lastCheckTime >= 0.35f)
            {
                _lastCheckTime = Time.time;
                // 只有受击过的楼才需要检查
                if (collapseStress > 0.0f || AnyFloorDamaged()) CheckSupport();
            }

            // 逐帧释放塌落碎块
            int alt = collapseReleasePerTick;
            while (alt-- > 0 && _pendingRelease.Count > 0)
            {
                int idx = _pendingRelease.Dequeue();
                if (idx < 0 || idx >= chunks.Count) continue;
                var c = chunks[idx];
                if (c.released || c.t == null) continue;
                ReleaseChunk(idx, c.t.position + Vector3.up * 2f, Vector3.down, 6000f, false);
            }

            // 定期回收：已经静止/掉出场景的刚体
            if (MobilePerformanceManager.Instance == null) CleanupFallenChunks();
        }

        bool AnyFloorDamaged()
        {
            for (int i = 0; i < floors.Count; i++)
                if (floors[i].integrity < 0.999f) return true;
            return false;
        }

        void CheckSupport()
        {
            int n = nodes.Count;
            if (n == 0) return;
            if (_nodeSupported == null || _nodeSupported.Length != n) _nodeSupported = new bool[n];

            bool[] reached = new bool[n];
            var queue = new Queue<int>();

            // 地基：floor == 0 且节点未完全损坏
            for (int i = 0; i < n; i++)
            {
                if (nodes[i].floor == 0 && nodes[i].damage < 1f)
                {
                    reached[i] = true;
                    queue.Enqueue(i);
                }
            }

            // BFS 沿结构图扩散
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                var nl = nodes[cur].links;
                for (int k = 0; k < nl.Count; k++)
                {
                    int nxt = nl[k];
                    if (nxt < 0 || nxt >= n || reached[nxt]) continue;
                    if (nodes[nxt].damage >= 1f) continue;
                    reached[nxt] = true;
                    queue.Enqueue(nxt);
                }
            }

            bool anyLost = false;
            for (int i = 0; i < n; i++)
            {
                if (_nodeSupported[i] && !reached[i]) anyLost = true;
                _nodeSupported[i] = reached[i];
            }

            // 找失稳楼层
            bool triggerCollapse = anyLost || collapseStress >= collapseStressThreshold;
            if (!triggerCollapse)
            {
                // 也有可能是整层被打烂（完整度掉到阈值以下）
                for (int f = 0; f < floors.Count; f++)
                {
                    if (floors[f].integrity < floorCollapseIntegrity)
                    {
                        TriggerFloorCollapse(f);
                    }
                }
                return;
            }

            for (int i = 0; i < n; i++)
            {
                if (reached[i]) continue;
                int f = nodes[i].floor;
                if (f < 0 || f >= floors.Count) continue;
                TriggerFloorCollapse(f);
            }

            // 应力超标：自上而下逐层塌（保留底层 1 层做支撑，形成"逐层倒塌"感）
            if (collapseStress >= collapseStressThreshold && floors.Count > 1)
            {
                for (int f = floors.Count - 1; f >= 1; f--)
                {
                    TriggerFloorCollapse(f);
                }
            }
        }

        void TriggerFloorCollapse(int floorIdx)
        {
            if (floorIdx < 0 || floorIdx >= floors.Count) return;
            var floor = floors[floorIdx];
            if (floor.integrity <= 0.01f) return;

            floor.integrity = 0f;
            for (int i = 0; i < floor.chunkIndices.Count; i++)
            {
                int ci = floor.chunkIndices[i];
                if (ci >= 0 && ci < chunks.Count && !chunks[ci].released)
                    _pendingRelease.Enqueue(ci);
            }

            // 外壳直接隐藏，换成碎块
            if (floor.shellRoot != null)
            {
                var rends = floor.shellRoot.GetComponentsInChildren<MeshRenderer>(false);
                for (int r = 0; r < rends.Length; r++)
                {
                    if (rends[r] != null) rends[r].enabled = false;
                }
                var cols = floor.shellRoot.GetComponentsInChildren<Collider>(false);
                for (int c = 0; c < cols.Length; c++)
                {
                    if (cols[c] != null) cols[c].enabled = false;
                }
            }

            if (PowderParticleSystem.Instance != null)
            {
                PowderParticleSystem.Instance.SpawnPowderBurst(
                    floor.shellRoot != null ? floor.shellRoot.position : transform.position + Vector3.up * (floorIdx + 0.5f) * floorHeight,
                    Vector3.up, 2.2f, defaultMaterial, 1f);
            }
        }

        void CleanupFallenChunks()
        {
            float t = Time.time;
            for (int i = 0; i < chunks.Count; i++)
            {
                var c = chunks[i];
                if (!c.released || c.t == null) continue;
                if (t - c.releaseTime > 8f && c.rb != null && c.rb.IsSleeping())
                {
                    // 静止后变成粉末堆：隐藏刚体，贴上粉尘
                    if (PowderParticleSystem.Instance != null)
                        PowderParticleSystem.Instance.SpawnGroundDust(c.t.position, 0.8f, defaultMaterial);
                    c.t.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>由性能管理器调用：把某个碎块回收成粉末堆（刚体预算腾出来）</summary>
        public void CollapseChunkToPowder(int chunkIndex)
        {
            if (chunkIndex < 0 || chunkIndex >= chunks.Count) return;
            var c = chunks[chunkIndex];
            if (c.t == null) return;
            Vector3 pos = c.t.position;
            c.t.gameObject.SetActive(false);
            if (c.t.GetComponent<Rigidbody>() == null) { }
            if (PowderParticleSystem.Instance != null)
                PowderParticleSystem.Instance.SpawnGroundDust(pos, 0.9f, defaultMaterial);
        }

        /// <summary>整栋楼完全崩塌判定 + 生成粉末堆（在外部调用）</summary>
        public void SpawnPowderPile()
        {
            if (powderPilePrefab == null) return;
            Vector3 p = new Vector3(_worldBounds.center.x, 0.05f, _worldBounds.center.z);
            var pile = Instantiate(powderPilePrefab, p, Quaternion.identity);
            float s = Mathf.Max(_worldBounds.size.x, _worldBounds.size.z) * 0.72f;
            pile.transform.localScale = new Vector3(s, 1f, s);
        }

        void OnDrawGizmosSelected()
        {
            // 结构节点可视化（编辑器调试）
            Gizmos.color = Color.cyan;
            for (int i = 0; i < nodes.Count; i++)
            {
                Vector3 wpos = transform.TransformPoint(nodes[i].localPos);
                Gizmos.DrawWireSphere(wpos, 0.25f);
                Gizmos.color = nodes[i].damage >= 1f ? Color.red : Color.cyan;
            }
            for (int i = 0; i < chunks.Count; i++)
            {
                if (chunks[i].t == null) continue;
                Gizmos.color = chunks[i].released ? Color.red : new Color(1f, 1f, 0f, 0.3f);
                Gizmos.DrawWireCube(chunks[i].t.position, chunks[i].t.localScale * 0.2f);
            }
        }
    }
}
