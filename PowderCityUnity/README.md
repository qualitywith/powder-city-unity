# 粉碎都市 · Powder City（Unity 2022 LTS / Unity 6 · URP · Android Vulkan）

3D 第一人称建筑粉碎沙盒，面向 Android 手机，导出 APK。
开放城市、高层建筑、6 种武器（刀 / 大锤 / 手枪 / 步枪 / 霰弹枪 / 火箭筒）、
**局部粉末化 → 承重失效 → 逐层坍塌 → 粉末堆** 的完整破坏链路。

> 不是 HTML，不是体素。建筑是**高模网格 + 预切割不规则碎块 + 局部隐藏替换 + 刚体飞溅 + GPU 粒子 + 贴花**。

---

## 1. 工程目录结构

```
PowderCityUnity/
├─ Packages/manifest.json          URP 14.0.11 + InputSystem + AndroidJNI
├─ ProjectSettings/                （Unity 打开工程时自动生成，见 §5 需要改的项）
├─ Assets/
│  ├─ Scripts/
│  │  ├─ Bootstrap/                ★ 零资产自动生成（打开空场景按 Play 即可玩）
│  │  │  ├─ AutoBootstrap.cs       生成城市/玩家/粒子/贴花/光照/后处理
│  │  │  ├─ ProceduralTextures.cs  程序化 PBR 贴图 / 噪声 / 贴花遮罩 / 粒子图
│  │  │  ├─ ProceduralMaterials.cs 运行时建材质（URP 或 Built-in 自动识别）
│  │  │  └─ ProceduralMeshes.cs    MeshBuilder + 不规则碎块网格（非方块）
│  │  ├─ Data/
│  │  │  └─ PowderTypes.cs             材质剖面、武器配置、枚举
│  │  ├─ Player/
│  │  │  ├─ FirstPersonController.cs   移动/跳跃/镜头晃动/后坐力/触屏输入字段
│  │  │  └─ MobileInputRouter.cs       虚拟摇杆（左下）+ 滑动视角 + 右下按钮组
│  │  ├─ Weapons/
│  │  │  ├─ WeaponSystem.cs            6 种武器、换弹、后坐力、命中反馈、音效接口
│  │  │  └─ PowderProjectile.cs        火箭弹（SphereCast 防穿墙 + 爆炸）
│  │  ├─ Destruction/
│  │  │  ├─ PowderManager.cs           破坏总入口（限流队列 + 贴花/粒子/音效调度）
│  │  │  ├─ BuildingDestruction.cs     ★预切割管理、局部隐藏替换、承重失效、连锁坍塌
│  │  │  ├─ PowderParticleSystem.cs    GPU 粒子池（粉尘/碎粒/地面粉尘/火花）
│  │  │  ├─ DecalPowder.cs             URP Decal 池（刀口/弹孔/爆炸粉斑/地面粉尘）
│  │  │  ├─ PowderDeformation.cs       可选：顶点塌陷（默认不启用，移动端用贴花更省）
│  │  │  └─ PowderSurfaceTag.cs        表面材质标签
│  │  ├─ Performance/
│  │  │  └─ MobilePerformanceManager.cs LOD/遮挡/粒子池/刚体池/帧率/画质档位
│  │  └─ UI/
│  │     └─ PowderHUD.cs               准星、武器弹药、粉尘遮罩
│  ├─ Shaders/
│  │  ├─ PowderDissolve.shader         ★建筑外壳：命中点粉末化溶解（PBR + 边缘颗粒）
│  │  ├─ PowderChunk.shader            预切割碎块：边缘粉末感（PBR）
│  │  ├─ PowderDecal.shader            URP Decal：噪声边缘的粉末切口贴花
│  │  └─ PowderParticle.shader         粒子：软粒子 + 云絮边缘 + 受主光
│  ├─ Prefabs/                         （按 Docs/PrefabSetup.md 搭建，见 §3）
│  ├─ Materials/                       （按 Docs/Materials.md 创建，见 §4）
│  ├─ Scenes/                          City.unity
│  ├─ Settings/                        URP 管线资产 + Renderer 资产
│  └─ Models/                          （你导入的高模建筑 / 碎块）
└─ Docs/
   ├─ PrefabSetup.md                   Prefab 搭建步骤（可破坏楼、玩家、粒子预制体）
   ├─ Materials.md                     材质 / 贴花 / 粒子 / URP 后处理配置
   └─ AndroidBuild.md                  Android APK 打包步骤（Vulkan、IL2CPP、ARM64）
```

## 2. 六件核心脚本的职责

| 脚本 | 职责 |
|---|---|
| **AutoBootstrap** | 空场景按 Play 自动生成整座城市。生成 6 栋 × 8~12 层楼（每层带窗洞高模墙 + 玻璃 + 空调外机 + 雨水管 + 屋顶女儿墙/水箱/钢筋）、每层 9 块不规则预切割碎块、玩家/武器/粒子/贴花/光照/后处理、程序化贴图与音效。**不需要任何编辑器资产** |
| **FirstPersonController** | CharacterController 移动、跳跃、行走 HeadBob、落地压腿、后坐力回弹、镜头震动；`moveInput / lookDelta / fireHeld / jumpPressed` 字段由 MobileInputRouter 注入；PC 上自动回退键盘鼠标（WASD + 按住右键转视角） |
| **MobileInputRouter** | 左下虚拟摇杆（任意手指、常驻 + 推满自动冲刺）、右侧滑动转视角、右下按钮（开火/换弹/跳跃/冲刺/切武器）；OnGUI 绘制，无 UGUI 依赖 |
| **WeaponSystem** | 6 种武器（刀 / 大锤 / 手枪 / 步枪 / 霰弹枪 / 火箭筒）。刀走 `PowderManager.SliceCut`，大锤走 `Impact`，枪械逐发 Raycast，火箭筒生成 `PowderProjectile`；换弹计时、后坐力（抬枪 + 震屏 + 模型后坐弹簧）、枪口火光、音效、准星扩散 |
| **BuildingDestruction** | 楼层/碎块/承重节点初始化（可自动生成）；`ApplyLocalFracture` / `ApplySlice` / `ApplyBlast` 三个入口；外壳 `MaterialPropertyBlock` 驱动 PowderDissolve；**BFS 连通性检测**找悬空楼层；逐帧释放碎块（刚体飞溅）；整栋崩塌后生成粉末堆 |
| **PowderParticleSystem** | 4 类粒子池（体积粉尘 / 细颗粒 / 地面粉尘 / 火花），池上限可配，满池复用最旧，移动端每帧限流 `burstsPerFrame`；提供 `worldDustDensity` 给 HUD 做粉尘遮罩 |
| **DecalPowder** | 透明 Quad 贴片对象池（最多 48 张，沿命中面法线偏移 1.2cm，防 Z-fighting）。刀口=细长条、弹孔=小圆点、爆炸=大粉斑、地面=粉末堆贴花；材质用 `PowderCity/DecalPowder`（噪声边缘），寿命末段 `_DecalAlpha` 淡出；不占 Decal RT，移动端最省 |
| **MobilePerformanceManager** | 3 档画质（低/中/高，按内存与核数自动检测）、帧率上限 30/45/60、连续掉帧自动降档、**同屏刚体上限**（超出把最旧碎块转成粉末）、粒子池上限、阴影距离 / LOD 偏置 / 相机远裁、URP 阴影距离同步 |

## 3. 破坏链路一览

```
刀划墙
  WeaponSystem.DoMelee(Blade)
   └─ 找命中点、法线 → 算切线（屏幕横向投影到墙面）→ from/to 两点
      └─ PowderManager.SliceCut(from, to, normal, material, depth, energy)
           ├─ BuildingDestruction.ApplySlice()
           │    ├─ 沿线段每 0.12m 采样 → 释放附近"小碎块"（刚体飞溅）
           │    ├─ 外壳 MaterialPropertyBlock 设 _DissolvePoint/_DissolveRadius/_DissolveAmount
           │    │    → PowderDissolve 在命中点周围溶解出颗粒边缘的细槽
           │    └─ DamageNodes() 累积结构伤害
           ├─ DecalPowder.SpawnSlice()  → 细长粉末切口贴花
           └─ PowderParticleSystem.SpawnSliceDust() → 一条粉尘线

火箭筒轰楼
  WeaponSystem.DoProjectile → PowderProjectile 飞行 → SphereCast 命中
   └─ PowderManager.Blast(at, radius, energy)
        ├─ 每栋 BuildingDestruction.ApplyBlast()
        │    ├─ 中心区碎块 → 直接粉末化（隐藏，省刚体）
        │    ├─ 外围碎块 → ReleaseChunk()（Rigidbody + 冲量 + 扭矩）
        │    ├─ 外壳大范围 Dissolve
        │    ├─ DamageNodes() 大伤害
        │    └─ collapseStress 累加 → CheckSupport()
        ├─ Decal 爆炸粉斑 + 地面粉尘贴花
        └─ Particle 粉尘柱 + 40 颗碎粒 + 地面粉尘

整栋逐层塌
  CheckSupport()（每 0.35s）
   ├─ 从 floor0 未坏节点 BFS 沿 links 扩散 → reached[]
   ├─ 未 reached 的节点所在楼层 → TriggerFloorCollapse()
   │    ├─ 外壳 MeshRenderer / Collider 关闭
   │    ├─ 该层碎块入 _pendingRelease 队列（每帧最多 collapseReleasePerTick 个）
   │    └─ 释放时：SetActive + Rigidbody + 冲量 → 物理下落
   ├─ collapseStress ≥ 0.85 → 自上而下逐层塌（保留 1 层）
   └─ 碎块静止 → MobilePerformanceManager 回收 → CollapseChunkToPowder → 粉尘 + 消失
```

## 4. 手机优化要点

- 目标帧率 30/45/60，按档位自动切换；连续 90 帧低于目标 72% 自动降档
- 同屏刚体硬上限（低 12 / 中 24 / 高 40），超出时最旧的碎块直接变粉末
- 粒子系统对象池 + 池上限 + 每帧发射预算（低 3 / 中 6 / 高 10）
- 贴花池 48 张循环覆盖，不销毁不 GC
- 碎块不启用 Rigidbody 插值，CollisionDetection 用 Discrete
- 建筑外壳用 URP Lit 或自定义 DissolveLit（单 Pass，forward+）
- LOD Group 要求：LOD0 精细（<30m）、LOD1 简化（<80m）、LOD2 粗模（>80m）
- 遮挡剔除：把建筑标记 Static → Window → Rendering → Occlusion Culling → Bake
- 阴影：级联 1~2 级、阴影距离 25~65m、关闭实时反射探针（低档）

## 5. Unity 打开后要改的 ProjectSettings

| 项 | 值 |
|---|---|
| Player → Other Settings → Graphics APIs | 去掉 OpenGL ES，保留 **Vulkan**（Android 11+）；备选 OpenGL ES 3.x 仅当目标设备不支持 Vulkan |
| Player → Other Settings → Scripting Backend | **IL2CPP**，Target Architectures 只勾 **ARM64** |
| Player → Other Settings → Managed Stripping Level | Medium（保持包体小） |
| Player → Other Settings → Color Space | **Linear** |
| Player → Android → Minimum API Level | Android 8.0 (API 26) 以上 |
| Player → Android → Target API Level | Android 13/14 (Automatic) |
| Graphics → URP Asset | 见 `Docs/Materials.md` 的管线配置表 |
| Quality | 删除 Low/Medium/High 里多余的，只留 1 个档位由 MobilePerformanceManager 动态调 |

## 6. 我在当前设备上能做到 / 做不到

这台设备是 Android aarch64（proot Linux），**没有 Unity 编辑器**，所以：

- ✅ 已交付：完整 C# 脚本（8 个，约 2000 行）、4 个 URP Shader、manifest、3 份搭建/打包文档
- ❌ 无法做到：Unity 编译、场景/Prefab 资产、APK 构建、真机截图
- 需要你在 PC 上：Unity 打开工程 → 按 `Docs/` 三份文档创建资产 → File → Build Settings → Build APK

**建议先看**：`Docs/OneClickBootstrap.md`（空场景按 Play 即可）→ `Docs/AndroidBuild.md`（打包）→ `Docs/PrefabSetup.md`（想用自己建模/碎块时的精修流程）→ `Docs/Materials.md`（材质/粒子/URP 参数）。

**快速开始**：Unity 打开工程 → 新建空场景保存为 `Assets/Scenes/City.unity` → 按 Play。
