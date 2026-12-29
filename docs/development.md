# 从源码构建

新版使用 .NET 10 SDK、Avalonia 和 SkiaSharp。首次还原依赖需要连接 NuGet。Windows x64 下先退出正在运行的桌宠，在项目根目录打开 PowerShell，执行以下命令。

```powershell
.\build.ps1
.\Ralsei.exe
```

脚本默认更新项目根目录的 `Ralsei.exe`。新版自带运行时，启动时需要同目录的 `pet.config.json` 和 `assets`。首次启动可导入旧版数据，详见[升级与回退](cross-platform.md#升级与回退)。无人值守构建可传入 `-NoPrompt`，目标被占用时会返回错误。

脚本在替换前运行素材自检。首次更新 WinForms 程序时，原文件保留为 `Ralsei.WinForms.exe`。后续更新会将上一版存为 `Ralsei.previous.exe`。若已经为 `win-x64` 还原了单文件发布依赖，可用 `-NoRestore` 跳过还原。

在任一受支持的系统上，运行 `dotnet run --project cross/Desktop -c Release` 可直接调试新版。该命令从构建输出目录启动，与同一用户的新版共用存档。各系统的独立运行包、平台差异和校验方法见[跨平台说明](cross-platform.md)。

## 本地自测

[行为与性能实验](behavior-performance.md)记录了 Windows 新旧版对照结果和可复测的跟随基准。Windows 实验版单桌宠和多桌宠模式都默认软件渲染，兼容 `--software-renderer` 参数。加上 `--default-renderer` 可让 Avalonia 选择渲染后端。

```powershell
dotnet run --project cross/Tests -c Release
dotnet run --project cross/Tests -c Release -- --native
dotnet run --project cross/Tests -c Release -- --native --default-renderer
dotnet run --project cross/Tests -c Release -- --native-game
dotnet run --project cross/Tests -c Release -- --native-game --default-renderer
dotnet run --project cross/Tests -c Release -- --native-window
dotnet run --project cross/Tests -c Release -- --native-window --default-renderer
```

第一条执行无界面回归测试，覆盖图鉴与跨形态播放、像素、围巾手势与计时、窗沿、音量与自启、跟随与编队、设置、存档、OBS、模拟 24 小时运行和反复开关伙伴。自启检查使用临时目录和模拟的 Windows 启动项。

后六条需要 Windows 交互式桌面，会短暂显示测试窗口，分别验证软件渲染与平台自动选择。`--native` 检查批量移动后的位置、透明边距、穿透和快捷键注册。`--native-game` 用模拟的锁鼠信号和两个真实窗口检查切出、解锁、召回和恢复跟随。它不启动游戏，也不操作真实鼠标。`--native-window` 使用两个测试窗口检查悬挂置顶、移动、最小化、切换显示层级、关窗后落到下一窗沿及工作区底部。测试时请保持窗口无遮挡。

针对构建好的新版，`--self-test` 检查随程序提供的配置、动画和素材帧。`--smoke-test` 短暂打开真实窗口，检查窗口与输入接口后退出。下面的命令等待各项检查结束，退出码为 0 表示通过。

```powershell
foreach ($check in '--self-test', '--smoke-test') {
    $test = Start-Process .\Ralsei.exe -ArgumentList $check -WindowStyle Hidden -PassThru -Wait
    if ($test.ExitCode -ne 0) { throw "$check failed" }
}
```

## 旧版 WinForms

在安装了 .NET Framework 4.8 的 Windows 上，使用 `.\build.ps1 -Legacy` 单独构建 `Ralsei.Legacy.exe`。旧版 `.\Ralsei.Legacy.exe --self-test` 会在 `verification/self-test.json` 写入自测结果。

`tools/verify_movement.ps1` 使用 WinForms 反射接口，需先构建旧版。它默认读取 `Ralsei.Legacy.exe`。

## 原始像素与原点

角色动作使用对应形态的游戏原帧。程序先按原点摆放参与者、道具和布景，再以整数倍最近邻放大。片段通过 `props` 指定图层位置和原帧，`behind: true` 的图层先于主体绘制。一个图层可用 `frames` 数组随主角的帧序换帧。部分片段用 `fadeInTicks` 和 `fadeOutTicks` 在站姿和场景之间短暂过渡。

### 小事件的游戏出处与交接帧

下表的时间从桌宠事件开始计算，每秒 30 个游戏 tick。角色、道具的原点和各帧 SHA-256 可在项目中核对。[素材来源清单](../assets/provenance.json)

| 场景 | 原游戏依据 | 桌宠中的交接 |
| --- | --- | --- |
| 倒茶 | 第四章城堡茶会 `obj_room_castle_kris_susie` 的 Step 第 146–171 行。九张 `spr_tea_party_ralsei_pour` 按 0 至 8 正播。 | 第 12 tick 独立杯交给手持原帧，第 24 tick 开始倾壶，停 30 ticks。第 66 tick 杯回到原位，持壶姿势稍留后收场。 |
| 吃奶酪 | 第五章 `obj_ch5_DWCR01` 的 Step 事件，第 383–385、521–552 行。角色每两次咀嚼推动一次奶酪换帧。 | `spr_green_plate` 托住 `spr_cheese_smallening`。第 18 tick 手碰到奶酪，第 24 tick 手上的小块移近嘴边。第 60、116、172 tick 配合咀嚼，依次换到较小块、最后一块、空盘。 |
| 挂星 | 第五章片尾城堡镇 `obj_credits_ch5_castle_town` 的 Create 第 60 行和 Step 第 41–75 行。 | `spr_ralsei_decorate_tree` 八帧包含角色、树和星。一般在角色右侧展开展示，贴屏幕右边时整景向内翻转，脚底保持原位。第 29 tick 拾起，第 57 tick 起欣赏树顶的星。 |
| 摇篮曲 | 第一章 Ponman 战斗 `obj_ponman_enemy` 的 Step 第 181–184 行。 | `spr_ralseib_sing` 三帧以每帧 5 ticks 循环四次，音符随原帧出现和消失。 |
| 单足旋转 | 第五章 Aqua 战斗 `obj_aqua_enemy` 的 Step 第 714–716 行按形态选择旋转图。 | 戴帽的 `spr_ralsei_pirouette_hat` 七张原帧，每张 6 ticks，循环两次后返回待机。 |

摘帽取自第一章结尾的 `obj_kingcutscene`。短剪版取抓帽沿第 0 帧和揭帽第 2、3、4、5 帧，前四帧各停留 10 个游戏 tick，最后露脸的第 5 帧停留 20 个 tick。默认整段 2 秒，其中露脸后停顿约 0.67 秒。戴帽取自第五章衣柜的 `obj_dw_garden_ralseicupboard`。白羊抬头时，独立的原版帽子从上方摇摆落下；接触头顶后由 `spr_ralsei_hatdrop` 接手。飞行缩到 36 个 tick，靠桌边时从有空间的一侧飞入。切换全程以脚底为锚点。

| 动作 | 原始素材 | 使用帧 | 原点 |
| --- | --- | --- | --- |
| 白羊站立 | `spr_ralsei_walk_down` | 0 | `(0,-3)` |
| 黑羊站立 | `spr_ralseid` | 0 | `(0,0)` |
| 白羊向左 / 向右走 | `spr_ralsei_walk_left` / `spr_ralsei_walk_right` | 各 0–3 | `(0,-3)` |
| 黑羊向左 / 向右走 | `spr_ralseil` / `spr_ralseir` | 各 0–3 | `(0,0)` |
| 白羊抬头 / 黑羊朝上 | `spr_ralsei_look_up` / `spr_ralseiu` | 3 / 0 | `(0,-3)` / `(0,0)` |
| 白羊拖起 | `spr_ralsei_shocked_left`、`spr_ralsei_shocked_right` | 0 | `(7,-4)` |
| 白羊爬升 / 下滑 | `spr_ralsei_climb` / `spr_ralsei_slide` | 0–3 / 0–2 | `(4,-3)` / `(3,2)` |
| 白羊侧攀 | `spr_ralsei_climb_90_degrees` | 0–5 | `(4,-3)` |
| 白羊 / 黑羊停步 | `spr_plat_ralsei_halt` / `spr_plat_ralsei_halt_hat` | 各 0–2，按平台跟随逻辑每游戏 tick 推进 0.3 帧 | `(15,23)` |
| 白羊 / 黑羊跟随停稳 | `spr_plat_ralsei_idle` / `spr_ralseib_idle` | 0–5 / 0–4，向左时镜像，脚底固定 | `(10,16)` / `(4,0)` |
| 白羊 / 黑羊悬浮 | `spr_plat_ralsei_run` / `spr_plat_ralsei_run_hat` | 0–3 / 0–5，跟随时每帧 4/30 秒 | `(15,23)` |
| 黑羊惊讶 / 脸红 | `spr_ralsei_hat_surprised_downright` / `spr_ralseid_blush` | 各 0 | `(0,0)` |
| 风 | `spr_ralsei_idled_windl` | 0、1、2、3 | `(0,-3)` |
| 推眼镜 | `spr_ralsei_glasses_adjust` | 0、1 | `(0,-3)` |
| 摆弄耳朵 | `spr_ralsei_down_playwithears` | 0–12 | `(4,-3)` |
| 抬手／放下手 | `spr_ralsei_wave_start` | 0、1、2 | `(0,-3)` |
| 挥手循环 | `spr_ralsei_wave_down` | 0、1、2、3 | `(-2,-4)` |

原先的“看看书”取自书架场景中的侧身动作。该动作已从点播菜单和自动待机池移除，项目保留了历史原图和导出记录。

`assets/sprites` 存放 CLI `--original` 导出的 PNG 和完整 `metadata.json`，PNG 未修改；`assets/exported` 保留导出清单，`assets/provenance.json` 记录来源和 SHA-256。运行时从 assets/sprites、assets/scenes 和 assets/sounds 加载原帧、事件与原声音效。

常规动作按 `(6,2) - 原点 + 动作偏移` 放到 64×48 的透明画布，地面锚点为 y=45。章节场景使用 160×104 画布，原坐标系平移 (48,56)，对应脚底为 (64,101)。倒茶使用相同尺寸的画布，为桌角向脚底以下留出 8 像素，窗口偏移同时补偿，桌面落脚点保持一致。侧攀时逐帧将朝墙一侧的最外列可见像素贴齐工作区边缘，保留原图纵向起伏。悬浮和蹲坐使用各自的固定高度偏移。向左悬浮时按原图宽度逐像素水平翻转。

DELTARUNE / Ralsei 及原始游戏图像归其原权利人所有。本目录中的游戏素材来自用户本地素材包，未添加第三方绘制素材。
