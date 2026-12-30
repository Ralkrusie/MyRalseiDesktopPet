# 配置与动画时序

编辑 **`pet.config.json`**，保存后选择「全局设置 → 重新读取配置」，无需重新编译。配置错误时会提示并继续使用原配置。

下表列出程序默认值。下载包可以在 [`pet.config.json`](../pet.config.json) 中预设不同的值。当前 Windows 包用 `Ctrl+G` 切换跟随，用 `Ctrl+Alt+Shift+R` 打开菜单，收藏播放间隔为 10 至 60 秒。请以「全局设置」中保存的值为准。

| 配置项 | 默认值 | 含义 |
| --- | --- | --- |
| `obsEnabled` | false | 启动本机 OBS 浏览器源，同步所选屏幕上的桌宠。 |
| `showObsMenu` | false | 在桌宠和托盘的一级菜单显示「OBS 采集显示器」。 |
| `multiplayerEnabled` | false | 开启多桌宠模式，恢复已有伙伴和舰队。关闭后切回单桌宠模式，保留伙伴和舰队记录。也可在右键菜单的「伙伴管理」中切换。 |
| `desktopOnly` | false | 所有桌宠的显示层级。`false` 始终置顶，`true` 仅在桌面显示，暂停窗口吸附和悬挂置顶，保留每只的偏好。 |
| `sceneVolumePercent` | 100 | 所有桌宠共用的音效音量，整数 0–100。0 静音，100 为原音量。仍遵守 `sceneSoundsEnabled` 和 `muteGhostSounds`。 |
| `defaultWindowSnapEnabled` | false | 新建桌宠的「吸附应用窗口」初始值。下载包预设为 `true`，可在「全局设置 → 围巾设置」调整。 |
| `defaultWindowPinEnabled` | false | 新建桌宠的「悬挂时置顶窗口」初始值。下载包预设为 `true`，可在「全局设置 → 围巾设置」调整。 |
| `scarfSecondsPerStep` | 60 | 柔性围巾每格对应的秒数。可填 0.01–300 的数字，最多两位小数，例如 `0.25`。计时保留小数，读数向上取整到秒。每格为 2 个原图像素，5 倍时为 10 个屏幕像素。更改从下一次计时生效。 |
| `scarfGradient` | `"length"` | 柔性围巾变色依据。`"length"` 按当前拉伸长度占可拉长度的比例，`"ratio"` 按剩余时长占本次总时长的比例。更改后立即生效，保留原截止时间。 |
| `fleetHotkey` | `Ctrl+Alt+G` | 单桌宠模式下开始或停止跟随，多桌宠模式下让已有舰队「暂时散开」或「重新集合」。在「全局设置 → 快捷键」修改，两种模式共用。 |
| `interaction.dispersalSpeedMultiplier` | 1 | 停止跟随或暂时散开时的飞行速度倍率，可设 0.1–10。两种模式共用，包含同步鼠标时飞回桌边或散步范围的路程。 |
| `interaction.hoverDelaySeconds` | 0.45 | 鼠标停留多久开始注视，单位为秒 |
| `interaction.petCooldownSeconds` | 4 | 两次抚摸回应的最短间隔，单位为秒 |
| `interaction.followHoverFadeSeconds` | 0.18 | 同步跟随淡化和鼠标悬停淡化共用的渐变时长，降低和恢复各用此时长。范围 0–3 秒，0 表示立即切换。 |
| `interaction.followHoverHoldSeconds` | 0.5 | 指针离开所有队员的可见像素后，舰队保持低不透明度的秒数。再次碰到队员会重新计时。设为 0 可直接开始恢复。 |
| `opacityPercent` | 100 | 全局不透明度，整数 0–100，作用于角色和飞帽。悬停不透明度按此基础值的百分比计算。 |
| `interaction.dimWhileSyncFollowing` | false | 「同步鼠标」模式中，实际跟随鼠标的桌宠使用淡化不透明度。鼠标锁定、停止跟随或舰队暂时散开时恢复原有外观。此开关只影响显示。 |
| `interaction.followHoverOpacityPercent` | 50 | 同步跟随淡化、跟随穿透时的悬停淡化和幽魂形态共用的比例，整数 0–100。100 表示使用整体不透明度。 |
| `interaction.followPathSlowDelaySeconds` | 0.06 | 最后一次快速采样后，恢复停靠判断的等待秒数。设为 0 表示在第一次慢速采样时立即恢复。 |
| `interaction.followPathFastCursorSpeed` | 650 | 路径跟随把鼠标判为快速移动的速度，单位为屏幕像素/秒。调低更容易触发，设为 0 关闭快速掠过判断。 |
| `interaction.followPathHorizontalDistance` | 35 | 路径跟随的环绕距离，范围 1–200。两只及以上跟随时，用它调整椭圆环的间距，并为每只伙伴的实际体形留出空间。 |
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
| `defaultScale` | 5 | 首次运行和新邀请的伙伴默认使用 5 倍大小。已有桌宠保留存档中的大小。 |
| `ambient.intervalSecondsMin/Max` | 45 / 120 | 两次收藏自动播放之间的安静间隔；从完成或中断后起算 |
| `ambient.avoidRecentCount` | 1 | 尽量避开最近播放的收藏动画；吹风不计入这份记录 |

每只桌宠的「吸附应用窗口」和「悬挂时置顶窗口」分别保存在 `windowSnapEnabled` 和 `windowPinEnabled` 中。修改默认值不会覆盖已有桌宠和恢复的伙伴。置顶只在实际挂上时生效，窗口绑定只在本次运行期间有效。

「围巾设置」中的模式和颜色随每只伙伴的存档保存。`scarfMode` 支持 `plain`（普通，默认）、`spring`（弹性）和 `timer`（柔性）。每只伙伴可同时运行一个计时，剩余时间和到点提醒不写入存档。

`scarfColor` 可选以下值。

- `auto`（默认）保留日常原色、弹性 Blue 和柔性计时渐变。`length` 只将弹性围巾改为按长度渐变。
- 固定色有 Blue `#5060EB`、Aqua `#55FFFF`、Purple `#BA47AE`、Green `#A4F85F`、Orange `#F9784D`、Yellow `#FFFF44`、Pink `#FF8A90`、Gold `#FEE502`。
- `rainbow`（炫彩）每 12 秒整条循环变色。`omega`（Omega 炫彩）让斜向色带和亮光反向流动。悬挂时，色带随围巾拉长而展开，同一种颜色最多出现两段。

固定色和两种炫彩适用于日常动作、场景动画和图鉴预览，也会覆盖拉伸和计时渐变。切换颜色保留计时进度。

读取旧存档时，若没有 `scarfColor`，先检查 `rainbowScarf` 是否开启，再沿用 `scarfElasticColor`。非弹性模式下的旧默认蓝色按 `auto` 处理。保存时只写新颜色字段。

柔性围巾的原作粉、珊瑚红、杏橙、蜂蜜黄和薄荷青依次对应 0%、12.5%、25%、50% 和 100%。按拉伸长度时，以挂点所在屏幕的工作区底边为限，拉到最后一个完整格就是 100%。移动窗口、换屏或缩放后会自动重算。按剩余比例时，100% 代表本次倒计时的总时长。快捷计时始终为 5、15 或 25 分钟，显示空间不足时保留选定时长。

「开机自启」独立于配置和存档。它只在你明确保存这项修改时更新当前 Windows 用户的启动项。换目录后可在「全局设置 → 外观与声音 → 桌面与启动」选择「改用当前路径」。

「伙伴管理 → 自动问候附近伙伴」对应每只桌宠的 `autoGreetEnabled`，默认开启。只有双方都开启时才会自动问候。关闭后仍能手动打招呼。

每次抽选使用当前形态可播放的收藏，默认避开最近播放的一项。有多个候选时等概率抽选。修改收藏后下一次抽选即生效。收藏保存在 `data/state.json`。仅新存档预设 6 段收藏，已有存档即使收藏为空也不会自动补上。

图鉴的「最近播放」保存在主存档 `data/state.json` 的 `recentAnimations`。所有伙伴共享最近 12 个成功开始的手动点播动作，按动作编号去重。自动播放的去重记录由各个伙伴独立维护。临时换帽不改变存档中的 `form`。

`events` 定义场景的形态和名称。六个基础场景在根目录的 `pet.config.json`，章节片段在 `assets/scenes/chapter1.json` 至 `chapter5.json`。第二章的「捂嘴笑」沿用动作 ID `dailyWhiteGiggle`，默认按原帧时长收尾。可在「全局设置 → 动画播放」调整末帧停顿。

### 片段与帧时长

`animations` 定义单个片段；`actions` 将片段组成一次完整表演。例如 `wave` 依次播放 `waveStart`、`waveLoop`、`waveEnd`。每个片段都能设置帧序、每帧时长、速度和循环次数。修改新片段时也会校验素材、参数和画布边界。

每段动画首次显示的停顿设置由最后一个片段的 `holdFinalFrame` 决定。片段省略该字段时，单次播放的片段保留收势，可循环的片段按原节拍结束。菜单点播和收藏自动播放共用同一份末帧设置。

普通风下，四帧待机的每帧时长为 `frameTicks[i] / gameFramesPerSecond / speed`，默认每帧 **0.267 秒**、每轮 **1.067 秒**。平台侧身待机在同一轮内播放六张原帧。风向、风力和进度由桌宠时钟统一驱动，换姿势时接着当前进度播放。

推眼镜使用原版两帧，预览帧序为 `[0,1,0]`，时长为 `[5,20,5]` ticks，播放一次后回站姿。GML 中抬手到推眼镜有 4/5 ticks 的场景示例；游戏中的后续停留由对白控制，本版选择 20 ticks 作为可调的独立预览停留时间。

摆弄耳朵使用 13 张原图，顺播后以第 0 帧衔接回站姿，共约 2.93 秒。挥手用起始三帧抬手、原版四帧循环两次，再逆序使用抬手帧放下手，共约 2.43 秒。
