# 配置与动画时序

首次在新版「全局设置」中保存后，程序优先读取[用户数据目录](cross-platform.md#升级与回退)中的 **`pet.config.json`**。手动编辑后选择「全局设置 → 重新读取配置」并确认，无需重新编译。配置错误时会提示并继续使用原配置。

下表列出程序默认值。[项目配置](../pet.config.json)保留了已有调参。实际播放和跟随使用当前加载的配置。

| 配置项 | 默认值 | 含义 |
| --- | --- | --- |
| `obsEnabled` | false | 启动本机 OBS 浏览器源，同步所选屏幕上的桌宠。 |
| `showObsMenu` | false | 在桌宠的一级菜单显示「OBS 浏览器源」。隐藏入口后仍可从全局设置中选择采集屏幕。 |
| `fleetHotkey` | `Ctrl+Alt+G` | 单桌宠时开始或停止跟随，多桌宠时集合或解散已有舰队。在「全局设置 → 快捷键」修改，两种模式共用。 |
| `interaction.dispersalSpeedMultiplier` | 1 | 解散飞行速度相对原速的倍率，可设 0.1–10。单桌宠和舰队共用，包含同步鼠标时飞回桌边或散步范围的路程。 |
| `interaction.hoverDelaySeconds` | 0.45 | 鼠标停留多久开始注视，单位为秒 |
| `interaction.petCooldownSeconds` | 4 | 两次抚摸回应的最短间隔，单位为秒 |
| `interaction.followHoverFadeSeconds` | 0.18 | 同步跟随淡化和鼠标悬停淡化共用的渐变时长，降低和恢复各用此时长。范围 0–3 秒，0 表示立即切换。 |
| `interaction.followHoverHoldSeconds` | 0.5 | 指针离开所有队员的可见像素后，舰队保持低不透明度的秒数。再次碰到队员会重新计时。设为 0 可直接开始恢复。 |
| `opacityPercent` | 100 | 全局不透明度，整数 0–100，作用于角色和飞帽。悬停不透明度按此基础值的百分比计算。 |
| `interaction.dimWhileSyncFollowing` | false | 「同步鼠标」模式中，实际跟随鼠标的桌宠使用淡化不透明度。鼠标锁定、停止跟随或舰队解散时恢复原有外观。此开关只影响显示。 |
| `interaction.followHoverOpacityPercent` | 50 | 同步跟随淡化、跟随穿透时的悬停淡化和幽魂形态共用的比例，整数 0–100。100 表示使用整体不透明度。 |
| `interaction.followPathSlowDelaySeconds` | 0.06 | 最后一次快速采样后，恢复停靠判断的等待秒数。设为 0 表示在第一次慢速采样时立即恢复。 |
| `interaction.followPathFastCursorSpeed` | 650 | 路径跟随把鼠标判为快速移动的速度，单位为屏幕像素/秒。调低更容易触发，设为 0 关闭快速掠过判断。 |
| `interaction.followPathHorizontalDistance` | 35 | 路径跟随的环绕距离，范围 1–200。多只桌宠组成的舰队用它调整椭圆环的间距，并为各只伙伴的实际体形留出空间。 |
| `interaction.followPathVerticalOffset` | -5 | 单只跟随时的悬浮高度，范围 −200 到 200 原图像素。负数向上，正数向下。两只及以上时鼠标在独立的小椭圆的两个焦点之间切换。 |
| `interaction.followPathBobAmplitude` | 1.25 | 单侧浮动幅度，范围 0–100 原图像素。设为 0 时维持悬浮姿势并停止上下起伏。 |
| `interaction.followPathBobPeriodSeconds` | 2.8 | 完成一次上下起伏的秒数，范围 0.1–120。 |
| `interaction.followHaltDelaySeconds` | 0.2 | 确认停稳并播放停步动画的等待时间，单位为秒，范围 0–3。弹簧跟随从速度和有效拉力都接近零时开始计时。 |
| `interaction.followGap` | 14 | 普通跟随的基础距离，也是弹簧跟随的自然绳长，单位为原图像素。普通跟随在基础距离上多留 14 像素，供角色松散停靠。 |
| `interaction.followResumeMargin` | 14 | 普通跟随重新起步的额外余量。跟随点离开桌宠超过基础距离加此项、再加 30 像素时重新起步。以上距离随角色缩放。 |
| `interaction.followMinSpeedMultiplier` | 0.65 | 最低跟随步速倍率，必须大于 0，且不超过最高倍率。设为 1.5 时，接近鼠标仍按普通步速的 1.5 倍移动，抵达停靠点即停。 |
| `interaction.followMaxSpeedMultiplier` | 5 | 最高跟随步速倍率，范围 1–50。离停靠点超过 48 个原图像素开始加速，220 像素处达到最高倍率。 |
| `interaction.followSpringHz` | 1.5 | 弹簧频率，范围 1–20 Hz。越高，绳子伸长时的牵引越强。 |
| `interaction.followSpringDamping` | 0.55 | 阻尼比，范围 0.2–2。调小会延长滑行，调大会更快收步。 |
| `interaction.followSpringMaxSpeed` | 900 | 弹簧跟随速度上限，范围 20–3000 原图像素/秒。5 倍大小时，900 对应 4500 屏幕像素/秒。 |
| `interaction.followSpringWakePixels` | 24 | 停稳后，鼠标从停下的位置移出多少屏幕像素才重新起步，范围 2–300，与角色缩放无关。 |
| `interaction.followSpringPassSpeed` | 650 | 弹簧跟随尝试越过指针的鼠标速度阈值，单位为屏幕像素/秒；设为 0 可关闭冲过头。 |
| `movement.pixelsPerSecond` | 24 | 每秒走过的原图像素数。4 倍大小时为每秒 96 个屏幕像素 |
| `movement.hoverSpeedMultiplier` | 1.8 | 普通悬浮相对步行的速度倍率。默认步速下每秒飞行 43.2 个原图像素 |
| `movement.pixelsPerCycle` | 16 | 走完四帧步态的原图距离。默认每走 4 个原图像素换一帧，约每秒 6 帧 |
| `movement.nearbyRadius` | 44 | 附近散步时，从中心向每一侧可走的原图距离 |
| `movement.nearbyPauseMin` / `nearbyPauseMax` | 8 / 18 | 附近散步每走完一段的停留秒数 |
| `movement.edgePause` | 3 | 桌边漫游到达边界后的停留秒数 |
| `windIntervalSeconds` | 60 | 两次抽取之间的秒数，须大于 0 |
| `windCalmProbability` | 0.3333333333333333 | 每次抽到无风的概率，范围为 0–1 |
| `animations.wind.frames` | `[0,1,2,3]` | 原图顺播；不往返，也不补帧 |
| `animations.wind.frameTicks` | `[8,8,8,8]` | 各帧持续的游戏 tick 数 |
| `finalFrameHoldSeconds` | 0.25 | 收尾姿势完整显示的最短秒数。原有停顿较长时沿用原时长，设为 0 可恢复纯原帧时长。 |
| `finalFrameHoldEnabled` | true | 允许额外延长末帧。关闭后按原帧时长播放。 |
| `actionFinalFrameHolds` | {} | 按动作 ID 覆盖末帧规则。例如 `{"wave": false}` 让挥手按原节奏收尾。移除该项即恢复动画自己的规则。 |
| `gameFramesPerSecond` | 30 | 每秒游戏 tick 数 |
| 每个动作的 `speed` | 1 | 速度倍率；2 为两倍速，0.5 为半速 |
| `defaultScale` | 5 | 首次使用和新伙伴的大小。已保存的个人大小优先。 |
| `desktopOnly` | false | 仅在桌面显示，暂停窗口吸附。 |
| `defaultWindowSnapEnabled` | true | 新伙伴可拖放到窗口上沿。 |
| `defaultWindowPinEnabled` | true | 支持时新伙伴悬挂会置顶所挂窗口。 |
| `sceneSoundsEnabled` | false | 打开动画和围巾音效。 |
| `sceneVolumePercent` | 100 | 所有伙伴共享音量，整数 0–100，设为 0 静音。 |
| `scarfSecondsPerStep` | 60 | 每 2 个原图像素对应的秒数，0.01–300，最多两位小数。仅在下次计时时生效。 |
| `scarfGradient` | `length` | 柔性围巾按当前可用长度变色。可选 `ratio` 按剩余时间比例渐变。 |
| `ambient.intervalSecondsMin/Max` | 45 / 120 | 两次收藏自动播放之间的安静间隔；从完成或中断后起算 |
| `ambient.avoidRecentCount` | 1 | 尽量避开最近播放的收藏动画；吹风不计入这份记录 |

每次抽选使用当前形态可播放的收藏，默认避开最近播放的一项。有多个候选时等概率抽选。修改收藏后下一次抽选即生效。收藏、每只桌宠的围巾偏好（模式 `scarfMode` 和颜色 `scarfColor`）及窗口开关保存在用户目录的 `state.json` 和 `companions.json` 中。开机自启读取当前系统的注册状态，不随配置文件复制。部分选项按[平台支持情况](cross-platform.md#平台差异)显示。

`scarfColor` 默认使用 `auto`，保留日常原色、弹性 Blue 和柔性计时渐变。`length` 让弹性围巾随长度变色。八种固定色为 Blue `#5060EB`、Aqua `#55FFFF`、Purple `#BA47AE`、Green `#A4F85F`、Orange `#F9784D`、Yellow `#FFFF44`、Pink `#FF8A90` 和 Gold `#FEE502`。`rainbow` 表示炫彩，`omega` 表示 Omega 炫彩，悬挂时，斜向色带随围巾拉长而展开，同一种颜色最多出现两段。固定色和两种炫彩适用于日常动作、场景动画和图鉴预览，也会覆盖拉伸和计时渐变。

旧存档若没有 `scarfColor`，先检查 `rainbowScarf` 是否开启，再沿用 `scarfElasticColor`。非弹性模式下的旧默认蓝色按 `auto` 处理。保存时只写新颜色字段。

`events` 定义场景的形态和名称。六个基础场景在根目录的 `pet.config.json`，其他场景的原始片段在 `assets/scenes/chapter1.json` 至 `chapter5.json`。

### 片段与帧时长

`animations` 定义单个片段；`actions` 将片段组成一次完整表演。例如 `wave` 依次播放 `waveStart`、`waveLoop`、`waveEnd`。每个片段都能设置帧序、每帧时长、速度和循环次数。修改新片段时也会校验素材、参数和画布边界。

每段动画首次显示的停顿设置由最后一个片段的 `holdFinalFrame` 决定。片段省略该字段时，单次播放的片段保留收势，可循环的片段按原节拍结束。菜单点播和收藏自动播放共用同一份末帧设置。

普通风下，四帧待机的每帧时长为 `frameTicks[i] / gameFramesPerSecond / speed`，默认每帧 **0.267 秒**、每轮 **1.067 秒**。平台侧身待机在同一轮内播放六张原帧。风向、风力和进度由桌宠时钟统一驱动，换姿势时接着当前进度播放。

推眼镜使用原版两帧，预览帧序为 `[0,1,0]`，时长为 `[5,20,5]` ticks，播放一次后回站姿。GML 中抬手到推眼镜有 4/5 ticks 的场景示例；游戏中的后续停留由对白控制，本版选择 20 ticks 作为可调的独立预览停留时间。

摆弄耳朵使用 13 张原图，顺播后以第 0 帧衔接回站姿，共约 2.93 秒。挥手用起始三帧抬手、原版四帧循环两次，再逆序使用抬手帧放下手，共约 2.43 秒。
