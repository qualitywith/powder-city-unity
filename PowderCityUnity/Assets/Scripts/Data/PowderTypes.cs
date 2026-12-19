// PowderCity · Unity URP 移动端粉碎沙盒
// 公共数据类型：材质剖面、武器配置、打击类型
using System;
using UnityEngine;

namespace PowderCity
{
    /// <summary>建筑/地面材质类型（决定粉碎表现与粉尘颜色）</summary>
    public enum PowderMaterial
    {
        Concrete = 0,
        Glass = 1,
        Steel = 2,
        Tile = 3,
        Powder = 4,
        Wood = 5
    }

    /// <summary>武器的攻击方式</summary>
    public enum WeaponFireMode
    {
        Melee = 0,       // 战术刀 / 大锤（沿刀口切割）
        Hitscan = 1,     // 手枪 / 步枪 / 霰弹枪（逐发射线）
        Projectile = 2   // 火箭筒 / 榴弹（飞行体 + 爆炸）
    }

    /// <summary>一次打击的性质</summary>
    public enum ImpactKind
    {
        Blade = 0,   // 刀：细切口
        Blunt = 1,   // 锤/斧：大坑
        Bullet = 2,  // 单发子弹
        Pellet = 3,  // 霰弹单颗弹丸
        Blast = 4,   // 爆炸
        Plasma = 5
    }

    /// <summary>材质粉碎剖面</summary>
    [Serializable]
    public class PowderMaterialProfile
    {
        public PowderMaterial material = PowderMaterial.Concrete;

        [Tooltip("基础粉化半径(米)")]
        public float pulverizeRadius = 0.18f;

        [Tooltip("打破该材质所需的最小能量(焦耳)")]
        public float breakEnergy = 60f;

        [Tooltip("碎成粉末的比例 0-1（其余是颗粒）")]
        [Range(0f, 1f)]
        public float powderFraction = 0.72f;

        [Tooltip("粉尘颜色")]
        public Color powderColor = new Color(0.72f, 0.70f, 0.66f, 1f);

        [Tooltip("粉末堆密度倍率")]
        public float pileDensity = 1f;

        [Tooltip("碎块密度 kg/m^3")]
        public float chunkDensity = 2300f;
    }

    /// <summary>武器配置（Inspector 里直接填）</summary>
    [Serializable]
    public class WeaponConfig
    {
        public string id = "pistol";
        public string displayName = "手枪";
        public WeaponFireMode fireMode = WeaponFireMode.Hitscan;
        public ImpactKind impactKind = ImpactKind.Bullet;

        [Header("视图")]
        public GameObject viewModel;          // 第一人称武器模型（可选）

        [Header("破坏参数")]
        [Tooltip("命中粉化半径(米)")]
        public float damageRadius = 0.10f;

        [Tooltip("冲击能量(焦耳)")]
        public float impactEnergy = 1600f;

        [Tooltip("射线射程(米)")]
        public float range = 120f;

        [Tooltip("刀：切口可切深度(米)")]
        public float meleeDepth = 0.05f;

        [Tooltip("刀：切口长度(米)")]
        public float meleeCutLength = 0.45f;

        [Header("射击")]
        public float fireRate = 4f;
        public int magazineSize = 12;
        public bool automatic = false;
        public float reloadTime = 1.2f;

        [Tooltip("散布半角(度)")]
        public float spreadDeg = 0.3f;

        [Tooltip("一次发射的弹丸数")]
        public int pellets = 1;

        [Header("后坐力 / 反馈")]
        public float recoilPitch = 1.6f;
        public float recoilYaw = 0.35f;
        public float recoilRecover = 0.65f;
        public float cameraShake = 0.45f;
        public float structuralStress = 0.012f;

        [Header("抛射物（仅 Projectile 模式）")]
        public float projectileSpeed = 90f;
        public float projectileGravity = 0f;
        public float blastRadius = 7f;

        [Header("抛射物预制体（留空用 WeaponSystem 上的默认）")]
        public GameObject projectilePrefabOverride;

        [Header("音效")]
        public AudioClip fireClip;
        public AudioClip reloadClip;
        public AudioClip emptyClip;
        public AudioClip impactClip;
        [Range(0f, 1f)] public float fireVolume = 0.8f;
    }
}
