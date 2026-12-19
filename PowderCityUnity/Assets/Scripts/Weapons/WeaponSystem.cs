// WeaponSystem —— 武器系统：战术刀 / 大锤 / 手枪 / 步枪 / 霰弹枪 / 火箭筒
// · 近战：刀走 SliceCut（沿表面划出一条粉末切口），大锤走 Impact（大范围粉化）
// · 枪械：逐发 Raycast，命中点交给 PowderManager.Impact
// · 火箭筒：生成 PowderProjectile，命中后 PowderManager.Blast
// · 换弹 / 后坐力（抬枪+震屏+武器模型回弹）/ 命中反馈 / 音效接口
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PowderCity
{
    public class WeaponSystem : MonoBehaviour
    {
        public FirstPersonController controller;
        public Transform weaponRoot;                 // 挂第一人称模型的节点（跟随相机）
        public Transform muzzlePoint;                // 枪口

        [Header("武器表（顺序 = 快捷切换顺序）")]
        public List<WeaponConfig> weapons = new List<WeaponConfig>();

        [Header("音效 / 特效")]
        public AudioSource audioSource;
        public GameObject muzzleFlashPrefab;         // 枪口火光（粒子）
        public GameObject projectilePrefab;          // 火箭弹预制体

        [Header("手感")]
        public float weaponKickBack = 0.045f;        // 开火时模型后坐位移
        public float weaponKickReturn = 16f;
        public float weaponSwayAmount = 0.012f;

        [Header("运行时状态")]
        public int currentIndex = 0;
        public int[] ammo;
        public bool reloading;
        public float reloadRemaining;

        public event Action<int, int> OnAmmoChanged;
        public event Action<int> OnWeaponChanged;
        public event Action OnReloadStarted;

        float _nextFireTime;
        bool _fireHeld;
        bool _fireQueued;
        Vector3 _kick;
        Vector3 _baseWeaponPos;
        float _swayTime;

        public WeaponConfig Current =>
            (weapons.Count > 0 && currentIndex >= 0 && currentIndex < weapons.Count) ? weapons[currentIndex] : null;
        public int CurrentAmmo => (ammo != null && currentIndex >= 0 && currentIndex < ammo.Length) ? ammo[currentIndex] : 0;

        void Awake()
        {
            if (controller == null) controller = GetComponent<FirstPersonController>();
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            ammo = new int[weapons.Count];
            for (int i = 0; i < weapons.Count; i++) ammo[i] = weapons[i].magazineSize;
            if (weaponRoot != null) _baseWeaponPos = weaponRoot.localPosition;
        }

        void Start()
        {
            // 没有手填武器表时用默认配置（保证能直接跑）
            if (weapons.Count == 0) BuildDefaultWeapons();
            SetWeapon(0);
        }

        public void BuildDefaultWeapons()
        {
            weapons = new List<WeaponConfig>
            {
                new WeaponConfig { id="knife", displayName="战术刀", fireMode=WeaponFireMode.Melee, impactKind=ImpactKind.Blade,
                    fireRate=1.9f, damageRadius=0.07f, impactEnergy=900f, range=2.4f, meleeDepth=0.05f, meleeCutLength=0.55f,
                    recoilPitch=0.9f, cameraShake=0.25f, structuralStress=0.008f },

                new WeaponConfig { id="sledge", displayName="大锤", fireMode=WeaponFireMode.Melee, impactKind=ImpactKind.Blunt,
                    fireRate=0.62f, damageRadius=0.42f, impactEnergy=24000f, range=2.9f, meleeDepth=0.3f, meleeCutLength=0.8f,
                    recoilPitch=4.0f, cameraShake=1.3f, structuralStress=0.12f },

                new WeaponConfig { id="pistol", displayName="手枪", fireMode=WeaponFireMode.Hitscan, impactKind=ImpactKind.Bullet,
                    fireRate=4.2f, magazineSize=12, reloadTime=1.2f, damageRadius=0.10f, impactEnergy=1800f, range=120f,
                    spreadDeg=0.3f, recoilPitch=1.6f, recoilYaw=0.3f, cameraShake=0.45f, structuralStress=0.012f },

                new WeaponConfig { id="rifle", displayName="步枪", fireMode=WeaponFireMode.Hitscan, impactKind=ImpactKind.Bullet,
                    fireRate=10.5f, magazineSize=30, reloadTime=1.9f, automatic=true, damageRadius=0.085f, impactEnergy=2200f, range=180f,
                    spreadDeg=0.55f, recoilPitch=0.7f, cameraShake=0.35f, structuralStress=0.014f },

                new WeaponConfig { id="shotgun", displayName="霰弹枪", fireMode=WeaponFireMode.Hitscan, impactKind=ImpactKind.Pellet,
                    fireRate=1.15f, magazineSize=6, reloadTime=2.1f, damageRadius=0.14f, impactEnergy=5000f, range=45f,
                    spreadDeg=3.6f, pellets=8, recoilPitch=4.8f, recoilYaw=0.8f, cameraShake=1.2f, structuralStress=0.06f },

                new WeaponConfig { id="rocket", displayName="火箭筒", fireMode=WeaponFireMode.Projectile, impactKind=ImpactKind.Blast,
                    fireRate=0.75f, magazineSize=1, reloadTime=2.4f, damageRadius=0.5f, impactEnergy=160000f, range=260f,
                    projectileSpeed=95f, projectileGravity=0f, blastRadius=8f, recoilPitch=6.0f, recoilYaw=1.0f,
                    cameraShake=1.9f, structuralStress=0.45f }
            };
        }

        void Update()
        {
            float dt = Time.deltaTime;

            // 换弹
            if (reloading)
            {
                reloadRemaining -= dt;
                if (reloadRemaining <= 0f) FinishReload();
            }

            // 开火触发（单发/近战：按下一次；自动：按住连发）
            var w = Current;
            if (w != null && !reloading)
            {
                if (_fireQueued)
                {
                    _fireQueued = false;
                    if (!w.automatic || w.fireMode == WeaponFireMode.Melee) _fireHeld = false;
                    TryFire();
                }
                else if (_fireHeld && w.automatic && Time.time >= _nextFireTime)
                {
                    TryFire();
                }
            }

            UpdateWeaponViewModel(dt);
            UpdateCrosshairSpread(dt);
        }

        // ================= 输入接口（MobileInputRouter 调用） =================
        public void OnFirePressed()
        {
            _fireQueued = true;
            _fireHeld = true;
        }

        public void SetFireHeld(bool held)
        {
            if (!held) _fireHeld = false;
            else _fireHeld = true;
        }

        public void SetFirePressed(bool pressed)
        {
            if (pressed) _fireQueued = true;
        }

        public void StartReload()
        {
            var w = Current;
            if (w == null || reloading) return;
            if (w.fireMode == WeaponFireMode.Melee) return;
            if (ammo[currentIndex] >= w.magazineSize) return;

            reloading = true;
            reloadRemaining = w.reloadTime;
            _fireHeld = false;
            PlaySfx(w.reloadClip);
            OnReloadStarted?.Invoke();
        }

        /// <summary>StartReload 的别名（供 FirstPersonController.reloadPressed 使用）</summary>
        public void Reload()
        {
            StartReload();
        }

        void FinishReload()
        {
            var w = Current;
            if (w != null) ammo[currentIndex] = w.magazineSize;
            reloading = false;
            OnAmmoChanged?.Invoke(currentIndex, CurrentAmmo);
        }

        public void SetWeapon(int index)
        {
            if (weapons.Count == 0) return;
            index = Mathf.Clamp(index, 0, weapons.Count - 1);
            currentIndex = index;
            reloading = false;

            // 切换第一人称模型
            for (int i = 0; i < weapons.Count; i++)
            {
                if (weapons[i].viewModel != null)
                    weapons[i].viewModel.SetActive(i == index);
            }
            OnWeaponChanged?.Invoke(index);
            OnAmmoChanged?.Invoke(index, CurrentAmmo);
        }

        public void CycleWeapon(int delta)
        {
            if (weapons.Count == 0) return;
            int n = (currentIndex + delta + weapons.Count) % weapons.Count;
            SetWeapon(n);
        }

        // ================= 开火 =================
        void TryFire()
        {
            var w = Current;
            if (w == null) return;
            if (Time.time < _nextFireTime) return;

            if (w.fireMode != WeaponFireMode.Melee)
            {
                if (reloading) return;
                if (ammo[currentIndex] <= 0)
                {
                    PlaySfx(w.emptyClip);
                    StartReload();
                    return;
                }
                ammo[currentIndex]--;
                OnAmmoChanged?.Invoke(currentIndex, CurrentAmmo);
            }

            _nextFireTime = Time.time + 1f / Mathf.Max(0.05f, w.fireRate);

            switch (w.fireMode)
            {
                case WeaponFireMode.Melee: DoMelee(w); break;
                case WeaponFireMode.Hitscan: DoHitscan(w); break;
                case WeaponFireMode.Projectile: DoProjectile(w); break;
            }

            // 后坐力 + 震屏
            if (controller != null)
            {
                controller.AddRecoil(w.recoilPitch, w.recoilYaw, w.cameraShake);
            }
            _kick = new Vector3(0f, 0f, -weaponKickBack * Mathf.Clamp(w.recoilPitch * 0.5f, 0.4f, 3.5f));

            PlaySfx(w.fireClip, w.fireVolume);
            SpawnMuzzleFlash(w);

            if (w.fireMode != WeaponFireMode.Melee && ammo[currentIndex] <= 0)
                StartReload();
        }

        // ---------------- 近战 ----------------
        void DoMelee(WeaponConfig w)
        {
            Vector3 origin = controller.EyePosition;
            Vector3 dir = controller.EyeForward;
            if (Physics.Raycast(origin, dir, out RaycastHit hit, w.range, ~0, QueryTriggerInteraction.Ignore))
            {
                PowderMaterial mat = ResolveMaterial(hit.collider);
                Vector3 n = hit.normal;

                if (w.impactKind == ImpactKind.Blade)
                {
                    // 刀：确定切口方向 —— 刃口垂直于视线，取"屏幕横方向"投影到命中面
                    Vector3 screenRight = Vector3.Cross(Vector3.up, dir).normalized;
                    Vector3 tangent = Vector3.ProjectOnPlane(screenRight, n).normalized;
                    if (tangent.sqrMagnitude < 0.01f)
                        tangent = Vector3.Cross(n, Vector3.up).normalized;

                    float half = w.meleeCutLength * 0.5f;
                    Vector3 from = hit.point - tangent * half;
                    Vector3 to = hit.point + tangent * half;

                    PowderManager.Instance?.SliceCut(from, to, n, mat, w.meleeDepth, w.impactEnergy);
                }
                else
                {
                    // 锤/斧：大范围粉化
                    PowderManager.Instance?.Impact(hit.point, n, mat, w.damageRadius, w.impactEnergy);
                }

                PlaySfx(w.impactClip, 0.8f, hit.point);
                if (controller != null) controller.AddShake(w.cameraShake * 0.6f);
            }
        }

        // ---------------- 枪械 ----------------
        void DoHitscan(WeaponConfig w)
        {
            Vector3 origin = controller.EyePosition;
            Vector3 baseDir = controller.EyeForward;
            int pellets = Mathf.Max(1, w.pellets);

            for (int i = 0; i < pellets; i++)
            {
                Vector3 dir = baseDir;
                if (w.spreadDeg > 0f)
                {
                    dir = RandomCone(baseDir, w.spreadDeg);
                }

                if (Physics.Raycast(origin, dir, out RaycastHit hit, w.range, ~0, QueryTriggerInteraction.Ignore))
                {
                    PowderMaterial mat = ResolveMaterial(hit.collider);
                    float energyPer = w.impactEnergy / pellets;

                    if (PowderManager.Instance != null)
                    {
                        PowderManager.Instance.Impact(hit.point, hit.normal, mat, w.damageRadius, energyPer);
                    }
                }
            }
        }

        // ---------------- 抛射物 ----------------
        void DoProjectile(WeaponConfig w)
        {
            Vector3 origin = muzzlePoint != null ? muzzlePoint.position : controller.EyePosition;
            Vector3 dir = controller.EyeForward;

            GameObject prefab = w.projectilePrefabOverride != null ? w.projectilePrefabOverride : projectilePrefab;
            if (prefab == null)
            {
                // 没配预制体时退化：直接从枪口做一次射线，命中即爆炸
                if (Physics.Raycast(origin, dir, out RaycastHit hit, w.range, ~0, QueryTriggerInteraction.Ignore))
                {
                    PowderManager.Instance?.Blast(hit.point, w.blastRadius, w.impactEnergy);
                }
                return;
            }

            GameObject go = Instantiate(prefab, origin, Quaternion.LookRotation(dir));
            var proj = go.GetComponent<PowderProjectile>();
            if (proj == null) proj = go.AddComponent<PowderProjectile>();
            proj.Launch(dir * w.projectileSpeed, w.projectileGravity, w.blastRadius, w.impactEnergy, gameObject);
        }

        static Vector3 RandomCone(Vector3 dir, float spreadDeg)
        {
            float angle = Mathf.Tan(spreadDeg * Mathf.Deg2Rad);
            Vector3 right = Vector3.Cross(dir, Vector3.up).normalized;
            if (right.sqrMagnitude < 0.001f) right = Vector3.right;
            Vector3 up = Vector3.Cross(right, dir).normalized;
            Vector2 rnd = UnityEngine.Random.insideUnitCircle * angle;
            return (dir + right * rnd.x + up * rnd.y).normalized;
        }

        static PowderMaterial ResolveMaterial(Collider col)
        {
            if (col == null) return PowderMaterial.Concrete;
            var tag = col.GetComponentInParent<PowderSurfaceTag>();
            if (tag != null) return tag.material;
            if (col.name.Contains("Glass")) return PowderMaterial.Glass;
            if (col.name.Contains("Steel")) return PowderMaterial.Steel;
            if (col.name.Contains("Tile")) return PowderMaterial.Tile;
            if (col.name.Contains("Wood")) return PowderMaterial.Wood;
            return PowderMaterial.Concrete;
        }

        void SpawnMuzzleFlash(WeaponConfig w)
        {
            if (muzzleFlashPrefab == null || muzzlePoint == null) return;
            var fx = Instantiate(muzzleFlashPrefab, muzzlePoint.position, muzzlePoint.rotation, muzzlePoint);
            Destroy(fx, 0.12f);
        }

        void PlaySfx(AudioClip clip, float volume = 0.8f, Vector3? at = null)
        {
            if (clip == null) return;
            if (audioSource != null) audioSource.PlayOneShot(clip, volume);
            else if (at.HasValue) AudioSource.PlayClipAtPoint(clip, at.Value, volume);
        }

        // ================= 第一人称模型手感 =================
        void UpdateWeaponViewModel(float dt)
        {
            if (weaponRoot == null) return;
            _kick = Vector3.Lerp(_kick, Vector3.zero, 1f - Mathf.Exp(-weaponKickReturn * dt));

            float speed = controller != null ? controller.MoveSpeed2D : 0f;
            _swayTime += dt * (3.5f + speed * 0.9f);
            float swayX = Mathf.Sin(_swayTime) * weaponSwayAmount * Mathf.Clamp01(speed / 4f);
            float swayY = Mathf.Cos(_swayTime * 2f) * weaponSwayAmount * 0.6f * Mathf.Clamp01(speed / 4f);

            weaponRoot.localPosition = _baseWeaponPos + _kick + new Vector3(swayX, swayY, 0f);
            weaponRoot.localRotation = Quaternion.Euler(-_kick.z * 120f, swayX * 40f, swayX * 25f);
        }

        // 准星扩散（HUD 读取）
        public float crosshairSpread = 1f;
        void UpdateCrosshairSpread(float dt)
        {
            var w = Current;
            float target = 1f;
            if (w != null) target = 1f + w.spreadDeg * 0.5f + (w.fireMode == WeaponFireMode.Melee ? 0.4f : 0f);
            if (Time.time - _nextFireTime > 0f && (Time.time - _nextFireTime) < 0.12f) target += (w != null ? w.recoilPitch : 0f) * 0.6f;
            crosshairSpread = Mathf.Lerp(crosshairSpread, target, 1f - Mathf.Exp(-12f * dt));
        }
    }
}
