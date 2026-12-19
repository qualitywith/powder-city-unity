// ProceduralMeshes —— 运行时网格生成工具：高模楼体、窗框、空调外机、钢筋、不规则碎块
// 注意：这里生成的碎块是**不规则岩块**（噪声扰动的多面体），不是方块。
using System.Collections.Generic;
using UnityEngine;

namespace PowderCity
{
    public class MeshBuilder
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> tri = new List<int>();

        public int VertexCount => v.Count;

        /// <summary>加一个四边形（按 v0→v1→v2→v3 逆时针看正面）</summary>
        public void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 uv0, Vector2 uv1,
            Vector2 uv2, Vector2 uv3, Vector3 normal)
        {
            int b = v.Count;
            v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
            n.Add(normal); n.Add(normal); n.Add(normal); n.Add(normal);
            uv.Add(uv0); uv.Add(uv1); uv.Add(uv2); uv.Add(uv3);
            tri.Add(b); tri.Add(b + 1); tri.Add(b + 2);
            tri.Add(b); tri.Add(b + 2); tri.Add(b + 3);
        }

        /// <summary>轴对齐盒子（自定义尺寸、材质 UV 按世界尺度铺）</summary>
        public void Box(Vector3 center, Vector3 size, float uvScale = 0.5f)
        {
            Vector3 h = size * 0.5f;
            Vector3 p000 = center + new Vector3(-h.x, -h.y, -h.z);
            Vector3 p100 = center + new Vector3(+h.x, -h.y, -h.z);
            Vector3 p010 = center + new Vector3(-h.x, +h.y, -h.z);
            Vector3 p110 = center + new Vector3(+h.x, +h.y, -h.z);
            Vector3 p001 = center + new Vector3(-h.x, -h.y, +h.z);
            Vector3 p101 = center + new Vector3(+h.x, -h.y, +h.z);
            Vector3 p011 = center + new Vector3(-h.x, +h.y, +h.z);
            Vector3 p111 = center + new Vector3(+h.x, +h.y, +h.z);

            float ux = size.x * uvScale, uy = size.y * uvScale, uz = size.z * uvScale;

            // -Z
            Quad(p010, p110, p100, p000, new Vector2(0, uy), new Vector2(ux, uy), new Vector2(ux, 0), new Vector2(0, 0), Vector3.back);
            // +Z
            Quad(p001, p101, p111, p011, new Vector2(0, 0), new Vector2(ux, 0), new Vector2(ux, uy), new Vector2(0, uy), Vector3.forward);
            // -X
            Quad(p000, p100, p101, p001, new Vector2(0, 0), new Vector2(uz, 0), new Vector2(uz, uy), new Vector2(0, uy), Vector3.left);
            // +X
            Quad(p110, p010, p011, p111, new Vector2(0, 0), new Vector2(uz, 0), new Vector2(uz, uy), new Vector2(0, uy), Vector3.right);
            // +Y
            Quad(p010, p011, p111, p110, new Vector2(0, 0), new Vector2(0, uz), new Vector2(ux, uz), new Vector2(ux, 0), Vector3.up);
            // -Y
            Quad(p001, p101, p100, p000, new Vector2(0, 0), new Vector2(ux, 0), new Vector2(ux, uz), new Vector2(0, uz), Vector3.down);
        }

        /// <summary>竖直墙面（给定中心线两端 + 底/顶高度），带 UV 平铺</summary>
        public void Wall(Vector3 a, Vector3 b, float y0, float y1, float uvScale, Vector3 facing)
        {
            Vector3 up = Vector3.up * (y1 - y0);
            float len = Vector3.Distance(new Vector3(a.x, 0, a.z), new Vector3(b.x, 0, b.z));
            Vector3 a0 = new Vector3(a.x, y0, a.z);
            Vector3 b0 = new Vector3(b.x, y0, b.z);
            Vector3 a1 = a0 + up;
            Vector3 b1 = b0 + up;
            float uy = (y1 - y0) * uvScale, ux = len * uvScale;

            // 用叉积保证朝向正确
            Vector3 ab = (b0 - a0).normalized;
            Vector3 nrm = Vector3.Cross(up.normalized, ab).normalized;
            if (Vector3.Dot(nrm, facing) < 0f) nrm = -nrm;

            // 双面（薄墙，两面都画）
            Quad(a0, b0, b1, a1, new Vector2(0, 0), new Vector2(ux, 0), new Vector2(ux, uy), new Vector2(0, uy), nrm);
            Quad(b0, a0, a1, b1, new Vector2(0, 0), new Vector2(ux, 0), new Vector2(ux, uy), new Vector2(0, uy), -nrm);
        }

        /// <summary>圆柱（钢筋、天线、水管）</summary>
        public void Cylinder(Vector3 basePos, float radius, float height, int sides, Vector3 axis)
        {
            axis = axis.normalized;
            Vector3 t1 = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 t2 = Vector3.Cross(axis, t1).normalized;

            for (int i = 0; i < sides; i++)
            {
                float a0 = (float)i / sides * Mathf.PI * 2f;
                float a1 = (float)(i + 1) / sides * Mathf.PI * 2f;
                Vector3 d0 = t1 * Mathf.Cos(a0) + t2 * Mathf.Sin(a0);
                Vector3 d1 = t1 * Mathf.Cos(a1) + t2 * Mathf.Sin(a1);

                Vector3 p0 = basePos + d0 * radius;
                Vector3 p1 = basePos + d1 * radius;
                Vector3 p2 = p1 + axis * height;
                Vector3 p3 = p0 + axis * height;
                Vector3 nrm = ((d0 + d1) * 0.5f).normalized;
                Quad(p0, p1, p2, p3, new Vector2(a0, 0), new Vector2(a1, 0), new Vector2(a1, height), new Vector2(a0, height), nrm);
            }
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh();
            m.name = name;
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }
    }

    /// <summary>不规则岩块网格（破碎的混凝土块，非方块）</summary>
    public static class ProceduralChunkMesh
    {
        static readonly Dictionary<long, Mesh> _cache = new Dictionary<long, Mesh>();

        /// <summary>生成一个不规则块：噪声扰动的细分八面体，带随机缩放</summary>
        public static Mesh Get(int seed, Vector3 scale)
        {
            long key = ((long)seed) * 31 + (int)(scale.x * 100) * 7 + (int)(scale.y * 100) * 131 + (int)(scale.z * 100) * 977;
            if (_cache.TryGetValue(key, out Mesh cached) && cached != null) return cached;

            // 基础：二十面体
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] baseVerts =
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
            };
            int[] baseTris =
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };

            // 每个三角面独立顶点（硬边，看起来像断面）
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var rng = new System.Random(seed);

            // 每个顶点方向做小幅噪声扰动
            System.Func<Vector3, Vector3> jitter = (p) =>
            {
                float h1 = Mathf.PerlinNoise(p.x * 1.7f + seed * 0.13f, p.y * 1.7f + seed * 0.31f) - 0.5f;
                float h2 = Mathf.PerlinNoise(p.z * 2.1f + seed * 0.17f, p.x * 2.3f + seed * 0.07f) - 0.5f;
                float h3 = Mathf.PerlinNoise(p.y * 1.9f + seed * 0.23f, p.z * 1.9f + seed * 0.29f) - 0.5f;
                return p + new Vector3(h1, h2, h3) * 0.32f;
            };

            Vector3[] J = new Vector3[baseVerts.Length];
            for (int i = 0; i < baseVerts.Length; i++)
            {
                J[i] = jitter(baseVerts[i].normalized) * 0.58f;
            }

            // 中心偏移（让碎块不对称）
            Vector3 center = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f,
                (float)rng.NextDouble() - 0.5f) * 0.10f;

            var uvs = new List<Vector2>();
            for (int f = 0; f < baseTris.Length; f += 3)
            {
                Vector3 a = J[baseTris[f]], b = J[baseTris[f + 1]], c = J[baseTris[f + 2]];
                Vector3 nrm = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(nrm, a + b + c) < 0f) { Vector3 tmp = b; b = c; c = tmp; }
                int idx = verts.Count;
                Vector3 sa = Vector3.Scale(a + center, scale) * 0.85f;
                Vector3 sb = Vector3.Scale(b + center, scale) * 0.85f;
                Vector3 sc = Vector3.Scale(c + center, scale) * 0.85f;
                verts.Add(sa); verts.Add(sb); verts.Add(sc);
                uvs.Add(new Vector2(sa.x, sa.y) * 0.6f); uvs.Add(new Vector2(sb.x, sb.y) * 0.6f); uvs.Add(new Vector2(sc.x, sc.y) * 0.6f);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
            }

            var m = new Mesh();
            m.name = "Chunk_" + seed;
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            m.RecalculateTangents();

            _cache[key] = m;
            return m;
        }
    }
}
