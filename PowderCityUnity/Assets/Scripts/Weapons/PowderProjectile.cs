// PowderProjectile —— 火箭弹 / 榴弹
// 用 SphereCast 检测碰撞（防高速穿墙），命中后调用 PowderManager.Blast。
using UnityEngine;

namespace PowderCity
{
    public class PowderProjectile : MonoBehaviour
    {
        public float lifeSeconds = 6f;
        public float radius = 0.12f;
        public GameObject trailFx;
        public AudioClip flightClip;
        public AudioClip explodeClip;

        Vector3 _velocity;
        float _gravity;
        float _blastRadius = 7f;
        float _energy = 100000f;
        float _age;
        GameObject _owner;
        bool _detonated;

        public void Launch(Vector3 velocity, float gravity, float blastRadius, float energy, GameObject owner)
        {
            _velocity = velocity;
            _gravity = gravity;
            _blastRadius = blastRadius;
            _energy = energy;
            _owner = owner;
            if (flightClip != null) AudioSource.PlayClipAtPoint(flightClip, transform.position, 0.6f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (_age > lifeSeconds) { Detonate(transform.position); return; }

            if (_gravity > 0f) _velocity.y -= _gravity * dt;

            Vector3 from = transform.position;
            float dist = _velocity.magnitude * dt;
            Vector3 dir = _velocity.normalized;

            if (dist > 0.0001f && Physics.SphereCast(from, radius, dir, out RaycastHit hit, dist, ~0, QueryTriggerInteraction.Ignore))
            {
                Detonate(hit.point);
                return;
            }

            transform.position = from + _velocity * dt;
            if (_velocity.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(_velocity);
        }

        void OnCollisionEnter(Collision col)
        {
            if (_detonated) return;
            Detonate(col.GetContact(0).point);
        }

        void Detonate(Vector3 at)
        {
            if (_detonated) return;
            _detonated = true;

            if (PowderManager.Instance != null)
            {
                PowderManager.Instance.Blast(at, _blastRadius, _energy);
            }

            if (explodeClip != null) AudioSource.PlayClipAtPoint(explodeClip, at, 1f);

            // 给玩家震屏
            if (FirstPersonController.Instance != null)
            {
                float d = Vector3.Distance(FirstPersonController.Instance.transform.position, at);
                float k = Mathf.Clamp01(1f - d / (_blastRadius * 6f));
                FirstPersonController.Instance.AddShake(4f * k);
            }

            Destroy(gameObject);
        }
    }
}
