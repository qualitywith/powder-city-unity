// ProceduralMaterials —— 运行时创建所有材质（不依赖任何 .mat 资产）
// 用的是 Unity 内置的 URP/Lit（"Universal Render Pipeline/Lit"）和自定义 Shader（Assets/Shaders 下）。
// 如果工程以 Built-in 管线打开，会自动退化到 "Standard" Shader，保证仍然能跑（只是没有 URP 后处理）。
using UnityEngine;
using UnityEngine.Rendering;

namespace PowderCity
{
    public static class ProceduralMaterials
    {
        static bool _urpChecked;
        static bool _isUrp;

        public static bool IsURP
        {
            get
            {
                if (!_urpChecked)
                {
                    _urpChecked = true;
                    var rp = GraphicsSettings.currentRenderPipeline;
                    _isUrp = rp != null && rp.GetType().Name.Contains("Universal");
                }
                return _isUrp;
            }
        }

        static Shader LitShader
        {
            get
            {
                if (IsURP)
                {
                    var s = Shader.Find("Universal Render Pipeline/Lit");
                    if (s != null) return s;
                }
                var s2 = Shader.Find("Standard");
                if (s2 != null) return s2;
                return Shader.Find("Sprites/Default");
            }
        }

        static Shader FindCustom(string name, string fallback)
        {
            var s = Shader.Find(name);
            if (s != null) return s;
            s = Shader.Find(fallback);
            if (s != null) return s;
            return LitShader;
        }

        static void SetPBR(Material m, Texture2D albedo, Texture2D normal, float metallic, float smoothness, Color tint)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", albedo);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", albedo);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Color")) m.SetColor("_Color", tint);
            if (m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normal);
                m.EnableKeyword("_NORMALMAP");
                if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1f);
            }
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        }

        // ---------------- 建筑外壳（可溶解） ----------------
        public static Material ShellMaterial(PowderMaterial mat)
        {
            var sh = FindCustom("PowderCity/DissolveLit", "Universal Render Pipeline/Lit");
            var m = new Material(sh) { name = "M_Shell_" + mat };

            Texture2D albedo = ProceduralTextures.ConcreteAlbedo;
            Texture2D normal = ProceduralTextures.ConcreteNormal;
            float metallic = 0f, smooth = 0.3f;
            Color tint = Color.white;

            switch (mat)
            {
                case PowderMaterial.Tile:
                    albedo = ProceduralTextures.TileAlbedo; normal = ProceduralTextures.TileNormal; smooth = 0.55f; break;
                case PowderMaterial.Glass:
                    albedo = ProceduralTextures.GlassAlbedo; normal = null; metallic = 0.85f; smooth = 0.92f; break;
                case PowderMaterial.Steel:
                    albedo = ProceduralTextures.SteelAlbedo; normal = ProceduralTextures.SteelNormal; metallic = 0.8f; smooth = 0.5f; break;
                case PowderMaterial.Wood:
                    albedo = ProceduralTextures.ConcreteAlbedo; tint = new Color(0.75f, 0.56f, 0.36f); smooth = 0.2f; break;
            }

            SetPBR(m, albedo, normal, metallic, smooth, tint);
            if (m.HasProperty("_DissolveNoise")) m.SetTexture("_DissolveNoise", ProceduralTextures.Noise);
            if (m.HasProperty("_EdgeColor")) m.SetColor("_EdgeColor", new Color(0.95f, 0.93f, 0.88f, 1f));
            return m;
        }

        // ---------------- 预切割碎块 ----------------
        public static Material ChunkMaterial(PowderMaterial mat)
        {
            var sh = FindCustom("PowderCity/ChunkLit", "Universal Render Pipeline/Lit");
            var m = new Material(sh) { name = "M_Chunk_" + mat };

            Texture2D albedo = ProceduralTextures.ConcreteAlbedo;
            Texture2D normal = ProceduralTextures.ConcreteNormal;
            float metallic = 0f, smooth = 0.3f;
            Color tint = Color.white;

            switch (mat)
            {
                case PowderMaterial.Tile:
                    albedo = ProceduralTextures.TileAlbedo; normal = ProceduralTextures.TileNormal; smooth = 0.55f; break;
                case PowderMaterial.Glass:
                    albedo = ProceduralTextures.GlassAlbedo; normal = null; metallic = 0.85f; smooth = 0.92f; break;
                case PowderMaterial.Steel:
                    albedo = ProceduralTextures.SteelAlbedo; normal = ProceduralTextures.SteelNormal; metallic = 0.8f; smooth = 0.5f; break;
            }

            SetPBR(m, albedo, normal, metallic, smooth, tint);
            if (m.HasProperty("_PowderNoise")) m.SetTexture("_PowderNoise", ProceduralTextures.Noise);
            if (m.HasProperty("_PowderEdgeColor")) m.SetColor("_PowderEdgeColor", new Color(0.90f, 0.88f, 0.84f, 1f));
            return m;
        }

        // ---------------- 粉末堆 ----------------
        public static Material PowderPileMaterial()
        {
            var m = new Material(LitShader) { name = "M_PowderPile" };
            SetPBR(m, ProceduralTextures.PileAlbedo, ProceduralTextures.PileNormal, 0f, 0.08f, Color.white);
            return m;
        }

        // ---------------- 道路 ----------------
        public static Material RoadMaterial()
        {
            var m = new Material(LitShader) { name = "M_Road" };
            SetPBR(m, ProceduralTextures.RoadAlbedo, ProceduralTextures.ConcreteNormal, 0f, 0.25f, Color.white);
            return m;
        }

        // ---------------- 贴花（Quad 贴片） ----------------
        public static Material DecalMaterial(string name, Texture2D mask, float edgeNoiseScale, float edgeSoftness)
        {
            var sh = FindCustom("PowderCity/DecalPowder", "Sprites/Default");
            var m = new Material(sh) { name = name };
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", mask);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", mask);
            if (m.HasProperty("_NoiseMap")) m.SetTexture("_NoiseMap", ProceduralTextures.Noise);
            if (m.HasProperty("_EdgeNoiseScale")) m.SetFloat("_EdgeNoiseScale", edgeNoiseScale);
            if (m.HasProperty("_EdgeSoftness")) m.SetFloat("_EdgeSoftness", edgeSoftness);
            if (m.HasProperty("_DecalColor")) m.SetColor("_DecalColor", new Color(0.72f, 0.70f, 0.66f, 1f));
            if (m.HasProperty("_DecalAlpha")) m.SetFloat("_DecalAlpha", 1f);
            return m;
        }

        // ---------------- 粒子 ----------------
        public static Material ParticleMaterial(string name, Texture2D tex, float noiseStrength)
        {
            var sh = FindCustom("PowderCity/PowderParticle", "Sprites/Default");
            var m = new Material(sh) { name = name };
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            if (m.HasProperty("_NoiseTex")) m.SetTexture("_NoiseTex", ProceduralTextures.Noise);
            if (m.HasProperty("_NoiseStrength")) m.SetFloat("_NoiseStrength", noiseStrength);
            if (m.HasProperty("_SoftDistance")) m.SetFloat("_SoftDistance", 0.6f);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            return m;
        }
    }
}
