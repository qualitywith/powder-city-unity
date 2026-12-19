// PowderManager —— 粉碎系统的总入口（单例）
// 武器只调用这里：Impact / SliceCut / Blast。
// 内部负责：找建筑 → 材质剖面 → 破坏 → 贴花 → 粒子 → 音效 → 结构应力。
using System.Collections.Generic;
using UnityEngine;

namespace PowderCity
{
    public class PowderManager : MonoBehaviour
    {
        public static PowderManager Instance { get; private set; }

        [Header("系统引用")]
        public PowderParticleSystem particles;
        public DecalPowder decals;
        public AudioSource audioSource;

        [Header("材质剖面（每种材质一套参数）")]
        public List<PowderMaterialProfile> profiles = new List<PowderMaterialProfile>();

        [Header("音效")]
        public AudioClip impactConcrete;
        public AudioClip impactGlass;
        public AudioClip impactSteel;
        public AudioClip explosionClip;
        public AudioClip sliceClip;
        [Range(0f, 1f)] public float sfxVolume = 0.7f;

        [Header("全局设置")]
        [Tooltip("每帧最多处理的破坏请求（移动端限流）")]
        public int maxRequestsPerFrame = 6;

        [Header("统计")]
        public int totalPulverizedChunks = 0;
        public float worldDustMask = 0f;

        readonly Queue<System.Action> _pending = new Queue<System.Action>();
        readonly HashSet<BuildingDestruction> _buildings = new HashSet<BuildingDestruction>();

        void Awake()
        {
            Instance = this;
            if (profiles.Count == 0) BuildDefaults();
            if (particles == null) particles = FindObjectOfType<PowderParticleSystem>();
            if (decals == null) decals = FindObjectOfType<DecalPowder>();
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
        }

        void OnEnable()
        {
            BuildingDestruction.OnAnyBuildingRegistered += RegisterBuilding;
        }

        void OnDisable()
        {
            BuildingDestruction.OnAnyBuildingRegistered -= RegisterBuilding;
        }

        void BuildDefaults()
        {
            profiles = new List<PowderMaterialProfile>
            {
                new PowderMaterialProfile { material = PowderMaterial.Concrete, pulverizeRadius = 0.18f, breakEnergy = 60f,   powderFraction = 0.72f, powderColor = new Color(0.72f,0.70f,0.66f), pileDensity = 1f,   chunkDensity = 2300f },
                new PowderMaterialProfile { material = PowderMaterial.Glass,    pulverizeRadius = 0.10f, breakEnergy = 5f,    powderFraction = 0.55f, powderColor = new Color(0.78f,0.88f,0.95f), pileDensity = 0.6f, chunkDensity = 2500f },
                new PowderMaterialProfile { material = PowderMaterial.Steel,    pulverizeRadius = 0.14f, breakEnergy = 240f,  powderFraction = 0.35f, powderColor = new Color(0.42f,0.40f,0.38f), pileDensity = 0.8f, chunkDensity = 7800f },
                new PowderMaterialProfile { material = PowderMaterial.Tile,     pulverizeRadius = 0.22f, breakEnergy = 40f,   powderFraction = 0.80f, powderColor = new Color(0.86f,0.84f,0.78f), pileDensity = 1.1f, chunkDensity = 2400f },
                new PowderMaterialProfile { material = PowderMaterial.Powder,   pulverizeRadius = 0.30f, breakEnergy = 1f,    powderFraction = 1.00f, powderColor = new Color(0.80f,0.78f,0.72f), pileDensity = 1.4f, chunkDensity = 1400f },
                new PowderMaterialProfile { material = PowderMaterial.Wood,     pulverizeRadius = 0.14f, breakEnergy = 20f,   powderFraction = 0.45f, powderColor = new Color(0.62f,0.46f,0.30f), pileDensity = 0.7f, chunkDensity = 700f  }
            };
        }

        public void RegisterBuilding(BuildingDestruction b)
        {
            if (b != null) _buildings.Add(b);
        }

        public void UnregisterBuilding(BuildingDestruction b)
        {
            if (b != null) _buildings.Remove(b);
        }

        public PowderMaterialProfile GetProfile(PowderMaterial m)
        {
            for (int i = 0; i < profiles.Count; i++)
                if (profiles[i].material == m) return profiles[i];
            return profiles.Count > 0 ? profiles[0] : new PowderMaterialProfile();
        }

        void Update()
        {
            // 每帧限流执行
            int budget = maxRequestsPerFrame;
            while (budget-- > 0 && _pending.Count > 0)
            {
                var a = _pending.Dequeue();
                try { a(); } catch (System.Exception e) { Debug.LogException(e); }
            }

            // 世界粉尘遮罩指数衰减
            if (particles != null)
            {
                worldDustMask = Mathf.MoveTowards(worldDustMask, particles.worldDustDensity * 0.9f, 0.35f * Time.deltaTime);
            }
        }

        // =================== 对外 API ===================

        /// <summary>命中点破坏（子弹 / 锤 / 斧）</summary>
        public void Impact(Vector3 point, Vector3 normal, PowderMaterial material, float radius, float energy)
        {
            _pending.Enqueue(() => DoImpact(point, normal, material, radius, energy));
        }

        /// <summary>刀口切割：从 from 到 to 切一条粉末化切口</summary>
        public void SliceCut(Vector3 from, Vector3 to, Vector3 normal, PowderMaterial material, float depth, float energy)
        {
            _pending.Enqueue(() => DoSliceCut(from, to, normal, material, depth, energy));
        }

        /// <summary>爆炸：范围内所有建筑按距离衰减受击</summary>
        public void Blast(Vector3 point, float radius, float energy)
        {
            _pending.Enqueue(() => DoBlast(point, radius, energy));
        }

        // =================== 实现 ===================

        void DoImpact(Vector3 point, Vector3 normal, PowderMaterial material, float radius, float energy)
        {
            var prof = GetProfile(material);
            float effRadius = energy >= prof.breakEnergy
                ? radius * Mathf.Clamp(0.8f + energy / (prof.breakEnergy * 8f), 0.8f, 2.2f)
                : radius * 0.35f;

            BuildingDestruction nearest = null;
            float bestDist = effRadius + 3f;
            foreach (var b in _buildings)
            {
                if (b == null) continue;
                float d = b.SqrDistanceTo(point);
                if (d < bestDist * bestDist) { bestDist = Mathf.Sqrt(d); nearest = b; }
            }

            if (nearest != null)
            {
                nearest.ApplyLocalFracture(point, normal, effRadius, energy);
            }

            // 贴花
            if (decals != null)
            {
                decals.SpawnBulletMark(point, normal, effRadius * 1.6f, material);
            }

            // 粒子
            if (particles != null)
            {
                particles.SpawnPowderBurst(point, normal, effRadius, material, Mathf.Clamp01(energy / 4000f + 0.3f));
            }

            // 音效
            PlayImpact(material, effRadius);
            totalPulverizedChunks += Mathf.Max(1, Mathf.RoundToInt(effRadius * 6f * prof.powderFraction));
        }

        void DoSliceCut(Vector3 from, Vector3 to, Vector3 normal, PowderMaterial material, float depth, float energy)
        {
            var prof = GetProfile(material);
            Vector3 tangent = (to - from);
            float len = tangent.magnitude;
            if (len < 0.001f) return;
            tangent /= len;

            BuildingDestruction nearest = null;
            float bestDist = 3f;
            Vector3 mid = (from + to) * 0.5f;
            foreach (var b in _buildings)
            {
                if (b == null) continue;
                float d = Mathf.Sqrt(b.SqrDistanceTo(mid));
                if (d < bestDist) { bestDist = d; nearest = b; }
            }

            if (nearest != null)
            {
                nearest.ApplySlice(from, to, normal, depth, energy);
            }

            // 贴花：细长条
            if (decals != null)
            {
                decals.SpawnSlice(mid, normal, tangent, depth * 2.2f, len * 1.15f, material);
            }

            // 粒子：一条粉尘线
            if (particles != null)
            {
                particles.SpawnSliceDust(from, to, material, 0.9f);
            }

            PlayClip(sliceClip, mid, 0.55f);
            totalPulverizedChunks += Mathf.Max(1, Mathf.RoundToInt(len * 4f * prof.powderFraction));
        }

        void DoBlast(Vector3 point, float radius, float energy)
        {
            // 1) 逐栋建筑
            foreach (var b in _buildings)
            {
                if (b == null) continue;
                b.ApplyBlast(point, radius, energy);
            }

            // 2) 贴花 + 粒子
            if (decals != null)
            {
                decals.SpawnBlastMark(point + Vector3.up * 0.4f, Vector3.up, radius * 2.2f, PowderMaterial.Concrete);
                decals.SpawnGroundDust(new Vector3(point.x, 0.03f, point.z), radius * 1.8f, PowderMaterial.Concrete);
            }
            if (particles != null)
            {
                particles.SpawnBlastDust(point, radius, PowderMaterial.Concrete);
            }

            PlayClip(explosionClip, point, 1f);
            totalPulverizedChunks += Mathf.RoundToInt(radius * 8f);
        }

        void PlayImpact(PowderMaterial material, float radius)
        {
            AudioClip clip = impactConcrete;
            if (material == PowderMaterial.Glass) clip = impactGlass;
            else if (material == PowderMaterial.Steel) clip = impactSteel;
            PlayClip(clip, Vector3.zero, Mathf.Clamp01(0.35f + radius * 0.6f));
        }

        void PlayClip(AudioClip clip, Vector3 point, float volumeScale)
        {
            if (clip == null) return;
            if (audioSource != null)
            {
                audioSource.PlayOneShot(clip, sfxVolume * volumeScale);
            }
            else
            {
                AudioSource.PlayClipAtPoint(clip, point, sfxVolume * volumeScale);
            }
        }
    }
}
