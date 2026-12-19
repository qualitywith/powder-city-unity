# 材质 / 贴花 / 粒子 / URP 后处理配置

所有材质都在 `Assets/Materials/` 下创建。PBR 贴图建议 1024~2048、Normal 用 **MikkTSpace**、
Roughness 打包进 **Metallic/Smoothness (R=AO, G=Metallic, B=?, A=Smoothness)** 或直接用 URP/Lit 的
Metallic Map + Smoothness 通道。

---

## 1. 建筑外壳材质（受击粉末化溶解）

**`M_Shell_Dissolve`** — Shader: `PowderCity/DissolveLit`

| 槽位 | 贴图 / 值 |
|---|---|
| Base Map | `T_Concrete_Albedo`（或瓷砖/玻璃对应贴图） |
| Base Color | 1,1,1,1 |
| Bump Map | `T_Concrete_Normal` |
| Bump Scale | 1.0 |
| Metallic | 0（玻璃选 0.9，其它 0） |
| Smoothness | 0.3（瓷砖 0.6，玻璃 0.95） |
| Occlusion Map | `T_Concrete_AO` |
| **Dissolve Noise** | `T_Noise_Powder`（一张 512×512 灰度噪声，层次感用 Perlin + 细节） |
| Noise Scale | 1.6 |
| Dissolve Point | (0,0,0,0)（**留空，由脚本通过 MaterialPropertyBlock 设置**） |
| Dissolve Radius | 0.5（同理，脚本设置） |
| Dissolve Amount | 0（脚本设置） |
| Edge Color | (0.95,0.93,0.88,1) |
| Edge Width | 0.06 |

**注意**：`Shell` 的 MeshRenderer 上**不要**手填 `_DissolvePoint`，脚本每个命中点都会实时写 MaterialPropertyBlock。

给不同材质做 4 个变体：`M_Shell_Concrete`、`M_Shell_Glass`、`M_Shell_Tile`、`M_Shell_Steel`（同 Shader，换贴图/参数）。

---

## 2. 预切割碎块材质

**`M_Chunk_Concrete`** — Shader: `PowderCity/ChunkLit`

| 槽位 | 值 |
|---|---|
| Base Map | `T_Concrete_Albedo`（**必须保留 UV，否则碎块表面贴图会乱**） |
| Bump Map | `T_Concrete_Normal` |
| Metallic / Smoothness | 0 / 0.3 |
| Powder Noise | `T_Noise_Powder` |
| Powder Edge Color | (0.90,0.88,0.84,1) |
| Powder Edge Width | 0.12 |

碎块用同一套材质，靠网格的 UV 自然区分。

---

## 3. 贴花材质（透明 Quad 贴片，Shader: PowderCity/DecalPowder）

方式：Assets → 右键 → Create → **Material** → Shader 选 `PowderCity/DecalPowder`。
（不用 URP 的 DecalProjector / Decal Renderer Feature：贴花由 `DecalPowder.cs` 生成 Quad 并沿法线偏移 1cm，
  透明混合、噪声边缘、寿命末段 `_DecalAlpha` 淡出。）

| 材质名 | Base Map | Noise Map | Edge Noise Scale | Edge Softness | 用途 |
|---|---|---|---|---|---|
| `M_Decal_Blade` | `T_Decal_Slash`（一条细长白条，中心 1 两侧 0） | `T_Noise_Powder` | 6 | 0.35 | 刀口（细长条，长宽比 1:8） |
| `M_Decal_Bullet` | `T_Decal_Dot`（圆形、边缘粗糙） | `T_Noise_Powder` | 3 | 0.45 | 弹孔 |
| `M_Decal_Blast` | `T_Decal_Splat`（放射状粗糙斑） | `T_Noise_Powder` | 2.5 | 0.55 | 爆炸粉斑 |
| `M_Decal_Dust` | `T_Decal_Splat` | `T_Noise_Powder` | 1.5 | 0.7 | 地面粉末堆 |

- 材质 `Render Queue` 保持在 **Transparent (3000)**；`Cast Shadows = Off`
- 发光 `ZTest` 默认 LEqual 即可，`ZWrite Off` 已写在 Shader 里

贴图制作提示（PS / Substance / GIMP 都行）：
- `T_Decal_Slash`：512×128，画一条中心白色 → 两侧透明的横条，边缘加噪声打碎
- `T_Decal_Dot`：256×256，圆形径向渐变，中心 1 边缘 0
- `T_Decal_Splat`：512×512，中心白 + 向外不规则飞溅，用噪声纹理腐蚀边缘

---

## 4. 粒子材质

**`M_Particle_Puff`** — Shader: `PowderCity/PowderParticle`

| 槽位 | 贴图 |
|---|---|
| Main Tex | `T_Particle_Puff`（256×256，一团柔云，中心不透明度 0.8 边缘 0） |
| Noise Tex | `T_Noise_Powder` |
| Color | (1,1,1,1) |
| Soft Distance | 0.6 |
| Noise Scale | 1.5 |
| Noise Strength | 0.55 |

`M_Particle_Grit`：同一 Shader，Main Tex = `T_Particle_Dot`（小圆点 64×64），Noise Strength = 0.1。

**`T_Particle_Puff` 制作**：用 Fractal Noise + Radial Gradient，再做一次 smoothstep。

**注意**：`PowderParticleSystem` 里按粒子系统 `Main.startColor` 染色，材质 `Color` 保持白色即可。

---

## 5. 粉末堆材质

**`M_PowderPile`** — URP/Lit
- BaseColor (0.78, 0.76, 0.70)
- Metallic 0、Smoothness 0.08
- Normal Map：`T_Noise_Powder` → 用细节法线（或直接给一张细颗粒法线）
- **关掉** Shadow Cast（可选，省一点影）

---

## 6. 路面 / 环境

| 材质 | Shader | 说明 |
|---|---|---|
| `M_Road` | URP/Lit | 沥青：Albedo 深灰 + Normal 粗糙 + Smoothness 0.25 |
| `M_Ground_Tile` | URP/Lit | 人行道瓷砖：Smoothness 0.55 让光反得出来 |
| `M_Glass_Window` | URP/Lit (保持不透明，避免手机半透明排序问题) | 深蓝绿 + Smoothness 0.95 + 高光，或 URP/Lit Transparent（谨慎用） |

---

## 7. URP 后处理配置（Camera → Post Processing Volume）

在场景里加一个 **Global Volume**，Profile 里加这些 Override：

| Override | 参数 |
|---|---|
| **Bloom** | Threshold 1.0、Intensity 0.35、Scatter 0.6、High Quality Filtering ✓ |
| **Tonemapping** | Mode = **ACES** |
| **Color Adjustments** | Post Exposure 0.1、Contrast 8、Saturation 8 |
| **Vignette** | Intensity 0.28、Smoothness 0.4 |
| **Motion Blur** | Intensity 0.35、Quality 60fps?（手机上 Intensity 0.25 已够） |
| **Depth of Field** | Mode = Bokeh；Gaussian Start 25、End 60、Max Radius 1（只在瞄准时开，可用脚本动态设 active） |
| **Film Grain** | Type = Thin1 / Intensity 0.12 |
| **Chromatic Aberration** | 0.05（可选，轻度） |

同时把相机 `MainCamera` 上的 **Universal Additional Camera Data** 勾上：
- Render Post Processing ✓
- Antialiasing = FXAA（或 SMAA，看性能）

## 8. 烘焙光照（手机必须做）

1. 所有不动的物体（地面、远景、路灯）标记 **Static**
2. Window → Rendering → Lighting
   - 右侧 Lighting Settings：Baked Global Illumination ✓
   - Lightmapper = Progressive GPU（如果显卡支持）/ CPU
   - Lightmap Resolution = 20 ~ 40 texel/unit
   - Max Lightmap Size = 1024
3. **Lighting → Generate Lighting**
4. 或在场景的 Directional Light 上：Mode = **Mix**，让静态光影烘焙 + 动态物体实时阴影混合

**可破坏建筑不烘焙**（它们会动、会消失），靠动态光 + 后期。

**Static Batching**：地面/远景标记 Static，Unity 自动合并 → 减少 draw call。

---

## 9. 手机性能预算（对应 MobilePerformanceManager 三档）

| 项 | Low（<4GB / 6 核） | Medium（4~8GB） | High（8GB+） |
|---|---|---|---|
| 目标帧率 | 30 | 60 | 60 |
| 同屏刚体 | 12 | 24 | 40 |
| 粒子池 | 16 / 12 / 8 / 6 | 40 / 30 / 16 / 12 | 64 / 48 / 24 / 18 |
| 每帧粒子爆发 | 3 | 6 | 10 |
| 阴影距离 | 25m | 45m | 65m |
| 相机远裁 | 150m | 200m | 260m |
| 阴影级联 | 1 | 2 | 2 |
| MSAA | 0 | 0~2 | 2 |
| 软粒子 | ✗ | ✓ | ✓ |
| 实时反射探针 | ✗ | ✗ | ✓ |

---

## 10. 常见问题

| 现象 | 原因 / 解决 |
|---|---|
| 刀砍墙面没变化 | `Shell` 上没挂 `PowderDissolve` 材质（Material 还是 URP/Lit），或 MeshRenderer 没有 MaterialPropertyBlock 可用的 Shader |
| 贴花不显示 | Renderer Feature 里没有 Add Decal；或贴花材质不在 URP Decal 兼容（用 `PowderCity/DecalPowder`） |
| 粒子被墙挡住怪怪的 | 相机上的 **Opaque Texture** 要勾上（URP Asset → General → Opaque Texture ✓）才能读深度做软粒子 |
| 碎块穿地面 | 给地面挂 MeshCollider（Static）；碎片 Rigidbody 用 Discrete + 场景静态碰撞体必须存在 |
| 碎块不消失 | 检查 `MobilePerformanceManager` 是否存在、`Max Active Rigidbodies` 是否过小 |
| 抽屉卡顿 | 降低 `CollapseReleasePerTick`（6 → 3）和 `Max Active Rigidbodies`（24 → 12）；减少每栋楼的碎块数（128 → 96） |
| 手机发烫 | 把 `tier` 设成 Low、关闭 Soft Particles、降低 `shadowDistance` |
