# Map001 环境渲染与调参手册

2026-12-16 · Unity 6000.3.21f1 · URP · PC 正交战斗相机

**日常调光从 [Afternoon.asset](Lighting/Presets/Afternoon.asset) 开始。** 当前场景选中「下午斜阳」。编辑这个预设，观察 Game 窗口。要改变影子的长度，调太阳角度。要改变影子的软硬，调相机。要让背光处更亮，先调环境漫反射补光。

文档所在目录为 `Assets/EnvironmentPBR/`，下文省略这个前缀。数值是保存到磁盘的快照。当前太阳高度角 **52°**、方位角 **−48°**、强度 **1**、阴影强度 **0.8**，与场景保存值一致。早期测试用过 32° 和 0.73，不应拿旧图反推当前参数。

## 01 快速定位

| 想改变什么 | 在哪里调 | 先做一次小幅对比 |
| --- | --- | --- |
| 背光处太沉，白色平台已经够亮 | Afternoon → Diffuse Fill | 0.24 → 0.29。看扶手下方的地面，保留墙脚接触感 |
| 整个环境偏暗 | Afternoon → Exposure EV | 0.53 → 0.63。观察地面和白色花坛，角色不会跟着等量变亮 |
| 阴影占地太大 | Afternoon → Elevation | 52° → 57°。太阳提高，平地投影通常缩短 |
| 投影方向不合适 | Afternoon → Azimuth | 每次改 5°，观察高台投影是否横穿战斗区 |
| 投影太黑 | Afternoon → Shadow Strength | 0.8 → 0.72，比较同一片背光地面 |
| 影子像刀切 | Main Camera → Map Shadow Quality | Penumbra Slope 从 0.12 试到 0.16。远端仍偏硬时再增加 Max Penumbra |
| 阴影偏蓝 | Afternoon → Cool Shadows | 0.035 → 0.02，保留少量冷暖差 |
| 远楼太清楚 | Afternoon → Focus Range | 24 → 20，让雾更快达到目标浓度 |
| 战斗中心起白雾 | Afternoon → Focus Lead | 7 → 5，让雾晚一些出现。再检查 Shaft Strength |
| 城市下层显得太平 | Afternoon → Low Fog | 0.075 → 0.09，用广角查看街面以下的墙体 |
| 扶手像整块金属 | [扶手.mat](Materials/扶手.mat) | 先恢复两项金属度到 0.16，再调保护漆光滑度 |
| 前景楼房挡住玩家 | Main Camera → Object Fade Controller | Occluded Alpha 从 0.7 试到 0.5，检查遮挡解除后的恢复 |
| 想保留界面层次 | 保留 UI 遮罩和 Map001Post 的 Vignette | 先用补光和曝光调场景，别用删遮罩来补偿 |

表中箭头右侧是试调建议，未写入工程。一次只改一项，固定相机位置、时段和 UI 状态做对比。要复原就把该字段调回左侧值。

## 02 系统如何协作

打开 [2_Battle_Scene_Map001.unity](../Scenes_Chaos/2_Battle_Scene_Map001.unity)。三个常用入口是 **Directional Light** 上的 Environment Lighting Controller、**Main Camera** 上的 Map Shadow Quality 与 Object Fade Controller，以及 **Global Volume** 指向的 Map001Post。

| 已落实的工作 | 在画面里的作用 | 主要入口 |
| --- | --- | --- |
| 自定义环境 PBR 与虚化变体 | 保留原贴图与配色，用金属度、粗糙度、抛光层区分石材、涂层、金属与建筑 | Materials、Shaders |
| 三套时段预设与自动刷新 | 统一太阳、天空、环境色、雾、间接光和反射的选择 | Lighting/Presets |
| 六方向间接光 | 根据世界位置和表面朝向补入周围反弹光 | Lighting/Indirect |
| 三个静态 HDR 反射区域 | 街道、平台、楼梯口分别提供周围环境的反射 | Lighting/Reflections |
| 级联阴影、PCSS 与 SSAO | 远离遮挡物的投影更柔和，接缝和墙脚仍有接触感 | Main Camera、Map001Renderer |
| 分层空气透视、体积光与高度雾 | 拉开近景、战斗层和远楼，街面以下逐渐淡入冷色雾 | Atmosphere、MapAtmosphere.hlsl |
| 环境调色与后处理 | 环境先完成补光和色调调整，主相机随后处理 ACES、Bloom 与暗角 | MapAtmosphere.hlsl、Map001Post |
| 遮挡处理与 UI 分层 | 选定前景物体按覆盖率消隐，保留战斗 UI 的遮罩与视觉层次 | ObjectFadeController、UI_Camera |

**一帧的实际顺序**　主相机选择专用渲染器 → 太阳阴影与深度预通道 → 半分辨率体积光计算 → 环境材质计算直接光、间接光、软阴影、遮蔽和反射 → 环境调色与空气合成 → 主相机后处理 → UI 叠加。各项光照在 PBR 着色时共同求值。体积光缓冲在不透明物体绘制前生成，只有接入它的环境 Shader 会读取。

## 03 光照预设与实时预览

1. 在 Hierarchy 选中 Directional Light，确认控制器启用且当前场景为活动场景。
2. 在 [Presets 文件夹](Lighting/Presets) 选中一个预设。面板会提示它是否正在使用。只选中资源不会切换时段，切换请点「切换场景到此预设」或修改控制器的 Preset。
3. 修改正在使用的预设。编辑器下一次更新会调用 Apply，并触发画面重绘。若看不到变化，检查 Sky 引用，再用控制器的「应用当前光照预设」交叉验证。
4. 定稿后保存场景与资源。建议退出 Play 再调定稿值，运行时改动 ScriptableObject 资源也可能保留。直接改 Directional Light 的颜色、强度或旋转，会在再次应用预设时被覆盖。

| 字段 | [ClearDay.asset](Lighting/Presets/ClearDay.asset) | [Afternoon.asset](Lighting/Presets/Afternoon.asset) | [Sunset.asset](Lighting/Presets/Sunset.asset) |
| --- | --- | --- | --- |
| elevation | 48 | 52 | 17 |
| azimuth | -30 | -48 | -65 |
| sunlight | #FFFAF0 | #FFDD99 | #FFB875 |
| intensity | 1.26 | 1 | 2.15 |
| shadowStrength | 0.92 | 0.8 | 0.92 |
| skyFill | #A3C4F0 | #91B5E8 | #828AC7 |
| horizonFill | #8AA6BD | #7D9CB5 | #8A758F |
| groundFill | #5C6B75 | #5C6B75 | #5C6B75 |
| haze | #C7E3FA | #C7E3FA | #FCBA99 |
| exposureEV | 0.06 | 0.53 | -0.08 |
| diffuseFill | 0 | 0.24 | 0 |
| coolShadows | 0.045 | 0.035 | 0.105 |
| warmLights | 0.018 | 0.055 | 0.085 |
| aerialStrength | 0.21 | 0.27 | 0.32 |
| aerialStart | 38 | 38 | 38 |
| aerialRange | 28 | 28 | 28 |
| useAtmosphere | 1 | 1 | 1 |
| focusLead | 7 | 7 | 7 |
| focusRange | 24 | 24 | 24 |
| lowFog | 0.065 | 0.075 | 0.09 |
| shaftStrength | 0.0025 | 0.0035 | 0.003 |
| reflection | 0.94 | 0.94 | 0.94 |
| indirectWeight | 0.78 | 0.78 | 0.78 |

### 参数怎样影响画面

- **Sky / Sunlight / Intensity** 分别控制天空材质、太阳颜色和直射强度。主光会影响受光角色，环境专属调色只作用于接入该 Shader 的物体。
- **Sky Fill / Horizon Fill / Ground Fill** 对应天空、地平线和地面三色环境光。烘焙间接光权重较高时，调整环境色可能只看到部分变化。
- **Exposure EV** 在线性空间乘以 2 的 EV 次方。增加 1 EV 会把进入环境调色的非自发光部分乘二，经过 ACES 后屏幕亮度不会简单翻倍。
- **Diffuse Fill** 在 PBR 求值前增加漫反射补光，按法线朝向加权，浅色表面少加，接触遮蔽仍生效。**Cool Shadows / Warm Lights** 分别调暗部冷色和亮部暖色。
- **Indirect Weight** 混合烘焙间接光与原始环境照明。0 可用于对照。**Reflection** 对应全局环境反射强度，局部探针还受各自强度、覆盖范围和材质粗糙度影响。
- **Haze** 控制空气颜色。**Aerial Strength** 是距离雾的目标混合强度。新旧雾路径使用不同的距离参数，详见第 06 节。

### 谁负责刷新

| 文件 | 职责 |
| --- | --- |
| [EnvironmentLightingProfile.cs](Lighting/Scripts/EnvironmentLightingProfile.cs) | 定义预设数据、滑杆范围和编辑器变更标记 |
| [EnvironmentLightingController.cs](Lighting/Scripts/EnvironmentLightingController.cs) | 将活动预设写入太阳、RenderSettings、探针和 Shader 全局参数。编辑器监听预设修改，运行时通过 Select 或 Apply 应用 |
| [LightingInspector.cs](Editor/LightingInspector.cs) | 显示生效状态、切换按钮、手动应用及静态烘焙提示 |

运行时代码需要切换到黄昏时，调用 `controller.Select(EnvironmentLightingController.TimeOfDay.黄昏都市)`。独立构建中没有编辑器监听器，脚本直接改当前预设字段后需调用 `controller.Apply()`。若只想临时改数值，应先创建运行时副本。

## 04 材质、贴图与遮挡虚化

**选择对象的 Mesh Renderer，展开 Materials，点进对应 .mat。** 修改共享材质会影响全部引用它的物体。只想调整一个物体时，先复制材质并重新分配给该槽位。

| 文件 | 作用 |
| --- | --- |
| [EnvironmentPBR.shader](Shaders/EnvironmentPBR.shader) | 普通不透明环境材质，Shader 名为 Chaos/Environment/PBR |
| [EnvironmentPBRFade.shader](Shaders/EnvironmentPBRFade.shader) | 可遮挡消隐的 PBR Fade 变体，按像素抖动裁剪，不是景深模糊 |
| [EnvironmentInput.hlsl](Shaders/EnvironmentInput.hlsl) | 读取基础色、法线、金属度、遮蔽、自发光和虚化参数 |
| [EnvironmentForward.hlsl](Shaders/EnvironmentForward.hlsl) | 材质分区、抛光、嵌条、PBR 受光、间接光、环境补光和空气合成 |
| [MaterialMigration.cs](Editor/MaterialMigration.cs) | 选中对象及其子级的材质转换工具，复用已有转换结果 |
| [ObjectFadeController.cs](../Scripts/7_UI/Interaction/ObjectFadeController.cs) | 检测玩家或格子视线遮挡，为目标 Renderer 写入覆盖率。无碰撞体的静态 Fade 网格也会缓存并检查局部包围盒 |
| [SpriteAffectedByLight.shader](../Shader/SpriteAffectedByLight.shader) | 已接入 MapIndirect 的间接光采样。仍使用自身受光逻辑，不会自动获得环境材质全部调色和体积雾 |
| [SurfaceGrain.png](Textures/SurfaceGrain.png) | 遗留纹理。当前 49 个环境材质均未直接引用，不需要把它接回材质 |

### 如何读懂材质面板

| 字段 | 调节要点 |
| --- | --- |
| 基础颜色贴图 / 基础颜色 | 贴图乘颜色。保留原配色时使用白色倍率，优先通过光照调整亮度 |
| 法线贴图 / 法线强度 | 改变表面受光方向。表面有块状反光时先核对贴图导入类型、UV 和法线强度 |
| 金属度 (R) / 基础金属度 / 金属度倍率 | 红通道为 0 时取基础金属度，为 1 时取金属度倍率，中间线性插值。此处“倍率”实际是插值终点。无贴图时默认白色 |
| 还原 sRGB 金属度数据 | 当原始金属数据误按颜色导入且不能改共享贴图时才启用。线性数据图避免重复还原 |
| 基础光滑度 / 金属贴图区域光滑度偏移 | 光滑度越高，高光越集中。简单路径下先计算基础光滑度加金属贴图值乘偏移，再限制到 0～1 |
| 精密表面分区 | 按颜色中性程度与金属信息区分材料。开启后才会使用金属粗糙度、彩色涂层粗糙度、粗糙度图和地面嵌条 |
| 粗糙度图 / 权重 | 使用线性 R 通道，权重越大越服从贴图。粗糙度越大反射越模糊，最终光滑度为 1 减粗糙度 |
| 独立抛光层 / 透明保护漆 / 保护漆光滑度 | 不启用精密分区也能使用抛光层。保护漆决定覆盖强度，保护漆光滑度决定表层高光宽度 |
| 环境遮蔽 (G) / 自发光 | 遮蔽读取 G 通道。自发光贴图乘 HDR 颜色，可触发 Bloom，不会自动变成实时光源 |
| 调试预览 | 可逐项看基础色、世界法线、金属度、光滑度、遮蔽和自发光，检查后切回「最终」 |

**扶手的调法**　保留石材底色，优先微调保护漆。当前金属度两端均为 0.16，基础光滑度 0.56，保护漆 0.38，保护漆光滑度 0.81。不要为了增强边缘亮线把整个扶手调成纯金属。楼房仍依赖已有贴图，未单独分离每块玻璃。

### 让指定物体在遮挡时淡出

1. 在非运行状态选中目标，使用 `Tools → 环境 PBR → 选择对象及子级 → 转换为遮挡虚化 PBR`。恢复时可选「转换为普通 PBR」。先检查选中范围，命令会处理子级。
2. 工具支持符合条件的 URP/Lit 和已有两种环境 Shader，透明、裁剪等不兼容材质会跳过。转换后检查材质槽和贴图，保存场景。它不会自动重建人工调过的材质。
3. 在 Main Camera 的 Object Fade Controller 检查 Target Camera、玩家引用与 Occlusion Layers。场景的 Occluded Alpha 为 0.7，越低越透。淡出速度 12、恢复速度 6、释放延时 0.2 秒。无碰撞体网格在组件启用时缓存，运行中更换材质后需重新启用组件。
4. 运行并移动玩家到物体后方，检查遮挡时消隐、离开后恢复、支撑地面没有误淡出。当前使用 Fade 的是楼房1和二层售货机。


## 05 柔和阴影与接触感

**先定投影面积，再定深浅，最后看边缘。** 用高台或楼房的长投影判断柔和度，柱脚附近应保留较清晰的接触边。单独调 Shadow Strength 只会改变阴影深浅。

| 文件或组件 | 工作方式 | 调整建议 |
| --- | --- | --- |
| [PC_RPAsset.asset](../Settings/PC_RPAsset.asset) | 在原 PC 管线中注册 Map001 专用 Renderer，默认项仍为 0 | 保留槽位顺序，避免影响其他场景 |
| [MapShadowQuality.cs](Lighting/Scripts/MapShadowQuality.cs) | 主相机使用默认 Renderer 且管线匹配时，临时切到槽位 1，渲染上下文结束后恢复。主相机渲染时阴影图从 2048 提至 4096，四级分割为 0.42、0.60、0.78，Bias 为 0.26，Normal Bias 为 0.32 | 先用相机面板的两个半影参数。分辨率、分割和偏移由脚本设置，管线面板静态值不能代表这一帧 |
| [MapSoftShadows.hlsl](Shaders/MapSoftShadows.hlsl) | 环境材质使用 PCSS，先用 16 个样本搜索遮挡，再用最多 48 个样本过滤。遮挡距离越大，半影越宽 | Penumbra Slope 为 0.12，Max Penumbra 将半径限制在 0.48 米。Slope 设为 0 可对照 URP 过滤。按 PC 四级级联路径验证，其他平台需另测 |
| [Map001Renderer.asset](Lighting/Map001Renderer.asset) | 屏幕空间环境遮蔽 SSAO 为全分辨率，Intensity 1.2、Radius 0.38、Direct Lighting Strength 0.16 | 墙脚有黑边时先小幅降低 Intensity。范围过宽再减 Radius。不要靠加重 SSAO 制造大面积投影 |

专用 Renderer 也保留了原有的[场景描边](../Shader/Cartoon/Runtime/EnvironmentCartoonOutlineFeature.cs)与[反击时刻遮罩](../Scripts/3_Turn/CounterTimeMaskFeature.cs)。环境材质的半影设置不会自动改变角色专用 Shader。

## 06 空气透视、体积光和高度雾

正交镜头下远处物体不会因透视明显缩小。这里利用远景对比度下降、下层偏冷和受光空气的亮度差来分层。主战斗区保留清晰度，远楼和街面以下逐渐淡出。

| 文件 | 在渲染中的作用 |
| --- | --- |
| [MapAtmosphereFeature.cs](Atmosphere/MapAtmosphereFeature.cs) | 在专用 Renderer 的不透明物体绘制前安排 RenderGraph 通道。宽高各减半，当前 32 步，可调 8～48 步。Street Height 为 0.81，决定街面基准 |
| [SunScattering.shader](Atmosphere/SunScattering.shader) | 用正交相机深度重建空间位置，沿视线抖动采样主光阴影，积分距离上限 32 米。RGB 保存散射，Alpha 保存线性深度 |
| [MapAtmosphere.hlsl](Shaders/MapAtmosphere.hlsl) | 按深度进行四点双边上采样，减少前景边缘漏光。叠加远景空气色、下层雾并柔化高亮 |

### 为什么有些雾参数看起来无效

- **Use Atmosphere 开启且专用通道生效**时，用 Focus Lead 和 Focus Range。前者越大，雾越早开始。后者越小，远近变化越快。以相机高度 21.1、俯角 35°、街面 0.81 为例，中心射线到街面约 35.37 米，提前 7 米后约从 28.37 米开始，过渡跨度为 24 米。相机移动后以实际深度为准。
- **Low Fog** 主要看街面以下，当前 0.075。**Shaft Strength** 调受光空气，当前 0.0035，建议每次试改 0.001。**Aerial Strength** 当前 0.27，若远楼发白，先减到 0.22 看轮廓。
- **关闭 Use Atmosphere** 后检查 Aerial Start 和 Aerial Range，下午对应 38、28，走简化距离雾和 Unity MixFog 路径。两套起始距离不叠加。
- 使用 Map001 的正交 Base Game 相机验证。确认 Map Shadow Quality 启用、PC 管线匹配、专用 Renderer 的空气通道开启，并有深度和主光阴影。Scene 窗口不能代替这个测试。

## 07 间接光、天空和反射

**间接光决定背光墙面收到多少反弹光，反射决定抛光石材或金属表面映出什么。** 同名资源位于不同目录，日常调光只打开 Presets。下表按时段列出每份预设的配套数据。

| 天空 | 间接光 | 街道 | 高台 | 楼梯口 |
| --- | --- | --- | --- | --- |
| [ClearDay.mat](Lighting/Skybox/ClearDay.mat) | [ClearDay.asset](Lighting/Indirect/ClearDay.asset) | [ClearDayStreet.exr](Lighting/Reflections/ClearDayStreet.exr) | [ClearDayPlatform.exr](Lighting/Reflections/ClearDayPlatform.exr) | [ClearDayLanding.exr](Lighting/Reflections/ClearDayLanding.exr) |
| [Afternoon.mat](Lighting/Skybox/Afternoon.mat) | [Afternoon.asset](Lighting/Indirect/Afternoon.asset) | [AfternoonStreet.exr](Lighting/Reflections/AfternoonStreet.exr) | [AfternoonPlatform.exr](Lighting/Reflections/AfternoonPlatform.exr) | [AfternoonLanding.exr](Lighting/Reflections/AfternoonLanding.exr) |
| [Sunset.mat](Lighting/Skybox/Sunset.mat) | [Sunset.asset](Lighting/Indirect/Sunset.asset) | [SunsetStreet.exr](Lighting/Reflections/SunsetStreet.exr) | [SunsetPlatform.exr](Lighting/Reflections/SunsetPlatform.exr) | [SunsetLanding.exr](Lighting/Reflections/SunsetLanding.exr) |

### 间接光什么时候要重烘

[MapIndirect.hlsl](Shaders/MapIndirect.hlsl) 根据世界坐标从三维网格进行三线性采样，再按法线组合六个方向的光照。网格为 64 × 14 × 88，间隔 0.6 米，六组方向数据沿 X 轴打包。[MapGIBaker.cs](Editor/MapGIBaker.cs) 管理编辑器烘焙和写入，[MapGI.compute](Editor/MapGI.compute) 计算两次反弹。不要单独修改 Probe Origin 或 Spacing，否则会把采样位置与数据错开。

1. 调曝光、雾、半影或间接光混合权重可以直接预览。大改太阳、天空、固定建筑或主要表面颜色后，实时直射光会与旧的烘焙数据有差异。当前预设值不能证明之前烘焙用的角度和强度。
2. 先固定机位，用 Indirect Weight 从 0.78 切到 0 再恢复，分辨暗部问题来自哪里。定稿前备份 Lighting/Indirect 下三份资源和预设。
3. 退出 Play，打开并激活 Map001，确认「场景」模型与太阳正常，执行 `Tools → 环境 PBR → 重新烘焙 Map001 三套间接光`。该命令同时处理三个时段。检查 Console 和资源引用，逐时段复查墙角、楼梯底和扶手。
4. 这个菜单只更新自定义间接光。反射需要单独捕获。场景目录原有的 [LightingData.asset](../Scenes_Chaos/2_Battle_Scene_Map001/LightingData.asset) 和 [ReflectionProbe-0.exr](../Scenes_Chaos/2_Battle_Scene_Map001/ReflectionProbe-0.exr) 与这里的三套数据分开管理。

### 三个反射区怎么调

| 对象 | 对应预设字段 | 盒子大小 | 优先级 | 混合距离 |
| --- | --- | --- | --- | --- |
| Reflection Probe | Street 街道 | 54 × 24 × 64 | 1 | 1.4 |
| Reflection Probe (1) | Platform 高台 | 30 × 10 × 42 | 2 | 1.4 |
| Map001 Landing Probe | Landing 楼梯口 | 13 × 7 × 13 | 3 | 2.4 |

三处使用盒投影，每个时段各有三张静态 HDR 立方体贴图，每面 256 像素，含 9 级 mip。反射跳变先检查探针范围和过渡区。反射太锐先调材质光滑度。建筑位置或天空定稿后，按时段应用预设、分别捕获对应探针，核对导入的 Cubemap，再赋给该时段的 Street、Platform、Landing。之前的捕获使用编辑器 API `Lightmapping.BakeReflectionProbe`，工程内未提供一键重烘九张反射的菜单。先输出到新路径验证，避免覆盖其他时段。

## 08 后处理、UI 与运行模式

[Map001Post.asset](Lighting/Map001Post.asset) 由 Global Volume 使用。以下是保存值。修改共享 Volume Profile 会影响所有引用它的相机和场景。

| 项目 | 当前值 | 观察位置 |
| --- | --- | --- |
| Tonemapping | ACES | 看白色高台有没有丢掉亮部层次 |
| Bloom | Threshold 1.12、Intensity 0.17、Scatter 0.54、Clamp 12，高质量 | 看灯带和自发光边缘。大面积泛白时先检查阈值 |
| White Balance / Color Adjustments | 温度 2、对比度 3、饱和度 −2、后曝光 0 | 影响进入后处理的整幅相机图像。只提亮环境优先用预设 |
| Vignette | 强度 0.19、平滑度 0.38 | 保留边缘压暗，为 UI 提供层次 |
| Chromatic Aberration | 默认强度 0 | 反击时刻可由 CounterTimeManager 临时驱动 |

UI_Camera 负责 UI 层。上半屏「UI遮罩-上」透明通道约 0.698，和相机暗角共同影响观感。按本项目要求保留两者。判断环境亮度时，选同一块地面并让它保持在相同屏幕位置。

### 对齐编辑与运行的对比条件

1. 两边都看 Game，固定分辨率、时段、主相机位置、旋转、Orthographic Size 及 UI 状态。先等开场移动结束。
2. [BattleCameraController.cs](../Scripts/7_UI/Interaction/BattleCameraController.cs) 的 focusPlayerOnSceneEnter 开启后会在进场时聚焦玩家。截图里扶手、花坛和主角整体上移时，先排查构图。相同的地面进入遮罩覆盖区，观感也会变化。
3. 检查运行时活动控制器、太阳角度、相机 Renderer 和 Volume。确认相同预设后再看远景雾与遮挡虚化。手牌、角色状态与任务 UI 会在运行中更新，无法仅靠光照预设让两张截图逐像素一致。

## 09 验证与维护

- **预设完全无变化**　确认活动场景和面板生效提示，点击应用。临时将 Exposure EV 加 0.5，观察使用环境 PBR 的地面，随后恢复。若仍无变化，检查 Console 编译错误、Sky 引用、控制器和实际材质。编辑器脚本未刷新时重新导入对应脚本。
- **局部材质变粉**　执行 [Verify.cs](Editor/Verify.cs) 提供的 `Tools → 环境 PBR → 验证材质和着色器`。查看 Console 首条 Shader 编译错误，检查 Shader 引用及 include 文件。通过资源检查后仍需看 Game 实际画面。
- **出现马赛克或斑纹**　先切基础色调试，再看金属度、法线和光滑度。基础色已有图案时核对原贴图、UV 和导入设置。只在遮挡时出现的点阵可能是 Fade 裁剪。保持表面清洁，不用污渍噪声补材质层次。
- **性能下降**　分别对比 PCSS 与默认过滤、体积光 32 步与 16 步、SSAO 开关。固定分辨率，用 GPU Profiler 记录帧耗时。此前隔离测试不能代表完整战斗帧率。
- **交付前**　复查三个时段、近远镜头、楼梯过渡、玩家被挡与恢复、反击特效及 UI。历史隔离测试曾出现 ChaosMainShadow 可能未初始化的编译警告，重新编译时需检查当前 Console。本手册按工程文件整理，未重新运行 Unity 或重烘资源。

## 10 材质索引

以下 49 份材质均可在场景序列化引用中找到。表内为材质输入值，最终像素还取决于贴图、分区与照明。金属两端对应 Metal Base 和 Metallic，光滑为 Smoothness，漆层两项依次为覆盖量和光滑度。横线表示没有启用该层或未单独保存该参数。点击材质名可定位文件。

| 材质 | 类型 | 精密分区 | 金属低端 | 金属高端 | 光滑 | 漆层 |
| --- | --- | --- | --- | --- | --- | --- |
| [一层地面.mat](Materials/一层地面.mat) | PBR | 开 | — | 1 | 0.46 | 0.28 / 0.79 |
| [中间层填充物右.mat](Materials/中间层填充物右.mat) | PBR | 关 | 0.32 | 0.32 | 0.56 | — |
| [中间层填充物左.mat](Materials/中间层填充物左.mat) | PBR | 关 | 0.32 | 0.32 | 0.56 | — |
| [二层-目标点.mat](Materials/二层-目标点.mat) | PBR | 关 | — | 0 | 0.67 | — |
| [二层-目标点1.mat](Materials/二层-目标点1.mat) | PBR | 关 | — | 0 | 0.67 | — |
| [二层地面.mat](Materials/二层地面.mat) | PBR | 关 | 0.12 | 0.12 | 0.48 | — |
| [圆形广告机宣传.mat](Materials/圆形广告机宣传.mat) | PBR | 关 | — | 0 | 0.79 | — |
| [圆形广告机机身.mat](Materials/圆形广告机机身.mat) | PBR | 关 | 0.45 | 0.45 | 0.76 | — |
| [扶手.mat](Materials/扶手.mat) | PBR | 关 | 0.16 | 0.16 | 0.56 | 0.38 / 0.81 |
| [楼房1.mat](Materials/楼房1.mat) | Fade | 开 | — | 1 | 0.38 | 0.32 / 0.87 |
| [楼房2.mat](Materials/楼房2.mat) | PBR | 关 | 0.09 | 0.82 | 0.54 | 0.32 / 0.87 |
| [楼房3.mat](Materials/楼房3.mat) | PBR | 关 | 0.09 | 0.82 | 0.56 | 0.32 / 0.87 |
| [楼房4.mat](Materials/楼房4.mat) | PBR | 关 | 0.09 | 0.82 | 0.48 | 0.32 / 0.87 |
| [楼房5.mat](Materials/楼房5.mat) | PBR | 关 | 0.09 | 0.82 | 0.52 | 0.32 / 0.87 |
| [楼房6.mat](Materials/楼房6.mat) | PBR | 关 | 0.09 | 0.82 | 0.55 | 0.32 / 0.87 |
| [楼房7.mat](Materials/楼房7.mat) | PBR | 关 | 0.09 | 0.82 | 0.56 | 0.32 / 0.87 |
| [楼房8.mat](Materials/楼房8.mat) | PBR | 关 | 0.09 | 0.82 | 0.50 | 0.32 / 0.87 |
| [楼房9.mat](Materials/楼房9.mat) | PBR | 关 | 0.09 | 0.82 | 0.53 | 0.32 / 0.87 |
| [楼梯.mat](Materials/楼梯.mat) | PBR | 关 | 0.48 | 0.48 | 0.64 | — |
| [落地灯ALL.mat](Materials/落地灯ALL.mat) | PBR | 关 | 0.1 | 0.91 | 0.62 | — |
| [装饰-一层-地面彩带装饰.mat](Materials/装饰-一层-地面彩带装饰.mat) | PBR | 关 | 0.03 | 0.65 | 0.67 | — |
| [装饰-一层-装饰纹样.mat](Materials/装饰-一层-装饰纹样.mat) | PBR | 关 | 0.14 | 0.14 | 0.68 | — |
| [装饰-二层-售货机.mat](Materials/装饰-二层-售货机.mat) | Fade | 开 | — | 1 | 0.5 | 0.62 / 0.87 |
| [装饰-二层-售货机文字上.mat](Materials/装饰-二层-售货机文字上.mat) | PBR | 关 | — | 0 | 0.77 | — |
| [装饰-二层-售货机文字下.mat](Materials/装饰-二层-售货机文字下.mat) | PBR | 关 | — | 0 | 0.77 | — |
| [装饰-二层-垃圾桶.mat](Materials/装饰-二层-垃圾桶.mat) | PBR | 关 | 0.52 | 0.52 | 0.66 | — |
| [装饰-二层-小花坛1.mat](Materials/装饰-二层-小花坛1.mat) | PBR | 关 | 0.08 | 0.08 | 0.57 | — |
| [装饰-二层-小花坛1草.mat](Materials/装饰-二层-小花坛1草.mat) | PBR | 关 | 0 | 0 | 0.16 | — |
| [装饰-二层-小花坛2.mat](Materials/装饰-二层-小花坛2.mat) | PBR | 关 | 0.08 | 0.08 | 0.57 | — |
| [装饰-二层-小花坛2草.mat](Materials/装饰-二层-小花坛2草.mat) | PBR | 关 | 0 | 0 | 0.16 | — |
| [装饰-二层-彩条旗.mat](Materials/装饰-二层-彩条旗.mat) | PBR | 关 | 0 | 0 | 0.24 | — |
| [装饰-二层-拱门.mat](Materials/装饰-二层-拱门.mat) | PBR | 关 | 0.58 | 0.58 | 0.74 | — |
| [装饰-二层-方形广告机1.mat](Materials/装饰-二层-方形广告机1.mat) | PBR | 关 | 0.42 | 0.42 | 0.71 | — |
| [装饰-二层-方形广告机1文字.mat](Materials/装饰-二层-方形广告机1文字.mat) | PBR | 关 | — | 0 | 0.77 | — |
| [装饰-二层-方形广告机2.mat](Materials/装饰-二层-方形广告机2.mat) | PBR | 关 | 0.42 | 0.42 | 0.71 | — |
| [装饰-二层-方形广告机2文字.mat](Materials/装饰-二层-方形广告机2文字.mat) | PBR | 关 | 0 | 0 | 0.77 | — |
| [装饰-二层-柱形广告机.mat](Materials/装饰-二层-柱形广告机.mat) | PBR | 关 | 0.47 | 0.47 | 0.73 | — |
| [装饰-二层-柱形广告机文字.mat](Materials/装饰-二层-柱形广告机文字.mat) | PBR | 关 | — | 0 | 0.77 | — |
| [装饰-二层-立式广告牌大.mat](Materials/装饰-二层-立式广告牌大.mat) | PBR | 关 | 0.39 | 0.39 | 0.70 | — |
| [装饰-二层-立式广告牌大文字.mat](Materials/装饰-二层-立式广告牌大文字.mat) | PBR | 关 | 0 | 0 | 0.77 | — |
| [装饰-二层-立式广告牌小.mat](Materials/装饰-二层-立式广告牌小.mat) | PBR | 关 | 0.39 | 0.39 | 0.70 | — |
| [装饰-二层-立式广告牌小文字.mat](Materials/装饰-二层-立式广告牌小文字.mat) | PBR | 关 | — | 0 | 0.77 | — |
| [装饰-二层-立牌.mat](Materials/装饰-二层-立牌.mat) | PBR | 关 | 0.09 | 0.84 | 0.64 | — |
| [装饰-二层-装饰纹样.mat](Materials/装饰-二层-装饰纹样.mat) | PBR | 关 | 0.14 | 0.14 | 0.68 | — |
| [装饰-二层-路灯.mat](Materials/装饰-二层-路灯.mat) | PBR | 关 | 0.12 | 0.89 | 0.61 | — |
| [装饰-二层-门.mat](Materials/装饰-二层-门.mat) | PBR | 关 | 0.48 | 0.48 | 0.68 | — |
| [装饰-负一层-悬挂式广告牌1.mat](Materials/装饰-负一层-悬挂式广告牌1.mat) | PBR | 关 | 0.36 | 0.36 | 0.69 | — |
| [装饰-路障ALL.mat](Materials/装饰-路障ALL.mat) | PBR | 关 | 0.24 | 0.24 | 0.59 | — |
| [装饰-长椅ALL.mat](Materials/装饰-长椅ALL.mat) | PBR | 关 | 0.32 | 0.32 | 0.62 | — |

每个 Unity 资源及文件夹旁的 `.meta` 记录 GUID 和导入设置。移动或提交资源时保留对应的 .meta，避免场景、材质和预设丢失引用。
