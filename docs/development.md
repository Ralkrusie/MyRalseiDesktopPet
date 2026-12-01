# 开发与验证

关闭正在运行的桌宠，在 Windows PowerShell 中运行 `./build.ps1`。项目使用 C#、Windows Forms 和 .NET Framework 4.8。

## 开发与验收

- `src/Model.cs`：配置、原点对齐、动画时钟、点击判定。
- `src/Behavior.cs`：多阶段播放、收藏动画随机播放与避免重复、独立吹风计划。
- `src/PetWindow.cs`：透明窗口、菜单、拖动和状态记忆。
- `src/Movement.cs` 和 `src/PetMovement.cs` 实现步态、工作区边界、活动模式和固定落点。
- `src/Interaction.cs` 和 `src/PetInteraction.cs` 实现停留、抚摸、两种形态的手势回应，以及普通、弹簧和路径三种鼠标跟随方式。
- `src/Native.cs`：预乘 alpha 的 Windows 分层窗口表面。
- `build.ps1`：使用 Windows 自带 C# 编译器构建，无 NuGet 依赖；修改代码后先退出桌宠再运行。
- `tools/prepare_assets.py`：开发时重新整理 CLI 原图，需 Python + Pillow 和本地素材库；**日常运行不需要**。
- `Ralsei.exe --self-test`：执行帧时钟、像素、对齐、手势和设置回归检查，结果在 `verification/self-test.json`。
- `Ralsei.exe --trace --inspect`：验收模式。`--trace` 写帧时间日志，`--inspect` 临时显示任务栏入口，以便 Windows 自动化工具发现窗口。绘制、交互与正式模式使用同一份代码。
- `verification/acceptance.md`：本机实际交互结果与实测时序。
- `verification/v2/acceptance.md`：第二版实际交互、动作时序和调度验收。
- `verification/v2/self-test.json`：第二版自动检查结果。
- `tools/verify_movement.ps1` 用临时存档验证附近散步、四边漫游、跨屏拖放和固定落点。见[移动实测](../verification/chapter-menu/movement-revised.json)。
- `tools/verify_movement.ps1 -Suite fleet` 在独立的 Windows 桌面上检查逐只加入舰队、移出队尾、舰队解散、跟随队形和重启恢复。见[舰队实测](../verification/fleet/fleet.json)。
- `tools/verify_movement.ps1 -Suite interaction` 在实际窗口中验证拖动反向、松手直接站定、浅角度跟随、停步帧序和持续跟随开关。见[互动实测](../verification/chapter-menu/interaction-revised.json)。

- 新增十段小动作的实测和本次正式制品见[小场景验收](../verification/little/acceptance.md)。前批场景的分镜、自动触发和首批五个常用事件分别见[章节窗口验收](../verification/chapters/acceptance.md)、[场景调度验收](../verification/schedule/acceptance.md)和[第五版初版记录](../verification/v5/acceptance.md)。

Windows API 参考：[UpdateLayeredWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-updatelayeredwindow)、[Layered Windows](https://learn.microsoft.com/en-us/windows/win32/winmsg/window-features#layered-windows)。

历次场景复核见[第二轮](../verification/second-review/acceptance.md)、[第三轮](../verification/third-review/acceptance.md)和[第四轮](../verification/fourth-review/acceptance.md)。

## 原始像素与原点

角色动作使用对应形态的游戏原帧。程序先按原点摆放参与者、道具和布景，再以整数倍最近邻放大。片段通过 `props` 指定图层位置和原帧，`behind: true` 的图层先于主体绘制。一个图层可用 `frames` 数组随主角的帧序换帧。部分片段用 `fadeInTicks` 和 `fadeOutTicks` 在站姿和场景之间短暂过渡。

### 小事件的游戏出处与交接帧

下表的时间从桌宠事件开始计算，每秒 30 个游戏 tick。角色、道具的原点和各帧 SHA-256 可在项目中核对。[素材来源清单](../assets/provenance.json)

| 场景 | 原游戏依据 | 桌宠中的交接 |
| --- | --- | --- |
| 倒茶 | 第四章城堡茶会 `obj_room_castle_kris_susie` 的 Step 第 146–171 行。九张 `spr_tea_party_ralsei_pour` 按 0 至 8 正播。 | 第 12 tick 独立杯交给手持原帧，第 24 tick 开始倾壶，停 30 ticks。第 66 tick 杯回到原位，持壶姿势稍留后收场。 |
| 吃奶酪 | 第五章 `obj_ch5_DWCR01` 的 Step 事件，第 383–385、521–552 行。角色每两次咀嚼推动一次奶酪换帧。 | `spr_green_plate` 托住 `spr_cheese_smallening`。第 18 tick 手碰到奶酪，第 24 tick 手上的小块移近嘴边。第 60、116、172 tick 配合咀嚼，依次换到较小块、最后一块、空盘。[奶酪分镜](../verification/review/frames-2.png) |
| 挂星 | 第五章片尾城堡镇 `obj_credits_ch5_castle_town` 的 Create 第 60 行和 Step 第 41–75 行。 | `spr_ralsei_decorate_tree` 八帧包含角色、树和星。一般在角色右侧展开展示，贴屏幕右边时整景向内翻转，脚底保持原位。第 29 tick 拾起，第 57 tick 起欣赏树顶的星。[挂星分镜](../verification/v5/treeStar-frames.png) |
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

`assets/sprites` 存放 CLI `--original` 导出的 PNG 和完整 `metadata.json`，PNG 未修改；`assets/exported` 保留导出清单，`assets/provenance.json` 记录来源和 SHA-256。运行时从 assets/sprites、assets/scenes 和 assets/sounds 加载原帧、事件与原声音效。现有 Mini 项目没有被修改。

常规动作按 `(6,2) - 原点 + 动作偏移` 放到 64×48 的透明画布，地面锚点为 y=45。章节场景使用 160×104 画布，原坐标系平移 (48,56)，对应脚底为 (64,101)。倒茶使用相同尺寸的画布，为桌角向脚底以下留出 8 像素，窗口偏移同时补偿，桌面落脚点保持一致。侧攀时逐帧将朝墙一侧的最外列可见像素贴齐工作区边缘，保留原图纵向起伏。悬浮和蹲坐使用各自的固定高度偏移。向左悬浮时按原图宽度逐像素水平翻转。

DELTARUNE / Ralsei 及原始游戏图像归其原权利人所有。本目录中的游戏素材来自用户本地素材包，未添加第三方绘制素材。
