# Prefab 搭建步骤

按顺序做 5 个 Prefab + 1 个场景，约 1.5~2 小时（不含建模）。

---

## 0. 先创建 URP 管线资产

1. `Assets/Settings/` 右键 → Create → Rendering → **URP Asset (with Universal Renderer)**
   - 命名 `URP_PowderCity`
   - 同时会生成 `URP_PowderCity_Renderer`
2. 选中 `URP_PowderCity` 检查：
   - **Rendering → Renderer** = `URP_PowderCity_Renderer`
   - **Quality → HDR** ✓
   - **Quality → MSAA** = Disabled（用 FXAA/Off，省性能）
   - **Quality → Render Scale** = 1.0
   - **Shadows → Main Light** = Per Pixel；Cascade Count = 2；Max Distance = 45
   - **Shadows → Additional Lights** = Per Pixel（2~4 个光）
3. `URP_PowderCity_Renderer` **不需要加 Decal Renderer Feature** —— 本工程的粉末贴花是
   `DecalPowder.cs` 在命中点贴的透明 Quad（材质 `PowderCity/DecalPowder`），不占 Decal RT，移动端最省。
   只需确认 URP Asset → **General → Opaque Texture = ✓**（软粒子要用深度）。
4. Project Settings → Graphics → Scriptable Render Pipeline Settings = `URP_PowderCity`
5. Project Settings → Quality → 删掉多余档位，只留一个 → 它的 Render Pipeline Asset = `URP_PowderCity`

---

## 1. Prefab：`PF_TowerA`（可破坏高楼，最重要）

### 1.1 建模（Blender / Maya / 任意工具，或用 Unity ProBuilder）

目标：一栋 **12m × 12m × 30m** 左右的楼，**不许用方块堆**，要有细节：

- 外墙：**高模**网格，带瓷砖缝、混凝土纹理（贴图 + 法线贴图）
- 窗框：独立的细条网格（铝合金色），玻璃单独一张薄片（>1cm 厚）
- 阳台 / 栏杆 / 雨水管 / 空调外机（每个 0.5m 左右的盒子模型，带百叶窗细节）
- 楼板：每层一道，厚 0.25m
- 屋顶：女儿墙 + 水箱 + 天线
- 底部：门厅、卷帘门

导入设置：
- `Scale Factor` 0.01~1、`Generate Colliders` 关闭（我们手动加）
- **Source / Normals** = Import、**Tangents** = Calculate Mikktspace
- LOD：做 3 级 LOD（LOD0 精细、LOD1 减半面、LOD2 最简单的盒状剪影）→ 用 Unity 的 LOD Group 或手动配置
- 这是**非静态**物体（要参与破坏）

### 1.2 切分成"外壳 + 预切割碎块"

这一步是**关键**：建筑不是方块碎裂，而是**不规则碎块**。

**做法 A（推荐）：Blender 的 Cell Fracture 插件**
1. 选中整栋楼 → 网格 → 编辑模式 → 全选
2. 菜单：Mesh → Add-on → 启用 **Cell Fracture**（Blender 3.6+ 内置）
3. Object → Cell Fracture
   - 源对象选楼
   - Pattern：**Voronoi**（Gem/Glass 是规则块，选 Voronoi/Hybrid 更像混凝土破裂）
   - Source Points = **128~256**
   - Noise 0.35（让碎块边界不规则）
   - **Use Clamp To Bounds** ✓
4. 完成后你会得到 128~256 个不规则碎块。
   - 每个碎块**保留 UV**（材质不丢）
   - 碎块命名严格为：`Chunk_0`、`Chunk_1`、`Chunk_2`……（C# 的自动识别按 `Chunk` 前缀）
   - 碎块必须有 `MeshRenderer`；可选加 `MeshCollider`（会由脚本在释放时启用）
5. 额外的"外壳"：把**原始整栋楼**的网格复制一份，命名 `Shell`。它会作为"完整外壳"显示，
   受击时靠 `PowderDissolve` 材质在命中点溶解出缺口。

**做法 B：用 ProBuilder 的 Subdivide + Detach**
逐个面片拆开，效果差一些，但快速原型够用。

**做法 C：预制几个"碎块库" + 运行时程序化生成**
先手做 20 个不规则碎块，然后 `BuildingDestruction.Initialize()` 里用它们随机铺满楼的体积
（这个需要改代码；如果选 A 就不需要）。

### 1.3 组装 Prefab

1. 新建空物体 `PF_TowerA`，Add Component：`BuildingDestruction`
2. 把**外壳**（整栋楼模型）拖成子物体，命名 `Shell`；给它挂 MeshRenderer（材质用 `M_Shell_Dissolve`，见 Materials.md）
   - 给 `Shell` 加一个 `MeshCollider`（Convex 关闭）→ 让攻击射线能命中
   - **确认 Collider 的 layer 不是 Ignore Raycast**
3. 给 `Shell` 挂 `PowderSurfaceTag`，material = Concrete
4. 把所有 `Chunk_*` 拖成子物体（或放在 `Chunks` 空物体下），**初始状态**：
   - `MeshRenderer` 关闭（勾选掉）
   - 不挂 Rigidbody（脚本释放时自动加）
   - 可加 `MeshCollider` 但先禁用
5. 把 9~12 个碎块与 4 个"大楼板"命名为 `Chunk_*`，其余（小碎块）可以单独存在一个子物体里
6. 在 `BuildingDestruction` 组件上填：
   - `Default Material` = Concrete
   - `Floor Height` = 3.2
   - `Collapse Stress Threshold` = 0.85
   - `Collapse Release Per Tick` = 6
   - `Powder Pile Prefab` = `PF_PowderPile`（第 3 步做）
   - `Use Powder Dissolve` ✓
   - `Floors` / `Chunks` / `Nodes` **留空** → 脚本会自动构建（按子物体位置和 `Chunk` 前缀识别）
7. **可选**：想手动控制楼层的话，在 `Floors` 里按楼层加项，`shellRoot` 指向该层的外壳子物体。
   （更推荐自动：脚本按高度切分）

### 1.4 关键参数

| 项 | 建议值 | 作用 |
|---|---|---|
| Floor Height | 3.2 | 每层楼高度（cm→米） |
| Collapse Stress Threshold | 0.85 | 累计应力到这值就整栋塌 |
| Collapse Release Per Tick | 6 | 每帧释放 6 块 → 逐层崩塌的观感 |
| Floor Collapse Integrity | 0.18 | 单层完整度低于此 → 塌 |
| Use Powder Dissolve | ✓ | 外壳溶解出粉末坑 |

### 1.5 复制出 `PF_TowerB`、`PF_TowerC`

外观不同（不同高度/材质/颜色），结构完全一样，都挂 `BuildingDestruction` + `PowderSurfaceTag`。

---

## 2. Prefab：`PF_Player`

1. 新建空物体 `PF_Player`，位置 (0, 0.1, -20)
2. Add Component → **CharacterController**
   - Height = 1.8、Radius = 0.35、Center = (0, 0.9, 0)
   - Step Offset = 0.35、Slope Limit = 45
3. Add Component → **FirstPersonController**
   - `Head` = 子物体 `Head`
   - `Walk Speed` = 4.6、`Sprint Speed` = 7.2
   - `Jump Height` = 1.25、`Gravity` = -22
   - `Head Height` = 1.68
   - `Bob Amplitude` = 0.035、`Bob Frequency` = 9.5
   - `Mobile Look Sensitivity` = 0.16
4. 建子物体 `Head`（Transform 为空，本地位置 (0, 1.68, 0)）
   - 在其上挂 **Camera**（MainCamera Tag）
   - Camera 的 FOV = 75、Near = 0.05、Far = 220、Clipping = 正常
   - Add Component → **Universal Additional Camera Data**（URP 自动）
   - 勾 `Render Post Processing` ✓、`Post Processing` 后处理（见 Materials.md）
5. `Head` 下建子物体 `WeaponRoot`（本地 (0.28, -0.22, 0.42)）
   - 放第一人称武器模型（可选：用简单胶囊+枪管示意）
   - 子物体 `MuzzlePoint`（本地 (0, 0.02, 0.45)）
6. 在 `PF_Player` 上 Add Component → **WeaponSystem**
   - `Controller` = 自己
   - `Weapon Root` = `WeaponRoot`
   - `Muzzle Point` = `MuzzlePoint`
   - `Audio Source` = 自己加一个 AudioSource
   - `Projectile Prefab` = `PF_Rocket`（第 4 步）
   - `Muzzle Flash Prefab` = `PF_MuzzleFlash`
   - `Weapons` — **留空**，脚本 `Start()` 里会调用 `BuildDefaultWeapons()` 填 6 种默认武器；
     想自定义就在这里手动加 6 项（参数见 `WeaponSystem.BuildDefaultWeapons()`）
7. Add Component → **MobileInputRouter**
   - `Controller` = FirstPersonController
   - `Weapon System` = WeaponSystem
   - `Editor Simulate Touch` ✓（编辑器里用鼠标模拟触屏；真机自动关）
8. Add Component → **AudioListener**（如果 Camera 上没有）
9. 保存为 `Assets/Prefabs/PF_Player.prefab`

> 第一次运行时如果屏幕上的按钮看不清，把 `MobileInputRouter.uiScale` 调大一点（例如从 1.0 改成 1.15）。

---

## 3. Prefab：`PF_PowderPile`（粉末堆）

1. 新建空物体 `PF_PowderPile`
2. 子物体 `PileMesh`：做一个不规则的圆丘（低模圆 + 噪声网格即可，Nanite 风格不是必须）
   - 材质 `M_PowderPile`：BaseColor 灰白、Roughness ~0.95、带细颗粒法线贴图
   - 挂 MeshRenderer（**不要** MeshCollider，或者只挂 QueryOnly）
3. 子物体 `DustDecal`：可选，用 DecalProjector 或一个透明圆片
4. 保存 `Assets/Prefabs/PF_PowderPile.prefab`

> `BuildingDestruction.SpawnPowderPile()` 会按建筑尺寸自动缩放这个 Prefab 生成。

---

## 4. Prefab：`PF_Rocket`（火箭弹）

1. 新建空物体 `PF_Rocket`
2. 子物体：一个小圆柱 + 尾焰（可省略），加 **PowderProjectile** 组件
   - `Radius` = 0.12、`Life Seconds` = 6
   - `Explode Clip` = 爆炸音效（可选）
3. 不需要 Collider（`PowderProjectile` 用 SphereCast 检测，不用物理碰撞）
4. 保存 `Assets/Prefabs/PF_Rocket.prefab`
5. 回到 `PF_Player` 的 `WeaponSystem.Projectile Prefab` 填上它

---

## 5. Prefab：粒子预制体（4 个）

在 `Assets/Prefabs/FX/` 下建：

### 5.1 `PF_Puff`（体积粉尘 — 最重要）

1. 新建空物体 `PF_Puff` → Add Component → **Particle System**
2. 主模块 (Main)：
   - **Duration = 1.0，Looping = ✗**
   - **Start Lifetime = 2.6**
   - **Start Speed = 0.2**（具体值由 `PowderParticleSystem.SpawnPuff` 运行时覆盖）
   - **Start Size = 0.8**（运行时覆盖）
   - **Start Color = White**（运行时覆盖）
   - **Max Particles = 40**
   - **Simulation Space = World**
   - **Play On Awake = ✗**
3. Emission：Rate over Time = 0（用 Burst）；Burst = 1 个 8 颗（0s）
4. Shape：Sphere，Radius 0.3，**Emit from Shell** ✓
5. Velocity over Lifetime：Linear (0, 0.4, 0)；Orbital 0
6. **Size over Lifetime**：曲线 小→大（0.6 → 1.6），让粉尘"炸开时扩散"
7. **Color over Lifetime**：Alpha 曲线 1 → 0（前 20% 保持 1，后 80% 渐隐）
8. **Noise**：Strength 0.3、Frequency 0.4（让云絮飘）
9. Renderer：
   - Render Mode = **Billboard**
   - Material = `M_Particle_Puff`（见 Materials.md，用 `PowderCity/PowderParticle`）
   - **Render Alignment = View**，**Sort Mode = Distance**
   - Max Particle Size = 2
10. 保存 `PF_Puff.prefab`

### 5.2 `PF_Grit`（细碎颗粒）

- Duration 1.0、Looping ✗、Start Lifetime 1.4~2.4、Start Speed 3~8、Start Size 0.02~0.05、Gravity Modifier 0.9
- Shape：Cone（Angle 35°、Radius 0.05）
- Collision：**Enable**，Type = World，Bounce 0.15、Dampen 0.35、Lifetime Loss 0.2
- Renderer：Mesh 或 Billboard；材质 `M_Particle_Grit`
- 颜色：灰白（运行时覆盖）
- 保存 `PF_Grit.prefab`

### 5.3 `PF_GroundDust`（贴地粉尘）

- Duration 1.0、Looping ✗、Start Lifetime 3.5~5.5、Start Speed 0.1~0.4、Start Size 0.6（运行时覆盖）
- Shape：Circle，Radius 0.8，**Rotation X = -90°**（贴地）
- Size over Lifetime：1 → 2.2
- Color over Lifetime：Alpha 0.5 → 0
- Renderer 材质 `M_Particle_Puff`
- 保存 `PF_GroundDust.prefab`

### 5.4 `PF_Spark`（金属火花）

- Duration 0.2、Looping ✗、Start Lifetime 0.15~0.35、Start Speed 4~9、Start Size 0.02
- **Stretched Billboard**、Length Scale 3.5、Velocity Scale 0.4
- Gravity Modifier 0.5
- Color：橙黄
- 保存 `PF_Spark.prefab`

### 5.5 `PF_MuzzleFlash`（枪口火光，可选）

- 极短的粒子（0.06s，1 颗 → 3 颗），橘黄色，无光照，仅当子弹开火时显示
- 保存 `PF_MuzzleFlash.prefab`

---

## 6. 场景：`City.unity`

1. 新建场景，保存为 `Assets/Scenes/City.unity`
2. **必须的 Manager 物体**（一个空物体 `GameSystems` 挂 5 个组件）：
   - `PowderManager`（`Profiles` 可留空，会自动生成默认 6 种材质剖面；`Particles` / `Decals` / `Audio Source` 拖上对应引用）
   - `PowderParticleSystem`（把 4 个粒子 Prefab 填进 `Puff Prefab` / `Grit Prefab` / `Ground Dust Prefab` / `Spark Prefab`）
   - `DecalPowder`（`Blade Decal Mat` = `M_Decal_Blade`、`Bullet Decal Mat` = `M_Decal_Bullet`、`Blast Decal Mat` = `M_Decal_Blast`、`Dust Decal Mat` = `M_Decal_Dust`；`Max Decals` = 48）
   - `MobilePerformanceManager`（`Particle System` 拖上面那个；`Main Camera` 拖主相机）
   - `AudioListener`（或挂在玩家相机）
3. **光照**：
   - Directional Light：Strength 1.6、色温 5600K、角度 (−35°, 30°, 0)、阴影 = Soft、Shadow Strength 0.85、Cascade 2
   - 环境：Window → Rendering → Lighting → Environment
     - Skybox = 默认或 `SkyLight Pro`（新建）
     - Lighting Mode = **Mix**（烘焙静态 + 动态混合）
     - `Bake` 生成光照贴图（见 Materials.md §烘焙）
4. **城市**：
   - 地面：一个大 Plane（200×200），材质 `M_Road`（沥青 PBR）
     - 标 **Static** ✓（参与静态光照烘焙 + 遮挡剔除）
   - 四周放 `PF_TowerA` / `PF_TowerB` / `PF_TowerC` 共 8~12 栋，间距 ≥ 25m
     - **不要**标 Static（它们会塌）
   - 远处背景：放一些不可破坏的低模高楼剪影（可为 Static）
5. 把 `PF_Player` 拖进场景，位置 (0, 0.2, -18)，朝向 (0, 0, 0)
6. 把 `PowderHUD` 挂到 `PF_Player` 或 `GameSystems` 上
   - `Weapons` = 玩家的 WeaponSystem，`Controller` = 玩家的 FirstPersonController
7. **遮挡剔除烘焙**：
   - 选中所有 Static 物体（地面、远景）
   - Window → Rendering → Occlusion Culling → **Bake**（等 10~30 秒）
8. 保存场景 `City.unity`
9. **Build Settings → Scenes In Build** 添加 `City.unity`

---

## 7. 快速验收测试（编辑器 Play 模式）

1. Play → 模拟器里按住鼠标左键 = 开火 / 挥刀
2. **刀**：走到楼前，选 `1`（战术刀），按左键 → 墙面出现一条**细长的粉末化切口** + 粉尘线 + 贴花
3. **大锤**：选 `2`，左键 → 一大片坑 + 大量粉尘
4. **火箭筒**：选 `6`，左键 → 火箭飞出 → 命中点局部炸开（碎块飞溅+粉尘+钢筋外露）
5. 连续用火箭筒轰底层 → 楼体**逐层倾倒** → 底部生成粉末堆
6. 走到远处看远处建筑是否仍渲染（LOD/遮挡正常）

> 如果哪一步报错：看 Console 的红色日志。最常见是 `PowderManager.Instance` 为空（要靠 `GameSystems` 物体）或者 Decal 材质未挂。
