// PowderDeformation —— 建筑被破坏时对命中点做"局部网格塌陷"的运行时辅助
// 预切割 + 局部隐藏替换的补充手段：命中点附近的顶点朝内被拉伸成粉坑。
// 只在预切割碎块不够精确时使用（例如刀口要"锐利"），代价是每个受影响网格一份 Mesh。
// 移动端默认关闭 (enabled = false)，用"预切割碎块 + 贴花"方案即可，性能更好。
using System.Collections.Generic;
using UnityEngine;

namespace PowderCity
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class PowderDeformation : MonoBehaviour
    {
        public float pushStrength = 0.22f;
        public float influencePadding = 0.15f;

        Mesh _mesh;
        Vector3[] _verts;
        Vector3[] _baseVerts;
        bool _dirty;

        void Awake()
        {
            var mf = GetComponent<MeshFilter>();
            _mesh = mf.mesh;                                   // 实例化一份
            _baseVerts = _mesh.vertices;
            _verts = (Vector3[])_baseVerts.Clone();
        }

        /// <summary>在 worldPoint 附近塌进去一个半径 radius 的坑（世界空间）</summary>
        public void Dent(Vector3 worldPoint, Vector3 worldNormal, float radius, float depth)
        {
            if (_mesh == null) return;

            Transform tr = transform;
            Vector3 localPoint = tr.InverseTransformPoint(worldPoint);
            Vector3 localNormal = tr.InverseTransformDirection(worldNormal).normalized;
            float r = radius + influencePadding;

            bool changed = false;
            for (int i = 0; i < _verts.Length; i++)
            {
                Vector3 v = _baseVerts[i];
                float d = Vector3.Distance(v, localPoint);
                if (d >= r) continue;

                float falloff = 1f - (d / r);
                falloff = falloff * falloff * (3f - 2f * falloff);   // smoothstep
                Vector3 dir = (_baseVerts[i] - localPoint).normalized;
                if (Vector3.Dot(dir, localNormal) < -0.2f) continue;  // 只推正面

                _verts[i] = _baseVerts[i] - localNormal * (depth * falloff * pushStrength);
                changed = true;
            }

            if (changed)
            {
                _dirty = true;
                _mesh.vertices = _verts;
                _mesh.RecalculateNormals();
                _mesh.RecalculateBounds();
            }
        }

        void LateUpdate()
        {
            if (!_dirty) return;
            _dirty = false;
        }

        public void ResetDents()
        {
            if (_mesh == null) return;
            _verts = (Vector3[])_baseVerts.Clone();
            _mesh.vertices = _verts;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
        }
    }
}
