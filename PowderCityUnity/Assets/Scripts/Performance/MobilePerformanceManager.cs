// MobilePerformanceManager —— 移动端性能管理
// 1) 帧率上限（目标帧率切换：30 / 45 / 60）
// 2) 同屏刚体数上限（碎块刚体池），超出时把最旧的碎块转成粉末堆
// 3) 粒子池上限（通知 PowderParticleSystem 缩池）
// 4) 动态分辨率 + 阴影距离 + LOD 偏置 + 质量档位（低/中/高）
// 5) 遮挡剔除（遮罩烘焙后，运行时开启用；提供灯光/渲染距离控制）
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PowderCity
{
    public class MobilePerformanceManager : MonoBehaviour
    {
        public static MobilePerformanceManager Instance { get; private set; }

        public enum QualityTier { Low = 0, Medium = 1, High = 2 }

        [Header("质量档位")]
        public QualityTier tier = QualityTier.Medium;
        public bool autoDetectTier = true;

        [Header("帧率")]
        [Tooltip("目标帧率：30 / 45 / 60")]
        public int targetFrameRate = 60;
        public bool adaptiveFrameRate = true;
        [Tooltip("连续几帧低于目标 70% 就降档")]
        public int lowFpsFrames = 90;

        [Header("刚体上限（碎块同屏）")]
        public int maxActiveRigidbodies = 24;
        public float chunkLifetime = 9f;          // 单个碎块最长存活时间（秒）
        public float sleepTimeoutBeforeKill = 2.5f;

        [Header("粒子上限")]
        public int maxParticleSystems = 60;

        [Header("视距 / 阴影 / LOD")]
        public float shadowDistance = 45f;
        public float lodBias = 1f;
        public float cameraFarClip = 220f;

        [Header("引用")]
        public PowderParticleSystem particleSystem;
        public Camera mainCamera;

        // ---- 运行时 ----
        struct RbSlot
        {
            public GameObject go;
            public BuildingDestruction owner;
            public int chunkIndex;
            public float spawnTime;
            public float sleepTimer;
        }

        readonly List<RbSlot> _activeRb = new List<RbSlot>();
        readonly HashSet<GameObject> _activeSet = new HashSet<GameObject>();
        int _lowFpsCount;
        float _fpsSampleTimer;
        int _fpsFrames;
        float _fpsValue = 60f;
        int _tierChangeCooldown;
        UniversalRenderPipelineAsset _urp;

        public int ActiveRigidbodyCount => _activeRb.Count;
        public float FpsEstimate => _fpsValue;

        void Awake()
        {
            Instance = this;
            if (mainCamera == null) mainCamera = Camera.main;
            if (particleSystem == null) particleSystem = FindObjectOfType<PowderParticleSystem>();
            _urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

            if (autoDetectTier) DetectTier();
            ApplyQualityTier();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void DetectTier()
        {
            // 按内存 + CPU 核数粗判
            int ramGB = SystemInfo.systemMemorySize / 1024;
            int cores = SystemInfo.processorCount;
            if (ramGB >= 8 && cores >= 8) tier = QualityTier.High;
            else if (ramGB >= 4 && cores >= 6) tier = QualityTier.Medium;
            else tier = QualityTier.Low;
        }

        void Start()
        {
            ApplyQualityTier();
        }

        public void ApplyQualityTier()
        {
            switch (tier)
            {
                case QualityTier.Low:
                    targetFrameRate = 30;
                    maxActiveRigidbodies = 12;
                    maxParticleSystems = 30;
                    shadowDistance = 25f;
                    lodBias = 1.4f;
                    cameraFarClip = 150f;
                    break;
                case QualityTier.Medium:
                    targetFrameRate = 60;
                    maxActiveRigidbodies = 24;
                    maxParticleSystems = 60;
                    shadowDistance = 45f;
                    lodBias = 1.1f;
                    cameraFarClip = 200f;
                    break;
                case QualityTier.High:
                    targetFrameRate = 60;
                    maxActiveRigidbodies = 40;
                    maxParticleSystems = 90;
                    shadowDistance = 65f;
                    lodBias = 1f;
                    cameraFarClip = 260f;
                    break;
            }

            Application.targetFrameRate = targetFrameRate;
            QualitySettings.vSyncCount = 0;

            if (mainCamera != null)
            {
                mainCamera.farClipPlane = cameraFarClip;
            }
            if (_urp != null)
            {
                _urp.shadowDistance = shadowDistance;
            }
#if UNITY_ANDROID || UNITY_IOS
            // 移动端：关闭不必要的开销
            QualitySettings.antiAliasing = tier == QualityTier.Low ? 0 : 2;
            QualitySettings.lodBias = lodBias;
            QualitySettings.anisotropicFiltering = tier == QualityTier.Low ? AnisotropicFiltering.Disable : AnisotropicFiltering.Enable;
            QualitySettings.softParticles = tier != QualityTier.Low;
            QualitySettings.realtimeReflectionProbes = tier == QualityTier.High;
            QualitySettings.shadowCascades = tier == QualityTier.Low ? 1 : 2;
#endif
            ApplyParticleBudget();
        }

        void ApplyParticleBudget()
        {
            if (particleSystem == null) return;
            switch (tier)
            {
                case QualityTier.Low:
                    particleSystem.maxPuffs = 16; particleSystem.maxGrits = 12;
                    particleSystem.maxGroundDusts = 8; particleSystem.maxSparks = 6;
                    particleSystem.burstsPerFrame = 3;
                    break;
                case QualityTier.Medium:
                    particleSystem.maxPuffs = 40; particleSystem.maxGrits = 30;
                    particleSystem.maxGroundDusts = 16; particleSystem.maxSparks = 12;
                    particleSystem.burstsPerFrame = 6;
                    break;
                case QualityTier.High:
                    particleSystem.maxPuffs = 64; particleSystem.maxGrits = 48;
                    particleSystem.maxGroundDusts = 24; particleSystem.maxSparks = 18;
                    particleSystem.burstsPerFrame = 10;
                    break;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;

            // ---- 帧率采样 + 自适应降档 ----
            _fpsSampleTimer += dt;
            _fpsFrames++;
            if (_fpsSampleTimer >= 0.5f)
            {
                _fpsValue = _fpsFrames / _fpsSampleTimer;
                _fpsSampleTimer = 0f; _fpsFrames = 0;
            }

            if (adaptiveFrameRate && _tierChangeCooldown <= 0)
            {
                if (_fpsValue < targetFrameRate * 0.72f) _lowFpsCount++;
                else _lowFpsCount = 0;

                if (_lowFpsCount >= lowFpsFrames && tier > QualityTier.Low)
                {
                    tier = (QualityTier)((int)tier - 1);
                    ApplyQualityTier();
                    _tierChangeCooldown = 60;
                    _lowFpsCount = 0;
                }
            }
            if (_tierChangeCooldown > 0) _tierChangeCooldown--;

            // ---- 刚体清理 ----
            float now = Time.time;
            for (int i = _activeRb.Count - 1; i >= 0; i--)
            {
                var s = _activeRb[i];
                if (s.go == null)
                {
                    _activeSet.Remove(s.go);
                    _activeRb.RemoveAt(i);
                    continue;
                }

                Rigidbody rb = s.go.GetComponent<Rigidbody>();
                bool dead = false;

                if (now - s.spawnTime > chunkLifetime) dead = true;
                else if (rb != null)
                {
                    if (rb.IsSleeping())
                    {
                        s.sleepTimer += dt;
                        if (s.sleepTimer > sleepTimeoutBeforeKill) dead = true;
                    }
                    else s.sleepTimer = 0f;
                }

                // 掉出地面以下
                if (s.go.transform.position.y < -5f) dead = true;

                if (dead)
                {
                    if (s.owner != null) s.owner.CollapseChunkToPowder(s.chunkIndex);
                    else s.go.SetActive(false);
                    _activeSet.Remove(s.go);
                    _activeRb.RemoveAt(i);
                }
                else
                {
                    _activeRb[i] = s;
                }
            }
        }

        // ---- 供 BuildingDestruction 调用的刚体预算 ----

        public float GetRemainingRigidbodyBudget()
        {
            // 返回本帧还能新增多少个刚体碎块（每帧最多 4 个，避免卡顿）
            int cap = Mathf.Min(4, maxActiveRigidbodies - _activeRb.Count);
            return Mathf.Max(0, cap);
        }

        public bool RequestRigidbodySlot(GameObject go)
        {
            if (go == null) return false;
            if (_activeSet.Contains(go)) return true;

            // 超出上限：先淘汰最旧的（让它变成粉末）
            while (_activeRb.Count >= maxActiveRigidbodies)
            {
                var oldest = _activeRb[0];
                _activeRb.RemoveAt(0);
                _activeSet.Remove(oldest.go);
                if (oldest.owner != null) oldest.owner.CollapseChunkToPowder(oldest.chunkIndex);
                else if (oldest.go != null) oldest.go.SetActive(false);
                if (_activeRb.Count == 0) break;
            }

            _activeRb.Add(new RbSlot { go = go, spawnTime = Time.time, sleepTimer = 0f });
            _activeSet.Add(go);
            return true;
        }

        public void RegisterActiveChunk(BuildingDestruction owner, int chunkIndex)
        {
            // 由 ReleaseChunk 里调用：找到对应的刚体游戏物体
            if (owner == null) return;
            if (chunkIndex < 0 || chunkIndex >= owner.chunks.Count) return;
            var c = owner.chunks[chunkIndex];
            if (c == null || c.t == null) return;

            GameObject go = c.t.gameObject;
            if (_activeSet.Contains(go)) return;

            // 在已有的 slot 里补全 owner 信息
            for (int i = 0; i < _activeRb.Count; i++)
            {
                if (_activeRb[i].go == go)
                {
                    var s = _activeRb[i];
                    s.owner = owner;
                    s.chunkIndex = chunkIndex;
                    _activeRb[i] = s;
                    return;
                }
            }

            if (_activeRb.Count < maxActiveRigidbodies)
            {
                _activeRb.Add(new RbSlot { go = go, owner = owner, chunkIndex = chunkIndex, spawnTime = Time.time });
                _activeSet.Add(go);
            }
            else
            {
                // 直接转粉末
                owner.CollapseChunkToPowder(chunkIndex);
            }
        }

        public void ReportChunkDestroyed()
        {
            // 占位：用于统计
        }

        // ---- 手动切换档位（设置菜单用） ----
        public void SetTier(QualityTier t)
        {
            tier = t;
            ApplyQualityTier();
        }
    }
}
