# 零资产启动（One-Click Auto Build）

这一版不需要你在编辑器里摆任何东西 —— **打开 Unity → 按 Play 就自动生成整座城市**。

---

## 30 秒上手

1. Unity 2022.3 LTS / Unity 6 打开 `PowderCityUnity` 工程
2. 新建一个空场景（File → New Scene → Basic），保存到 `Assets/Scenes/City.unity`，**什么都不用放**
3. 点 **Play**

> 会自动创建 `AutoBootstrapRuntime` → `AutoBootstrap`，随后在本帧生成：
> 程序化贴图 / 材质、地面、6 栋可破坏高楼（每栋 8~12 层）、玩家 + 相机 + 武器、粒子系统、贴花系统、破坏管理器、性能管理器、光照、后处理（URP）。
>
> 你也可以在场景里手动新建一个空物体，挂 `AutoBootstrap` 组件，然后修改 Inspector 上的：
> `Tower Count`、`Floors Per Tower`、`Floor Height`、`Tower Width/Depth`、`City Radius`、`Seed`。

## 编辑器里需要的两件事（一次性）

| 事项 | 怎么做 | 不做会怎样 |
|---|---|---|
| URP 管线资产（可选但推荐） | Assets → Create → Rendering → URP Asset (with Universal Renderer)，Project Settings → Graphics → Scriptable Render Pipeline Settings 指定它 | 不做：自动回退到内置管线（Built-in），画面没有 URP 后处理，但游戏仍能跑 |
| Opaque Texture（软粒子需要） | 选中 URP Asset → General → Opaque Texture ✓ | 不做：粒子的软边衰减会失效（看起来是硬边，不影响功能） |

> 注意：本工程所有 Shader 都是 hand-written，**没有** .mat / .prefab / .umap 二进制资产 ——
> 一切由 `AutoBootstrap.cs` 在运行时用 C# 创建。所以空场景按 Play 就能玩。

---

## 自动生成的内容（代码位置）

| 内容 | 代码 | 说明 |
|---|---|---|
| 贴图 | `Bootstrap/ProceduralTextures.cs` | 混凝土/瓷砖/玻璃/钢筋 Albedo+Normal、噪声、粒子云团、刀口/粉斑遮罩（256~512） |
| 材质 | `Bootstrap/ProceduralMaterials.cs` | 自动识别 URP 或 Built-in；用 `PowderCity/DissolveLit`、`ChunkLit`、`DecalPowder`、`PowderParticle`，找不到就用 URP/Lit 兜底 |
| 网格 | `Bootstrap/ProceduralMeshes.cs` | `MeshBuilder`（Box/Wall/Cylinder 任意拼）、`ProceduralChunkMesh`（噪声扰动的二十面体**不规则碎块**，非方块） |
| 城市 | `Bootstrap/AutoBootstrap.cs` | 6 栋楼：每层墙体带窗洞 + 玻璃网 + 空调外机 + 雨水管 + 屋顶女儿墙/水箱/钢筋；每层 9 块不规则预切割碎块；每栋挂 `BuildingDestruction` |
| 玩家 | `AutoBootstrap.BuildPlayer()` | CharacterController + Camera + WeaponRoot + Muzzle + WeaponSystem（6 种默认武器）+ MobileInputRouter + PowderHUD |
| 粒子 | `AutoBootstrap.Build*Prefab()` | 4 个 ParticleSystem 预制体（Puff / Grit / GroundDust / Spark），全部程序化参数 |
| 音效 | `AutoBootstrap.BuildTone/BuildNoise` | 程序化合成（音高/金属泛音/低通噪声），无需音频素材 |
| 光照/后处理 | `AutoBootstrap.BuildEnvironment()` | 方向光、三色环境光、指数雾、URP Volume（Bloom / ACES Tonemapping / ColorAdjustments / Vignette / MotionBlur） |

## 怎么改参数

**在 `AutoBootstrap` 的 Inspector 上改（不改代码）**：
- `towerCount`（楼数，默认 6）
- `floorsPerTower`（层数，默认 8）
- `floorHeight`（层高，默认 3.2m）
- `towerWidth` / `towerDepth`（默认 13m）
- `cityRadius`（楼群分布半径，默认 46m）
- `seed`（换种子 → 不同城市布局）
- `buildPostProcessing`（是否创建后处理 Volume）
- `spawnDistantSkyline`（远景剪影）

**改武器数值**：`AutoBootstrap.cs` 里 `BuildPlayer()` 调用了 `ws.BuildDefaultWeapons()`，
参数在 `WeaponSystem.BuildDefaultWeapons()` 里，改那里的数字即可。

**改特效 / 碎片密度**：
- 粒子池上限：`MobilePerformanceManager.ApplyParticleBudget()`
- 同屏刚体：`MobilePerformanceManager.maxActiveRigidbodies`
- 塌落速度：`BuildingDestruction.collapseReleasePerTick`

## 性能建议（手机）

- 首帧会生成 6 栋 × 8 层 ×（墙+玻璃+细节网格）≈ 150+ Mesh，再加 ~430 个 Chunk 网格。
  手机上首帧会卡 0.3~0.8 秒，建议在 `AutoBootstrap.Start()` 前加一个 Loading 画面（或者先显示一张黑屏）。
- 觉得卡就把 `towerCount` 降到 4、`floorsPerTower` 降到 6。
- `MobilePerformanceManager` 会自动按内存/核数选档并在掉帧时降档。

## 手工场景（可选，如果你想要精修）

之前 `Docs/PrefabSetup.md` 的流程仍然有效 —— 如果你想用自己 Blender 做的高模楼 + Cell Fracture 碎块：
- 把 `Shell` 挂 `BuildingDestruction`，碎块命名 `Chunk_*`
- 场景里放 `PowderManager` / `PowderParticleSystem` / `DecalPowder` / `MobilePerformanceManager`
- **有 `PowderManager` 时 `AutoBootstrapRuntime` 不会自动介入**，不会重复生成
