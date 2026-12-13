# 从源码构建

在 Windows 上安装 .NET Framework 4.8。退出正在运行的桌宠，在项目目录打开 PowerShell，执行以下命令。

```powershell
.\build.ps1
.\Ralsei.exe
```

构建脚本使用系统的 C# 编译器，统一更新项目根目录的 `Ralsei.exe`。如果文件被占用，脚本会弹窗提示。请从桌宠或托盘菜单选择「退出桌宠程序」，再点「重试」继续更新同一文件。无人值守构建可传入 `-NoPrompt`，占用时会返回错误。运行时请将 `Ralsei.exe`、`Ralsei.exe.config`、`pet.config.json` 和 `assets` 放在同一目录。

## 制作 Windows 稳定版压缩包

构建后，在项目根目录运行 `python tools/package_windows.py`（Python 3）。脚本生成或替换 `Ralsei-DesktopPet-Windows.zip`，随包附上 `LICENSE`、`ASSETS_NOTICE.md` 和 `THIRD_PARTY_NOTICES.md`。脚本使用当前配置，只在包内关闭 OBS 和对应菜单，不带本地存档或原始导出目录。正式打包请使用发行版默认配置。

公开发布前请先核对[素材分发权限](../ASSETS_NOTICE.md)。如增加随包分发的组件，请同步更新[第三方声明](../THIRD_PARTY_NOTICES.md)和打包清单。

## 本地自测

运行 `.\Ralsei.exe --self-test` 可检查动画时序、像素对齐、交互手势和设置。结果写入本地的 `verification/self-test.json`。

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
