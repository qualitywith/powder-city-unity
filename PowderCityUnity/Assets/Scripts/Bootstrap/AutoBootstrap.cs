// AutoBootstrap —— 一键启动：打开场景按 Play，自动生成整个城市，不需要任何编辑器资产
//
// 用法：
//   1) 新建一个空场景（空场景就行，什么都不用放）
//   2) 新建一个空物体，挂上本脚本（或者直接场景里只有一个 GameObject 挂这个）
//   3) Play
// 它会生成：
//   - 程序化贴图 / 材质（混凝土、瓷砖、玻璃、钢筋、贴花、粒子）
//   - 城市地面 + 8 栋可破坏高楼（每层外壳高模 + 不规则预切割碎块 + 承重节点）
//   - 玩家（CharacterController + Camera + WeaponSystem + MobileInputRouter）+ 触屏 HUD
//   - PowderManager / PowderParticleSystem / DecalPowder / MobilePerformanceManager
//   - 方向光 + 环境光 + 后处理（URP 时自动加 Bloom/Tonemapping/...）
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PowderCity
{
    public class AutoBootstrap : MonoBehaviour
    {
        [Header("城市")]
        public int towerCount = 6;
        public int floorsPerTower = 8;
        public float floorHeight = 3.2f;
        public float towerWidth = 13f;
        public float towerDepth = 13f;
        public float cityRadius = 46f;
        public int seed = 20261219;

        [Header("调试")]
        public bool buildPostProcessing = true;
        public bool spawnDistantSkyline = true;

        public static AutoBootstrap Instance { get; private set; }

        bool _built;

        void Awake()
        {
            Instance = this;
        }

        IEnumerator Start()
        {
            if (_built) yield break;
            _built = true;
            Build();
            yield break;
        }

        // ============================================================
        public void Build()
        {
            Random.InitState(seed);

            BuildSystems();          // 管理器
            BuildEnvironment();      // 光 / 雾 / 后处理
            BuildGround();           // 地面
            BuildCity();             // 楼
            BuildPlayer();           // 玩家 + HUD + 输入
            if (spawnDistantSkyline) BuildSkyline();
        }

        // ------------- 系统 -------------
        GameObject _systems;
        public PowderManager powderManager;
        public PowderParticleSystem particleSystem;
        public DecalPowder decalPowder;
        public MobilePerformanceManager perfManager;

        void BuildSystems()
        {
            _systems = new GameObject("GameSystems");
            _systems.transform.SetParent(transform, false);

            // 音效（程序化生成简单音效，避免没有素材）
            var audioGo = new GameObject("Audio");
            audioGo.transform.SetParent(_systems.transform, false);
            var audio = audioGo.AddComponent<AudioSource>();
            audio.spatialBlend = 0f;
            audio.playOnAwake = false;

            // ---- 粒子系统（4 个程序化粒子预制体） ----
            particleSystem = _systems.AddComponent<PowderParticleSystem>();
            particleSystem.puffPrefab = BuildPuffPrefab();
            particleSystem.gritPrefab = BuildGritPrefab();
            particleSystem.groundDustPrefab = BuildGroundDustPrefab();
            particleSystem.sparkPrefab = BuildSparkPrefab();

            // ---- 贴花系统 ----
            decalPowder = _systems.AddComponent<DecalPowder>();
            decalPowder.bladeDecalMat = ProceduralMaterials.DecalMaterial("M_Decal_Blade",
                ProceduralTextures.Slash, 6f, 0.35f);
            decalPowder.bulletDecalMat = ProceduralMaterials.DecalMaterial("M_Decal_Bullet",
                ProceduralTextures.Dot, 3f, 0.45f);
            decalPowder.blastDecalMat = ProceduralMaterials.DecalMaterial("M_Decal_Blast",
                ProceduralTextures.Splat, 2.5f, 0.55f);
            decalPowder.dustDecalMat = ProceduralMaterials.DecalMaterial("M_Decal_Dust",
                ProceduralTextures.Splat, 1.5f, 0.7f);

            // ---- 破坏总入口 ----
            powderManager = _systems.AddComponent<PowderManager>();
            powderManager.particles = particleSystem;
            powderManager.decals = decalPowder;
            powderManager.audioSource = audio;
            powderManager.impactConcrete = BuildTone("ImpactConcrete", 180f, 0.08f, false);
            powderManager.impactGlass = BuildTone("ImpactGlass", 900f, 0.06f, true);
            powderManager.impactSteel = BuildTone("ImpactSteel", 1200f, 0.07f, true);
            powderManager.explosionClip = BuildNoise("Explosion", 1.4f);
            powderManager.sliceClip = BuildTone("Slice", 520f, 0.05f, false);

            // ---- 性能管理 ----
            perfManager = _systems.AddComponent<MobilePerformanceManager>();
            perfManager.particleSystem = particleSystem;
        }

        // ------------- 环境 -------------
        void BuildEnvironment()
        {
            // 方向光
            var lightGo = new GameObject("Sun");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.rotation = Quaternion.Euler(42f, -38f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.35f;
            light.color = new Color(1f, 0.96f, 0.90f);
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.85f;
            if (ProceduralMaterials.IsURP)
            {
                // URP 自动处理
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.50f, 0.62f);
            RenderSettings.ambientEquatorColor = new Color(0.38f, 0.40f, 0.44f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.21f, 0.20f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0045f;
            RenderSettings.fogColor = new Color(0.55f, 0.58f, 0.64f);

            if (buildPostProcessing && ProceduralMaterials.IsURP)
            {
                try { BuildPostFX(); } catch (System.Exception e) { Debug.Log("[AutoBootstrap] PostFX skipped: " + e.Message); }
            }
        }

        void BuildPostFX()
        {
            var go = new GameObject("PostFX");
            go.transform.SetParent(transform, false);
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 1f;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            vol.sharedProfile = profile;

            var bloom = profile.Add<UnityEngine.Rendering.Universal.Bloom>(true);
            bloom.intensity.Override(0.35f);
            bloom.threshold.Override(1.0f);
            bloom.scatter.Override(0.6f);

            var tone = profile.Add<UnityEngine.Rendering.Universal.Tonemapping>(true);
            tone.mode.Override(UnityEngine.Rendering.Universal.TonemappingMode.ACES);

            var ca = profile.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(true);
            ca.postExposure.Override(0.1f);
            ca.contrast.Override(8f);
            ca.saturation.Override(6f);

            var vig = profile.Add<UnityEngine.Rendering.Universal.Vignette>(true);
            vig.intensity.Override(0.26f);
            vig.smoothness.Override(0.4f);

            var mb = profile.Add<UnityEngine.Rendering.Universal.MotionBlur>(true);
            mb.intensity.Override(0.28f);
            mb.quality.Override(UnityEngine.Rendering.Universal.MotionBlurQuality.Medium);
        }

        // ------------- 地面 -------------
        void BuildGround()
        {
            var go = new GameObject("Ground");
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0f, -0.5f, 0f), new Vector3(260f, 1f, 260f), 0.25f);
            mf.mesh = mb.ToMesh("Ground");
            mr.sharedMaterial = ProceduralMaterials.RoadMaterial();
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(260f, 1f, 260f);
            col.center = new Vector3(0f, -0.5f, 0f);
            go.isStatic = true;
        }

        // ------------- 楼 -------------
        void BuildCity()
        {
            var cityRoot = new GameObject("City");
            cityRoot.transform.SetParent(transform, false);

            var positions = new List<Vector3>();
            // 环形散布 + 少量中心位
            positions.Add(new Vector3(0f, 0f, 26f));
            float ring = cityRadius;
            for (int i = 0; i < towerCount - 1; i++)
            {
                float ang = (float)i / (towerCount - 1) * Mathf.PI * 2f + 0.35f;
                float r = ring * (0.72f + 0.28f * Mathf.Sin(i * 1.7f));
                positions.Add(new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r));
            }

            for (int i = 0; i < positions.Count; i++)
            {
                int fl = floorsPerTower + (i % 3) * 2;
                PowderMaterial shellMat = PowderMaterial.Concrete;
                if (i % 4 == 1) shellMat = PowderMaterial.Tile;
                else if (i % 4 == 2) shellMat = PowderMaterial.Steel;
                else if (i % 4 == 3) shellMat = PowderMaterial.Concrete;
                BuildTower(cityRoot.transform, positions[i], towerWidth, towerDepth, fl, shellMat, seed + i * 97);
            }
        }

        void BuildTower(Transform parent, Vector3 pos, float w, float d, int floors, PowderMaterial mat, int towerSeed)
        {
            var go = new GameObject("Tower_" + towerSeed);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            // ---- 楼体子物体：每层一个 Shell 物体 ----
            var shellMat = ProceduralMaterials.ShellMaterial(mat);
            var glassMat = ProceduralMaterials.ShellMaterial(PowderMaterial.Glass);
            var chunkMat = ProceduralMaterials.ChunkMaterial(mat);
            var chunkGlassMat = ProceduralMaterials.ChunkMaterial(PowderMaterial.Glass);
            var steelMat = ProceduralMaterials.ChunkMaterial(PowderMaterial.Steel);

            float H = floors * floorHeight;
            var shellRoots = new List<Transform>();

            for (int f = 0; f < floors; f++)
            {
                float y0 = f * floorHeight;
                var floorGo = new GameObject("Shell_F" + f);
                floorGo.transform.SetParent(go.transform, false);
                floorGo.transform.localPosition = new Vector3(0f, y0, 0f);   // 外壳放在该层高度
                shellRoots.Add(floorGo.transform);

                // 网格在楼层本地坐标里建（y 从 0 开始）
                var wallMesh = BuildFloorWallMesh(w, d, 0f, floorHeight, f, towerSeed);
                AddMeshChild(floorGo.transform, "Wall", wallMesh, shellMat, true);

                var glassMesh = BuildFloorGlassMesh(w, d, 0f, floorHeight, f);
                if (glassMesh != null) AddMeshChild(floorGo.transform, "Glass", glassMesh, glassMat, false);

                if (f % 2 == 1)
                {
                    var detail = BuildDetailMesh(w, d, 0f, floorHeight, f, towerSeed);
                    AddMeshChild(floorGo.transform, "Detail", detail, shellMat, false);
                }
            }

            // ---- 屋顶：挂在最高层的 shell 下面（跟随该层一起溶解/隐藏） ----
            {
                var roofGo = new GameObject("Shell_Roof");
                Transform parentRoot = floors > 0 ? shellRoots[floors - 1] : go.transform;
                roofGo.transform.SetParent(parentRoot, false);
                // 相对最高层局部高度 = floorHeight
                roofGo.transform.localPosition = new Vector3(0f, floorHeight, 0f);

                var roofMesh = BuildRoofMesh(w, d, 0f);
                AddMeshChild(roofGo.transform, "Roof", roofMesh, shellMat, true);
                // 钢筋（薄圆柱，从屋顶往上）
                var rebar = new MeshBuilder();
                for (int i = 0; i < 6; i++)
                {
                    float rx = (i % 2 == 0 ? -1f : 1f) * (w * 0.5f - 0.6f);
                    float rz = (i / 2 - 1) * (d * 0.26f);
                    rebar.Cylinder(new Vector3(rx, 0.24f, rz), 0.035f, 1.1f + (i % 3) * 0.4f, 6, Vector3.up);
                }
                AddMeshChild(roofGo.transform, "Rebar", rebar.ToMesh("Rebar_" + towerSeed), steelMat, false);
            }

            // ---- 预切割碎块 ----
            int chunkSeq = 0;
            var chunkRoot = new GameObject("Chunks");
            chunkRoot.transform.SetParent(go.transform, false);
            for (int f = 0; f < floors; f++)
            {
                float y0 = f * floorHeight;
                // 每层：4 面墙，每面 2 块（共 8 块）+ 1 块楼板 = 9 块
                for (int side = 0; side < 4; side++)
                {
                    for (int k = 0; k < 2; k++)
                    {
                        Vector3 cpos = WallChunkPosition(w, d, y0, floorHeight, side, k);
                        Vector3 cscale = WallChunkScale(w, d, side);
                        AddChunk(chunkRoot.transform, ref chunkSeq, cpos, cscale, chunkMat, towerSeed + chunkSeq * 13);
                    }
                }
                // 楼板碎块（水平）
                {
                    Vector3 cpos = new Vector3(0f, y0 + 0.12f, 0f);
                    Vector3 cscale = new Vector3(w * 0.94f, 0.26f, d * 0.94f);
                    AddChunk(chunkRoot.transform, ref chunkSeq, cpos, cscale, chunkMat, towerSeed + chunkSeq * 17);
                }
            }

            // ---- 组件 ----
            var bd = go.AddComponent<BuildingDestruction>();
            bd.defaultMaterial = mat;
            bd.floorHeight = floorHeight;
            go.AddComponent<PowderSurfaceTag>().material = mat;

            // 手动占位（Awake 已经跑过一次，因为 AddComponent 会立即 Awake）
            // 这里用 ForceReinitialize 重新按当前子物体建立结构
            bd.ForceReinitialize();

            // 把每层的 shellRoot 关联起来
            for (int i = 0; i < bd.floors.Count && i < shellRoots.Count; i++)
            {
                bd.floors[i].shellRoot = shellRoots[i];
            }
            if (bd.floors.Count > 0 && bd.floors[bd.floors.Count - 1].shellRoot == null)
                bd.floors[bd.floors.Count - 1].shellRoot = shellRoots[shellRoots.Count - 1];
        }

        void AddChunk(Transform parent, ref int seq, Vector3 localPos, Vector3 scale, Material mat, int chunkSeed)
        {
            var cgo = new GameObject("Chunk_" + seq);
            cgo.transform.SetParent(parent, false);
            cgo.transform.localPosition = localPos;
            cgo.transform.localRotation = Quaternion.Euler(
                (chunkSeed % 7 - 3) * 1.5f, (chunkSeed % 11) * 3.1f, (chunkSeed % 5 - 2) * 1.2f);

            var mf = cgo.AddComponent<MeshFilter>();
            mf.sharedMesh = ProceduralChunkMesh.Get(chunkSeed, scale);

            var mr = cgo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.enabled = false;                    // 初始隐藏，受击时才显示

            var mc = cgo.AddComponent<MeshCollider>();
            mc.convex = true;                      // 刚体用凸包
            mc.enabled = false;

            seq++;
        }

        // ------------- 楼层墙体 / 玻璃 / 细节 / 屋顶 网格 -------------

        Mesh BuildFloorWallMesh(float w, float d, float y0, float fh, int floorIndex, int seed)
        {
            var mb = new MeshBuilder();
            float hw = w * 0.5f, hd = d * 0.5f;

            // 横向分 3 个窗，窗宽 2.0 左右，窗台 0.95，窗高 1.45
            int cols = Mathf.Max(3, Mathf.RoundToInt(w / 3.4f));
            float cell = w / cols;
            float winW = cell * 0.62f;
            float sill = 0.95f;
            float winH = 1.45f;
            float lintel = fh - (sill + winH);

            float uvS = 0.35f;

            for (int s = 0; s < 4; s++)
            {
                Vector3 a, b;
                Vector3 facing;
                if (s == 0) { a = new Vector3(-hw, 0, -hd); b = new Vector3(hw, 0, -hd); facing = Vector3.back; }
                else if (s == 1) { a = new Vector3(hw, 0, -hd); b = new Vector3(hw, 0, hd); facing = Vector3.right; }
                else if (s == 2) { a = new Vector3(hw, 0, hd); b = new Vector3(-hw, 0, hd); facing = Vector3.forward; }
                else { a = new Vector3(-hw, 0, hd); b = new Vector3(-hw, 0, -hd); facing = Vector3.left; }

                float len = Vector3.Distance(a, b);
                int colsSide = Mathf.Max(3, Mathf.RoundToInt(len / 3.4f));
                float cellS = len / colsSide;
                float winWS = cellS * 0.62f;

                // 下墙带
                mb.Wall(a, b, y0, y0 + sill, uvS, facing);
                // 上墙带
                mb.Wall(a, b, y0 + sill + winH, y0 + fh, uvS, facing);

                // 窗间垛（把这一面切成若干墩子）
                Vector3 dir = (b - a).normalized;
                for (int c = 0; c <= colsSide; c++)
                {
                    float x0 = c * cellS - (c == 0 ? 0f : winWS * 0.5f);
                    float x1 = c * cellS + (c == colsSide ? 0f : winWS * 0.5f);
                    x0 = Mathf.Clamp(x0, 0f, len);
                    x1 = Mathf.Clamp(x1, x0, len);
                    if (x1 - x0 < 0.05f) continue;

                    Vector3 pa = a + dir * x0;
                    Vector3 pb = a + dir * x1;
                    mb.Wall(pa, pb, y0 + sill, y0 + sill + winH, uvS, facing);
                }
            }
            return mb.ToMesh("Wall_F" + floorIndex);
        }

        Mesh BuildFloorGlassMesh(float w, float d, float y0, float fh, int floorIndex)
        {
            var mb = new MeshBuilder();
            float hw = w * 0.5f, hd = d * 0.5f;
            float sill = 0.95f, winH = 1.45f;

            for (int s = 0; s < 4; s++)
            {
                Vector3 a, b; Vector3 facing;
                if (s == 0) { a = new Vector3(-hw + 0.1f, 0, -hd + 0.02f); b = new Vector3(hw - 0.1f, 0, -hd + 0.02f); facing = Vector3.back; }
                else if (s == 1) { a = new Vector3(hw - 0.02f, 0, -hd + 0.1f); b = new Vector3(hw - 0.02f, 0, hd - 0.1f); facing = Vector3.right; }
                else if (s == 2) { a = new Vector3(hw - 0.1f, 0, hd - 0.02f); b = new Vector3(-hw + 0.1f, 0, hd - 0.02f); facing = Vector3.forward; }
                else { a = new Vector3(-hw + 0.02f, 0, hd - 0.1f); b = new Vector3(-hw + 0.02f, 0, -hd + 0.1f); facing = Vector3.left; }

                float len = Vector3.Distance(a, b);
                int colsSide = Mathf.Max(3, Mathf.RoundToInt(len / 3.4f));
                float cellS = len / colsSide;
                float winWS = cellS * 0.62f;

                Vector3 dir = (b - a).normalized;
                for (int c = 0; c < colsSide; c++)
                {
                    float cx = (c + 0.5f) * cellS;
                    Vector3 p0 = a + dir * (cx - winWS * 0.5f);
                    Vector3 p1 = a + dir * (cx + winWS * 0.5f);
                    // 玻璃稍微往里缩一点点
                    Vector3 inset = facing * -0.01f;
                    mb.Wall(p0 + inset, p1 + inset, y0 + sill, y0 + sill + winH, 0.5f, facing);
                }
            }
            return mb.ToMesh("Glass_F" + floorIndex);
        }

        Mesh BuildDetailMesh(float w, float d, float y0, float fh, int floorIndex, int seed)
        {
            var mb = new MeshBuilder();
            float hw = w * 0.5f, hd = d * 0.5f;

            // 空调外机（偏心挂在某侧墙上）
            var rng = new System.Random(seed + floorIndex * 7);
            int side = rng.Next(4);
            float along = ((float)rng.NextDouble() - 0.5f) * 0.6f * w;
            Vector3 outDir;
            Vector3 pos;
            if (side == 0) { outDir = Vector3.back; pos = new Vector3(along, y0 + 0.45f, -hd - 0.28f); }
            else if (side == 1) { outDir = Vector3.right; pos = new Vector3(hw + 0.28f, y0 + 0.45f, along); }
            else if (side == 2) { outDir = Vector3.forward; pos = new Vector3(along, y0 + 0.45f, hd + 0.28f); }
            else { outDir = Vector3.left; pos = new Vector3(-hw - 0.28f, y0 + 0.45f, along); }

            Vector3 boxSize = (side % 2 == 0) ? new Vector3(0.95f, 0.55f, 0.30f) : new Vector3(0.30f, 0.55f, 0.95f);
            mb.Box(pos, boxSize, 1.4f);

            // 雨水管：沿角部竖管
            mb.Cylinder(new Vector3(hw + 0.10f, y0, hd + 0.10f), 0.05f, fh, 5, Vector3.up);

            return mb.ToMesh("Detail_F" + floorIndex);
        }

        Mesh BuildRoofMesh(float w, float d, float H)
        {
            var mb = new MeshBuilder();
            float hw = w * 0.5f, hd = d * 0.5f;
            // 屋顶板
            mb.Box(new Vector3(0f, H + 0.12f, 0f), new Vector3(w + 0.2f, 0.24f, d + 0.2f), 0.35f);
            // 女儿墙
            mb.Wall(new Vector3(-hw, 0, -hd), new Vector3(hw, 0, -hd), H + 0.24f, H + 0.95f, 0.35f, Vector3.back);
            mb.Wall(new Vector3(hw, 0, -hd), new Vector3(hw, 0, hd), H + 0.24f, H + 0.95f, 0.35f, Vector3.right);
            mb.Wall(new Vector3(hw, 0, hd), new Vector3(-hw, 0, hd), H + 0.24f, H + 0.95f, 0.35f, Vector3.forward);
            mb.Wall(new Vector3(-hw, 0, hd), new Vector3(-hw, 0, -hd), H + 0.24f, H + 0.95f, 0.35f, Vector3.left);
            // 水箱
            mb.Box(new Vector3(hw * 0.35f, H + 1.35f, hd * 0.25f), new Vector3(2.2f, 1.7f, 2.2f), 0.6f);
            // 天线
            mb.Cylinder(new Vector3(-hw * 0.5f, H + 0.24f, -hd * 0.4f), 0.05f, 3.2f, 5, Vector3.up);
            return mb.ToMesh("Roof");
        }

        Vector3 WallChunkPosition(float w, float d, float y0, float fh, int side, int k)
        {
            float hw = w * 0.5f, hd = d * 0.5f;
            float half = 0.25f;                      // 分两半
            float cy = y0 + fh * 0.5f;
            if (side == 0) return new Vector3((k == 0 ? -0.5f : 0.5f) * w * 0.5f, cy, -hd + 0.15f);
            if (side == 1) return new Vector3(hw - 0.15f, cy, (k == 0 ? -0.5f : 0.5f) * d * 0.5f);
            if (side == 2) return new Vector3((k == 0 ? 0.5f : -0.5f) * w * 0.5f, cy, hd - 0.15f);
            return new Vector3(-hw + 0.15f, cy, (k == 0 ? -0.5f : 0.5f) * d * 0.5f);
        }

        Vector3 WallChunkScale(float w, float d, int side)
        {
            if (side % 2 == 0) return new Vector3(w * 0.52f, floorHeight * 0.92f, 0.42f);
            return new Vector3(0.42f, floorHeight * 0.92f, d * 0.52f);
        }

        void AddMeshChild(Transform parent, string name, Mesh mesh, Material mat, bool addCollider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            if (addCollider)
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                mc.convex = false;
            }
        }

        // ------------- 远景剪影 -------------
        void BuildSkyline()
        {
            var go = new GameObject("Skyline");
            go.transform.SetParent(transform, false);
            var mat = new Material(ProceduralMaterials.ShellMaterial(PowderMaterial.Concrete));
            mat.SetColor("_BaseColor", new Color(0.35f, 0.38f, 0.45f));
            for (int i = 0; i < 14; i++)
            {
                float ang = (float)i / 14f * Mathf.PI * 2f;
                float r = 95f + (i % 4) * 12f;
                float h = 30f + (i * 37 % 40);
                var mb = new MeshBuilder();
                float w = 10f + (i % 3) * 5f;
                mb.Box(new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, w), 0.15f);
                var bg = new GameObject("Bg_" + i);
                bg.transform.SetParent(go.transform, false);
                bg.transform.position = new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                bg.transform.rotation = Quaternion.Euler(0f, -ang * Mathf.Rad2Deg, 0f);
                var mf = bg.AddComponent<MeshFilter>();
                mf.mesh = mb.ToMesh("Bg_" + i);
                bg.AddComponent<MeshRenderer>().sharedMaterial = mat;
            }
        }

        // ------------- 玩家 -------------
        public FirstPersonController player;
        public WeaponSystem weapons;

        void BuildPlayer()
        {
            var pgo = new GameObject("Player");
            pgo.transform.SetParent(transform, false);
            pgo.transform.position = new Vector3(0f, 0.2f, -16f);

            var cc = pgo.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.35f; cc.slopeLimit = 45f;

            var fp = pgo.AddComponent<FirstPersonController>();
            player = fp;
            fp.walkSpeed = 4.6f; fp.sprintSpeed = 7.2f; fp.jumpHeight = 1.25f; fp.gravity = -22f;
            fp.headHeight = 1.68f;

            var head = new GameObject("Head");
            head.transform.SetParent(pgo.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.68f, 0f);
            fp.head = head.transform;

            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(head.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.fieldOfView = 75f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 220f;
            camGo.AddComponent<AudioListener>();
            if (perfManager != null) perfManager.mainCamera = cam;

            // 第一人称武器挂点（简单方块示意即可，模型可后续替换）
            var weaponRoot = new GameObject("WeaponRoot");
            weaponRoot.transform.SetParent(camGo.transform, false);
            weaponRoot.transform.localPosition = new Vector3(0.26f, -0.20f, 0.42f);

            var gunModel = new GameObject("GunModel");
            gunModel.transform.SetParent(weaponRoot.transform, false);
            var gm = new MeshBuilder();
            gm.Box(new Vector3(0f, 0f, 0.18f), new Vector3(0.06f, 0.08f, 0.42f), 1f);
            var gmf = gunModel.AddComponent<MeshFilter>();
            gmf.mesh = gm.ToMesh("GunModel");
            var gmr = gunModel.AddComponent<MeshRenderer>();
            gmr.sharedMaterial = ProceduralMaterials.ChunkMaterial(PowderMaterial.Steel);

            var muzzle = new GameObject("MuzzlePoint");
            muzzle.transform.SetParent(weaponRoot.transform, false);
            muzzle.transform.localPosition = new Vector3(0f, 0.03f, 0.42f);

            var ws = pgo.AddComponent<WeaponSystem>();
            weapons = ws;
            ws.controller = fp;
            ws.weaponRoot = weaponRoot.transform;
            ws.muzzlePoint = muzzle.transform;
            ws.audioSource = pgo.AddComponent<AudioSource>();
            ws.audioSource.spatialBlend = 0f;
            ws.audioSource.playOnAwake = false;
            ws.projectilePrefab = BuildRocketPrefab();
            ws.BuildDefaultWeapons();
            // 给默认武器配上音效（程序化）
            for (int i = 0; i < ws.weapons.Count; i++)
            {
                var w = ws.weapons[i];
                int idx = i;
                w.fireClip = BuildTone("Fire_" + w.id, w.fireMode == WeaponFireMode.Melee ? 240f : 380f + i * 40f,
                    w.fireMode == WeaponFireMode.Melee ? 0.06f : 0.12f, w.fireMode == WeaponFireMode.Projectile);
                w.reloadClip = BuildTone("Reload_" + w.id, 300f, 0.08f, false);
                w.emptyClip = BuildTone("Empty", 700f, 0.04f, false);
                w.impactClip = BuildTone("Impact_" + w.id, 160f, 0.09f, false);
            }
            // 火箭筒用爆炸音效
            if (ws.weapons.Count > 5) ws.weapons[5].fireClip = BuildNoise("RocketFire", 0.6f);

            // 触屏输入 + HUD
            var router = pgo.AddComponent<MobileInputRouter>();
            router.controller = fp;
            router.weaponSystem = ws;
            router.editorSimulateTouch = false;  // PC 上默认用键盘鼠标；想模拟触屏改成 true

            var hud = pgo.AddComponent<PowderHUD>();
            hud.weapons = ws;
            hud.controller = fp;

            // 初始视角朝向城市中心
            fp.Teleport(new Vector3(0f, 0.2f, -16f), 0f);
        }

        GameObject BuildRocketPrefab()
        {
            var go = new GameObject("PF_Rocket");
            var mr = go.AddComponent<MeshRenderer>();
            var mf = go.AddComponent<MeshFilter>();
            var mb = new MeshBuilder();
            mb.Cylinder(new Vector3(0f, 0f, 0f), 0.05f, 0.35f, 8, Vector3.forward);
            mf.mesh = mb.ToMesh("Rocket");
            mr.sharedMaterial = ProceduralMaterials.ChunkMaterial(PowderMaterial.Steel);
            var proj = go.AddComponent<PowderProjectile>();
            proj.radius = 0.12f;
            proj.lifeSeconds = 6f;
            proj.explodeClip = BuildNoise("RocketExplode", 1.2f);
            return go;
        }

        // ------------- 粒子预制体 -------------
        ParticleSystem BuildPuffPrefab()
        {
            var go = new GameObject("PF_Puff");
            go.SetActive(false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 1f;
            main.startLifetime = 2.6f;
            main.startSpeed = 0.2f;
            main.startSize = 0.8f;
            main.startColor = Color.white;
            main.maxParticles = 40;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 0f;
            em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 8) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.3f;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.55f), new Keyframe(0.4f, 1.15f), new Keyframe(1f, 1.7f)));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f),
                    new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.4f;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = ProceduralMaterials.ParticleMaterial("M_Particle_Puff", ProceduralTextures.Puff, 0.55f);
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.alignment = ParticleSystemRenderSpace.View;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.maxParticleSize = 2f;

            return ps;
        }

        ParticleSystem BuildGritPrefab()
        {
            var go = new GameObject("PF_Grit");
            go.SetActive(false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
            main.startColor = Color.white;
            main.maxParticles = 64;
            main.gravityModifier = 0.9f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 0f;
            em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 16) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 0.05f;

            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.bounce = 0.15f;
            collision.dampen = 0.35f;
            collision.lifetimeLoss = 0.2f;
            collision.quality = ParticleSystemCollisionQuality.Low;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = ProceduralMaterials.ParticleMaterial("M_Particle_Grit", ProceduralTextures.Dot, 0.1f);
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.maxParticleSize = 0.2f;

            return ps;
        }

        ParticleSystem BuildGroundDustPrefab()
        {
            var go = new GameObject("PF_GroundDust");
            go.SetActive(false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5.5f);
            main.startSpeed = 0.2f;
            main.startSize = 0.6f;
            main.startColor = new Color(0.75f, 0.73f, 0.68f, 0.55f);
            main.maxParticles = 24;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 0f;
            em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 5) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 85f;           // 近似贴着地面平摊
            shape.radius = 0.8f;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.7f), new Keyframe(1f, 2.2f)));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = ProceduralMaterials.ParticleMaterial("M_Particle_Ground", ProceduralTextures.Puff, 0.45f);
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.maxParticleSize = 4f;

            return ps;
        }

        ParticleSystem BuildSparkPrefab()
        {
            var go = new GameObject("PF_Spark");
            go.SetActive(false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 0.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 9f);
            main.startSize = 0.03f;
            main.startColor = new Color(1f, 0.8f, 0.3f);
            main.maxParticles = 32;
            main.gravityModifier = 0.5f;

            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 0f;
            em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 10) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 40f;
            shape.radius = 0.02f;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = ProceduralMaterials.ParticleMaterial("M_Particle_Spark", ProceduralTextures.Dot, 0.0f);
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 3.5f;
            r.velocityScale = 0.4f;

            return ps;
        }

        // ------------- 程序化音效 -------------
        AudioClip BuildTone(string name, float freq, float duration, bool metal)
        {
            int sr = 44100;
            int n = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t / (duration * 0.35f));
                float w = Mathf.Sin(t * freq * Mathf.PI * 2f);
                if (metal) w += 0.4f * Mathf.Sin(t * freq * 2.7f * Mathf.PI * 2f) + 0.25f * Mathf.Sin(t * freq * 5.3f * Mathf.PI * 2f);
                float s = w * env * 0.5f;
                data[i] = s;
            }
            var clip = AudioClip.Create(name, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        AudioClip BuildNoise(string name, float duration)
        {
            int sr = 44100;
            int n = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
            var data = new float[n];
            var rng = new System.Random(12345);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t / (duration * 0.45f));
                float white = (float)rng.NextDouble() * 2f - 1f;
                lp = Mathf.Lerp(lp, white, 0.18f);      // 低通 → 更像爆炸
                data[i] = lp * env * 0.8f;
            }
            var clip = AudioClip.Create(name, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

namespace PowderCity
{
    /// <summary>没有任何场景内容时，进入 Play 也会自动创建 AutoBootstrap 并生成城市</summary>
    public static class AutoBootstrapRuntime
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (AutoBootstrap.Instance != null) return;
            if (Object.FindObjectOfType<PowderManager>() != null) return;   // 已有手工场景就不介入
            var go = new GameObject("AutoBootstrap");
            go.AddComponent<AutoBootstrap>();
            Debug.Log("[PowderCity] 没有检测到手工场景，已自动创建 AutoBootstrap，开始生成城市。");
        }
    }
}
