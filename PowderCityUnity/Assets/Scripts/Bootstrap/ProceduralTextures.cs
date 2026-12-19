// ProceduralTextures —— 运行时程序化贴图（无需编辑器资产）
// 生成：混凝土/瓷砖/玻璃/钢筋 的 Albedo + Normal，噪声，刀口/弹孔/爆炸贴花遮罩，粒子云团。
// 全部 256~512，移动端安全。
using UnityEngine;

namespace PowderCity
{
    public static class ProceduralTextures
    {
        static Texture2D _noise, _puff, _dot, _slash, _splat;
        static Texture2D _concreteA, _concreteN, _tileA, _tileN, _glassA, _steelA, _steelN, _pileA, _pileN, _roadA;

        // ---------------- 噪声 ----------------
        public static Texture2D Noise
        {
            get
            {
                if (_noise == null) _noise = BuildFbm(256, 7, 1234, true);
                return _noise;
            }
        }

        // ---------------- 粒子 / 贴花遮罩 ----------------
        public static Texture2D Puff
        {
            get
            {
                if (_puff == null) _puff = BuildPuff(256);
                return _puff;
            }
        }

        public static Texture2D Dot
        {
            get
            {
                if (_dot == null) _dot = BuildDot(64);
                return _dot;
            }
        }

        public static Texture2D Slash
        {
            get
            {
                if (_slash == null) _slash = BuildSlash(512, 96);
                return _slash;
            }
        }

        public static Texture2D Splat
        {
            get
            {
                if (_splat == null) _splat = BuildSplat(512);
                return _splat;
            }
        }

        // ---------------- 建筑贴图 ----------------
        public static Texture2D ConcreteAlbedo
        {
            get { if (_concreteA == null) _concreteA = BuildSurfaceAlbedo(256, 0.72f, 0.70f, 0.66f, 0.06f, 0.02f); return _concreteA; }
        }
        public static Texture2D ConcreteNormal
        {
            get { if (_concreteN == null) _concreteN = BuildNormalFromNoise(256, 3.2f, 2211); return _concreteN; }
        }
        public static Texture2D TileAlbedo
        {
            get { if (_tileA == null) _tileA = BuildTileAlbedo(256); return _tileA; }
        }
        public static Texture2D TileNormal
        {
            get { if (_tileN == null) _tileN = BuildTileNormal(256); return _tileN; }
        }
        public static Texture2D GlassAlbedo
        {
            get { if (_glassA == null) _glassA = BuildSurfaceAlbedo(128, 0.35f, 0.55f, 0.68f, 0.04f, 0.0f); return _glassA; }
        }
        public static Texture2D SteelAlbedo
        {
            get { if (_steelA == null) _steelA = BuildSurfaceAlbedo(128, 0.45f, 0.44f, 0.42f, 0.08f, 0.0f); return _steelA; }
        }
        public static Texture2D SteelNormal
        {
            get { if (_steelN == null) _steelN = BuildNormalFromNoise(128, 2.0f, 4411); return _steelN; }
        }
        public static Texture2D PileAlbedo
        {
            get { if (_pileA == null) _pileA = BuildSurfaceAlbedo(256, 0.80f, 0.78f, 0.72f, 0.05f, 0.0f); return _pileA; }
        }
        public static Texture2D PileNormal
        {
            get { if (_pileN == null) _pileN = BuildNormalFromNoise(256, 4.0f, 9911); return _pileN; }
        }
        public static Texture2D RoadAlbedo
        {
            get { if (_roadA == null) _roadA = BuildSurfaceAlbedo(256, 0.20f, 0.21f, 0.23f, 0.05f, 0.0f); return _roadA; }
        }

        // ========================================================
        // 构建函数
        // ========================================================
        static float Hash(int x, int y, int seed)
        {
            int n = x * 374761393 + y * 668265263 + seed * 1442695041;
            n = (n ^ (n >> 13)) * 1274126177;
            n = n ^ (n >> 16);
            return (n & 0x7fffffff) / (float)0x7fffffff;
        }

        static float ValueNoise(float x, float y, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            float u = fx * fx * (3f - 2f * fx);
            float v = fy * fy * (3f - 2f * fy);
            float a = Hash(xi, yi, seed);
            float b = Hash(xi + 1, yi, seed);
            float c = Hash(xi, yi + 1, seed);
            float d = Hash(xi + 1, yi + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        static float Fbm(float x, float y, int seed, int octaves)
        {
            float sum = 0f, amp = 0.5f, freq = 1f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += ValueNoise(x * freq, y * freq, seed + i * 17) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2f;
            }
            return sum / norm;
        }

        static Texture2D BuildFbm(int size, int octaves, int seed, bool wrap)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float fx = (float)x / size * 4f, fy = (float)y / size * 4f;
                    float v = Fbm(fx, fy, seed, octaves);
                    byte b = (byte)Mathf.Clamp(v * 255f, 0, 255);
                    px[y * size + x] = new Color32(b, b, b, 255);
                }
            }
            t.SetPixels32(px);
            t.wrapMode = TextureWrapMode.Repeat;
            t.Apply(true, true);
            return t;
        }

        static Texture2D BuildPuff(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(u * u + v * v);
                    float radial = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(d));
                    float n = Fbm((x / (float)size) * 5f, (y / (float)size) * 5f, 77, 4);
                    float a = Mathf.Clamp01(radial * (0.55f + 0.55f * n));
                    byte ab = (byte)(a * 255f);
                    px[y * size + x] = new Color32(255, 255, 255, ab);
                }
            }
            t.SetPixels32(px);
            t.wrapMode = TextureWrapMode.Clamp;
            t.Apply(true, true);
            return t;
        }

        static Texture2D BuildDot(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(d * 1.05f));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            t.SetPixels32(px);
            t.wrapMode = TextureWrapMode.Clamp;
            t.Apply(true, true);
            return t;
        }

        /// <summary>刀口遮罩：中间一条横带 + 锯齿边缘</summary>
        static Texture2D BuildSlash(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                    float mid = 0.5f + (Fbm(u * 3f, 0.3f, 31, 3) - 0.5f) * 0.14f;   // 带子稍微弯曲
                    float thickness = 0.30f * (1f - Mathf.Pow(Mathf.Abs(u * 2f - 1f), 2.2f));  // 两端变细
                    thickness = Mathf.Max(0.02f, thickness);
                    float dv = Mathf.Abs(v - mid);
                    float band = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((thickness - dv) / thickness));
                    float n = Fbm(u * 28f, v * 8f, 13, 3);
                    float a = Mathf.Clamp01(band * (0.55f + 0.7f * n));
                    px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            t.SetPixels32(px);
            t.wrapMode = TextureWrapMode.Clamp;
            t.Apply(true, true);
            return t;
        }

        /// <summary>爆炸粉斑：中心实、边缘飞溅</summary>
        static Texture2D BuildSplat(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(u * u + v * v);
                    float ang = Mathf.Atan2(v, u);
                    float n1 = Fbm(Mathf.Cos(ang) * 2f + 4f, Mathf.Sin(ang) * 2f + 4f, 51, 4);
                    float n2 = Fbm((x / (float)size) * 9f, (y / (float)size) * 9f, 9, 3);
                    float edge = 0.55f + 0.42f * n1;
                    float a = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((d - edge * 0.55f) / (edge * 0.45f)));
                    a *= (0.6f + 0.6f * n2);
                    a = Mathf.Clamp01(a);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            t.SetPixels32(px);
            t.wrapMode = TextureWrapMode.Clamp;
            t.Apply(true, true);
            return t;
        }

        static Texture2D BuildSurfaceAlbedo(int size, float r0, float g0, float b0, float grain, float speckle)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float n = Fbm((x / (float)size) * 6f, (y / (float)size) * 6f, 5, 4);
                    float g = (n - 0.5f) * grain * 2f;
                    float sp = 0f;
                    if (speckle > 0f)
                    {
                        float h = Hash(x / 2, y / 2, 7);
                        if (h > 0.985f) sp = speckle;
                        else if (h < 0.015f) sp = -speckle;
                    }
                    float v = 1f + g + sp;
                    px[y * size + x] = new Color32(
                        (byte)Mathf.Clamp(r0 * v * 255f, 0, 255),
                        (byte)Mathf.Clamp(g0 * v * 255f, 0, 255),
                        (byte)Mathf.Clamp(b0 * v * 255f, 0, 255),
                        255);
                }
            }
            t.SetPixels32(px);
            t.wrapMode = TextureWrapMode.Repeat;
            t.Apply(true, true);
            return t;
        }

        static Texture2D BuildNormalFromNoise(int size, float strength, int seed)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var px = new Color32[size * size];
            float[] h = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    h[y * size + x] = Fbm((x / (float)size) * 6f, (y / (float)size) * 6f, seed, 4);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size, xp = (x + 1) % size;
                    int ym = (y - 1 + size) % size, yp = (y + 1) % size;
                    float dx = (h[y * size + xp] - h[y * size + xm]) * strength;
                    float dy = (h[yp * size + x] - h[ym * size + x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    px[y * size + x] = new Color32(
                        (byte)((n.x * 0.5f + 0.5f) * 255f),
                        (byte)((n.y * 0.5f + 0.5f) * 255f),
                        (byte)((n.z * 0.5f + 0.5f) * 255f), 255);
                }
            }
            t.SetPixels32(px);
            t.wrapMode = TextureWrapMode.Repeat;
            t.Apply(true, true);
            return t;
        }

        static Texture2D BuildTileAlbedo(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var px = new Color32[size * size];
            const int cells = 4;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int cx = (x * cells) / size, cy = (y * cells) / size;
                    float u = (x * cells % size) / (float)size, v = (y * cells % size) / (float)size;
                    float n = Fbm((x / (float)size) * 10f, (y / (float)size) * 10f, 61, 3);
                    float grout = (u < 0.045f || v < 0.045f) ? 0.55f : 1f;
                    float tone = 0.80f + Hash(cx, cy, 3) * 0.16f;
                    float v2 = grout * tone * (0.92f + 0.16f * n);
                    px[y * size + x] = new Color32(
                        (byte)Mathf.Clamp(0.86f * v2 * 255f, 0, 255),
                        (byte)Mathf.Clamp(0.84f * v2 * 255f, 0, 255),
                        (byte)Mathf.Clamp(0.78f * v2 * 255f, 0, 255), 255);
                }
            }
            t.SetPixels32(px);
            t.wrapMode = TextureWrapMode.Repeat;
            t.Apply(true, true);
            return t;
        }

        static Texture2D BuildTileNormal(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x * 4 % size) / (float)size, v = (y * 4 % size) / (float)size;
                    float dx = (u < 0.05f ? -0.7f : (u > 0.95f ? 0.7f : 0f));
                    float dy = (v < 0.05f ? -0.7f : (v > 0.95f ? 0.7f : 0f));
                    Vector3 n = new Vector3(dx, dy, 1f).normalized;
                    px[y * size + x] = new Color32(
                        (byte)((n.x * 0.5f + 0.5f) * 255f),
                        (byte)((n.y * 0.5f + 0.5f) * 255f),
                        (byte)((n.z * 0.5f + 0.5f) * 255f), 255);
                }
            }
            t.SetPixels32(px);
            t.wrapMode = TextureWrapMode.Repeat;
            t.Apply(true, true);
            return t;
        }
    }
}
