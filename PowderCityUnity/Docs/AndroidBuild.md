# Android APK 打包步骤（Unity 2022 LTS / Unity 6 + URP + Vulkan）

---

## 0. 前置

- **Unity Hub** 安装：Unity **2022.3 LTS**（推荐）或 **Unity 6 (6000.x)**
- 安装时勾选模块：**Android Build Support** + **Android SDK & NDK Tools** + **OpenJDK**
- 手机：Android 8.0+，开启 **开发者选项 → USB 调试**（也可用 Build And Run 直接装）
- 手机需要支持 **Vulkan**（大部分 Android 10+ 的骁龙/天玑/Exynos 都支持）

---

## 1. 打开工程并安装依赖

1. Unity Hub → **Add** → 选 `PowderCityUnity` 文件夹 → 用 2022.3 LTS 打开
2. 第一次导入会自动解析 `Packages/manifest.json`（URP 14.0.11、Input System 1.7.0、AndroidJNI）
   - 如果 URP 版本与你的 Unity 不匹配：Package Manager 里把 `com.unity.render-pipelines.universal` 改成对应（2022.3 用 `14.0.x`，Unity 6 用 `17.0.x`）
3. Project Settings → Graphics → Scriptable Render Pipeline Settings → 指定 URP Asset（见 `PrefabSetup.md` §0）
4. 打开 `Assets/Scenes/City.unity`

---

## 2. Player Settings（关键几项）

**Edit → Project Settings → Player**

### Android 标签页
| 项 | 值 |
|---|---|
| Company Name / Product Name | PowderCity / Powder City |
| Package Name | `com.powdercity.sandbox` |
| **Default Orientation** | **Landscape Left**（或 Auto Rotation，但要勾 Landscape Left + Right） |
| Minimum API Level | **Android 8.0 (API 26)** |
| Target API Level | **Automatic (highest installed)** |
| **Scripting Backend** | **IL2CPP** |
| **Target Architectures** | 只勾 **ARM64**（取消 ARMv7） |
| **Graphics APIs** | 列表里**只保留 Vulkan**（点开 Edit，去掉 OpenGLES3；如果低端机要兼容，Vulkan 放第一位，OpenGLES3 第二位） |
| **Multithreaded Rendering** | ✓ |
| **Static Batching** | ✓ |
| **Dynamic Batching** | ✗（URP 下无用） |
| **Color Space** | **Linear**（Graphics 页签） |
| **Auto Graphics API** | ✗（手动指定 Vulkan） |
| **Managed Stripping Level** | Medium |
| **Optimize Mesh Data** | ✓ |
| **Texture Compression** | ASTC |
| **Vulkan Validation** | ✗ |
| **Splash Screen** | Show Splash Screen 可关（Personal 版不能关 Unity Logo） |

### Other Settings → Rendering
| 项 | 值 |
|---|---|
| **Color Space** | Linear |
| **Render Static Batching** | ✓ |
| **GPU Skinning** | ✓ |
| **Graphics Jobs** | ✓（CPU 占用变低，手机要试一下稳定性） |

### 其他
- **Sleep Timeout** 默认即可
- **Resolution and Presentation → Resizable Window** ✓（刘海屏适配）
- **Render outside safe area** ✓

---

## 3. Quality Settings

Project Settings → Quality：

1. 删掉多余的默认档位，只留 **一档**（例如 "Mobile"）
2. 选中它：
   - **Render Pipeline Asset** = `URP_PowderCity`
   - **Anti Aliasing** = 0（URP 内部用 FXAA）
   - **Shadows** = Hard Only（或 Soft Only，Low 档用 Hard）
   - **Shadow Resolution** = Medium
   - **Shadow Distance** = 45（会由 MobilePerformanceManager 动态覆盖）
   - **V-Sync Count** = Don't Sync
   - **Texture Quality** = Full Res
   - **Anisotropic Textures** = Per Texture
3. `MobilePerformanceManager` 的 `Tier` 设为 **Auto Detect**（默认），运行时自动在 低/中/高 之间按内存 + 核数选，并会按帧率自动降档

---

## 4. VRAM / 贴图

- 所有贴图：**Max Size 1024**（远景 512）
- 压缩格式：**ASTC 6×6**（手机） / **ASTC 4×4**（近景）
- 关闭 **Mip Maps 外部保留**
- Read/Write 全部关闭

Project Settings → Quality → 默认的 **ASTC** 已经开了；如果没开：
Edit → Project Settings → Editor → Texture Compression → **ASTC** ✓

---

## 5. 遮挡剔除 + 光照烘焙（见 Materials.md）

1. Window → Rendering → **Occlusion Culling → Bake**
2. Window → Rendering → **Lighting → Generate Lighting**
3. 烘焙完成后检查 `Assets/Scenes/City/LightingData` 已生成

---

## 6. Build Settings

1. **File → Build Settings**
2. Platform 选 **Android** → **Switch Platform**（第一次要 1~5 分钟）
3. Scenes In Build 添加 `Assets/Scenes/City.unity`（拖进列表，确保勾选）
4. 设置：
   - **Texture Compression** = **ASTC**
   - **Build System** = Gradle（或 Internal：只做测试可用 Internal）
   - **Export Project**：如果要用 Android Studio 进一步改可勾；普通打包不用
5. 点 **Build** → 选输出路径（如 `Builds/PowderCity.apk`）→ 等 3~10 分钟
6. 生成一个 **未签名 APK**（默认 debug 签名）可直接安装测试

---

## 7. 真机安装与测试

**USB**（推荐）：
```bash
# 手机连电脑后
adb devices                 # 确认设备在线
adb install -r Builds/PowderCity.apk
adb shell monkey -p com.powdercity.sandbox -c android.intent.category.LAUNCHER 1
```

**直接 Build And Run**：Build Settings → Build And Run（会自动安装并启动）

**看日志**：
```bash
adb logcat -s Unity:V PowderCity:V
```

**性能监控**（Unity 的 Profiler 真机连接）：
- Window → Analysis → **Profiler** → 选 Android 设备
- 或 `adb shell dumpsys gfxinfo com.powdercity.sandbox`
- 或 Window → Analysis → **Frame Debugger** 看每一 Pass

---

## 8. 发布版 APK（签名，可选）

1. Project Settings → Player → Android → **Publishing Settings**
   - 勾 **Custom Keystore**，新建 Keystore（Edit → Project Settings → Player → Publishing Settings → Keystore Manager → Create New）
   - 填 keystore 路径、密码、alias、alias 密码
2. Build Settings → 勾 **Build App Bundle (Google Play)** 可以出 AAB
3. 重新 Build → 得到签名后的 APK

---

## 9. 常见 Android 问题

| 现象 | 原因 / 解决 |
|---|---|
| 启动黑屏 / 闪退 | 1) 手机不支持 Vulkan → 把 Graphics APIs 改成 **OpenGLES3** 重打包；2) IL2CPP 构建的 managed stripping 太激进 → 改成 Minimal |
| 启动卡在 Unity Logo | 可能是 Opaque Texture 没开 / 烘焙过重；看 `adb logcat -s Unity` 的报错 |
| 触屏无反应 | `MobileInputRouter.controller` 没拖 → 检查 Inspector；或 `Editor Simulate Touch` 在真机上没关（脚本事判 `Application.isMobilePlatform`，会自动关） |
| 画面糊 | 相机上 **Render Scale** < 1；或 URP Asset 里 MSAA=0 + 没开 FXAA；把 Render Scale 设 1.0、后处理里加 FXAA |
| 帧率只有 20 | `MobilePerformanceManager.Tier` 切成 **Low**；再把 `CollapseReleasePerTick` 改小（3）；减少建筑数量到 5~6 栋 |
| 贴花没有 | URP Renderer 里没加 **Decal Renderer Feature**；或贴花材质没用 `PowderCity/DecalPowder` |
| 阴影闪烁 | 阴影距离设小（25~35），cascade 1；不要给动态建筑开阴影（Dissolve 之后阴影会闪，可给碎块关 Shadow Cast） |
| 包体太大 | Textures 降 512、把未用 Shader 变体去掉（Project Settings → Graphics → Shader Stripping）、删掉示例资源 |
| Vulkan 上某些材质变黑 | 检查 Shader 里 `CBUFFER_START(UnityPerMaterial)` 和 SRP Batcher 兼容；确认 Shader 用 `#pragma multi_compile_instancing`（本工程 Shader 未开 instancing，不影响运行） |

---

## 10. 工程打包后的验收清单

- [ ] 手机触屏可第一人称移动（左下摇杆）、转动视角（屏幕滑动）、跳跃、冲刺
- [ ] 选**战术刀**（左键/开火键）打在墙面 → 出现**细长粉末化切口** + 粉尘 + 贴花
- [ ] 选**火箭筒**轰楼 → **局部崩塌**（碎块物理飞溅）+ 粉尘弥漫 + 钢筋/窗框等细节外露
- [ ] 连续攻击底层 → **逐层倒塌**（从顶层往下塌）
- [ ] 整栋倒完 → 地面有**粉末堆**（PF_PowderPile / 地面粉尘贴花）
- [ ] 全程没有方块/体素外观（建筑是预切割不规则碎块）
- [ ] 帧率 ≥ 30（低端），≥ 50（中端）
- [ ] 无异常红字日志
