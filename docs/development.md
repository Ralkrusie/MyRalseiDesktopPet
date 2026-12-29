# 从源码构建

在 Windows 上安装 .NET Framework 4.8。退出正在运行的桌宠，在项目目录打开 PowerShell，执行以下命令。

```powershell
.\build.ps1
.\Ralsei.exe
```

构建脚本使用系统的 C# 编译器，统一更新项目根目录的 `Ralsei.exe`。如果文件被占用，脚本会弹窗提示。请从桌宠或托盘菜单选择「退出桌宠程序」，再点「重试」继续更新同一文件。无人值守构建可传入 `-NoPrompt`，占用时会返回错误。运行时请将 `Ralsei.exe`、`Ralsei.exe.config`、`pet.config.json` 和 `assets` 放在同一目录。

## 制作 Windows 稳定版压缩包

构建后，在项目根目录运行 `python tools/package_windows.py`（Python 3）。脚本生成或替换 `Ralsei-DesktopPet-Windows.zip`，随包附上 `LICENSE`、`ASSETS_NOTICE.md` 和 `THIRD_PARTY_NOTICES.md`。发行包默认单桌宠、始终置顶、5 倍大小，开启窗口吸附和悬挂置顶，关闭 OBS、对应菜单和动画音效，音量预设为 100%。柔性围巾按长度渐变，默认每格 60 秒。包内不含本地存档或原始导出目录。其他参数沿用当前配置，正式发布请使用干净的源码目录。

打包时会把配置中的快捷键填入[简明说明](quickstart.txt)，生成随包的 `使用说明.txt`。详细教程和排障步骤放在[完整手册](guide.md)中。

公开发布前请先核对[素材分发权限](../ASSETS_NOTICE.md)。如增加随包分发的组件，请同步更新[第三方声明](../THIRD_PARTY_NOTICES.md)和打包清单。

## 本地自测

运行 `.\Ralsei.exe --self-test` 可检查动画时序、像素对齐、交互手势和设置。结果写入本地的 `verification/self-test.json`。

以下测试在隔离的 Windows 桌面运行，使用临时存档。`window` 覆盖悬挂、置顶和关窗落地。`scarf` 检查亮边与点击区域、回弹、倒计时、设置读写、到点演出及同窗多伙伴的独立提醒。

```powershell
.\tools\verify_movement.ps1 -Suite window
.\tools\verify_movement.ps1 -Suite scarf
.\tools\verify_movement.ps1 -Suite recovery
.\tools\verify_movement.ps1 -Suite performance
.\tools\verify_movement.ps1 -Suite gallery
.\tools\verify_movement.ps1 -Suite favorites
.\tools\verify_movement.ps1 -Suite desktop
.\tools\verify_movement.ps1 -Suite startup
.\tools\verify_movement.ps1 -Suite volume
.\tools\verify_movement.ps1 -Suite social
.\tools\verify_movement.ps1 -Suite chapters -Actions e2Victory,e2HealingPrayer,e2Lullaby,dailyWhiteGiggle,e4Nuzzle,e5NuzzleIt
```

`startup` 通过内存读写测试设置窗口，不会注册真实启动项。还可以单独验证路径变化、系统禁用、冲突及读写失败。以下命令在项目根目录执行。

```powershell
New-Item -ItemType Directory -Force verification | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /out:verification\LoginStartupCheck.exe src\LoginStartup.cs tools\LoginStartupCheck.cs
& .\verification\LoginStartupCheck.exe
```

验证伙伴菜单时，`solo` 从单只开始连续邀请，`roster` 检查桌宠和托盘入口、独立伙伴送回与编队，`capacity` 覆盖 64 只上限和重启恢复。`favorites` 检查动画查找与收藏。

```powershell
.\tools\verify_movement.ps1 -Suite solo
.\tools\verify_movement.ps1 -Suite fleet -Actions roster
.\tools\verify_movement.ps1 -Suite fleet -Actions capacity
.\tools\verify_movement.ps1 -Suite favorites
```

白羊「捂嘴笑」在 [chapter2.json](../assets/scenes/chapter2.json) 中定义，沿用 `dailyWhiteGiggle` 以保留已有收藏。`appendToMenu` 让它排在第二章末尾，编号为 `BD`，原有快捷键不变。查找窗口按菜单生成条目。如有常用别名，可在 [AnimationFinder.cs](../src/AnimationFinder.cs) 中按动作 ID 补充。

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
| 窗口悬挂 | 第五章 `spr_plat_ralsei_hanging_*` 的 `back_loop`、`back`、`torso`、`head` | 围巾结挂在画布第 7 行。头部 0 向右、1 向左。单击时头部取 2，身体和围巾取单人踩踏帧 1，0.4 秒后恢复 | 头部 `(0,0)`，身体和围巾 `(25,32)` |
| 悬挂向上看 | `spr_plat_ralsei_hanging_head` | 以右看帧 0 为底，只替换受压帧 2 的眼睛和镜框区域（左上角 12,12，宽 10、高 7）。头、身体和围巾位置不变 | `(0,0)` |
| 横向变长 | 第五章 `spr_plat_ralsei_hanging_long_1` | 第 0 到 4 帧分层组合，伸展第 1、3 段，围巾结保持固定 | `(0,0)` |
| 关窗坠落与摔趴 | 第五章 `spr_plat_ralsei_falling` / `spr_plat_ralsei_splat` | 各取第 0 帧。下落前停 2 tick，触地时播放 `snd_splat` 并摔趴 60 tick | `(25,32)` / `(23,-12)` |
| 黑羊惊讶 / 脸红 | `spr_ralsei_hat_surprised_downright` / `spr_ralseid_blush` | 各 0 | `(0,0)` |
| 风 | `spr_ralsei_idled_windl` | 0、1、2、3 | `(0,-3)` |
| 推眼镜 | `spr_ralsei_glasses_adjust` | 0、1 | `(0,-3)` |
| 摆弄耳朵 | `spr_ralsei_down_playwithears` | 0–12 | `(4,-3)` |
| 抬手／放下手 | `spr_ralsei_wave_start` | 0、1、2 | `(0,-3)` |
| 挥手循环 | `spr_ralsei_wave_down` | 0、1、2、3 | `(-2,-4)` |

横向彩蛋采用用户提供的 DRReadOnly 快照 `steam-24484059/original/export/ch05` 中的 `sprites/05688_spr_plat_ralsei_hanging_long_1/0000.png` 到 `0004.png` 及 `sounds/group_0/00033_snd_your_long.wav`。五段图的校验值保存在随图的 `metadata.json`，语音 SHA-256 为 `3ba53b9ec9a2e6d326f97abce1ebf9ce8fd622e6e2273dcd71c6203a6d7c4d7d`。运行时只读取项目内的文件。

同一快照的 `code/gml` 中，`13230_gml_Object_obj_plat_follower_Step_2.gml` 第 17–34 行按站在身上的人数选帧，`13234_gml_Object_obj_plat_follower_Draw_0.gml` 第 2–16、67–96 行依次画五层。桌宠无人踩踏时用 5688。两段绿色衣服以含透明边距的 36 像素为原宽，缩放倍率为 `0.85 × (1 + long)`。同章 8120 的三张 108×50 整图未在该绘制路径中引用。

英文语音分支见 `10616_gml_Object_obj_plat_pumpkin_Step_0.gml` 第 43–92 行。按 30 Hz 等待 20 tick，再用 12 tick 把 `long` 从 0 增至 2。`02230_gml_GlobalScript_scr_ease_out.gml` 和 `02293_gml_GlobalScript_ease_out_back.gml` 对应的曲线在第 7 tick 左右略微越过目标。空间充足时两端各伸出约 35 像素，再稳定在 32 像素。靠近屏幕边缘时向有空间的一侧展开。停留 24 tick、收回 9 tick 是桌宠的收尾设计。

关窗动作参考第五章 `obj_ralsei_hook` 与 `obj_plat_susieaxe_hbx` 的碰撞事件第 9–15 行，以及 `obj_plat_follower` 的 Create 第 594–650 行。这里对应 `ralsei_fall_down(60)`，下落和触地分别使用资源 8099 和 4440。两帧共用场景画布和贴边范围，避免落地时突然横移。第四章的 `e4Splat` 仍可单独点播。

下落时，`WindowSupport.FindLanding` 沿脚底中心检查上一帧到当前帧之间的窗口上沿，以实际可见边框和遮挡关系判定，选纵向最近的一条。站立和悬挂共用窗口位置追踪。站立时脚底对齐上沿，保留普通动作，窗口不会被额外置顶。支撑消失后重新下落，只有到达工作区底部才执行原有的固定落点逻辑。

原先的“看看书”取自书架场景中的侧身动作。该动作已从点播菜单和自动待机池移除，项目保留了历史原图和导出记录。

`assets/sprites` 存放未经修改的原始 PNG 和 `metadata.json`。`assets/exported` 保留 CLI 的历史导出清单。白羊胜利、治疗、唱歌和两段 Nuzzle 的原帧直接取自本地素材包，来源和 SHA-256 记录在 `assets/provenance.json`。运行时只需 `assets/sprites`、`assets/scenes` 和 `assets/sounds`。

常规动作按 `(6,2) - 原点 + 动作偏移` 放到 64×48 的透明画布，地面锚点为 y=45。章节场景使用 160×104 画布，原坐标系平移 (48,56)，对应脚底为 (64,101)。倒茶使用相同尺寸的画布，为桌角向脚底以下留出 8 像素，窗口偏移同时补偿，桌面落脚点保持一致。侧攀时逐帧将朝墙一侧的最外列可见像素贴齐工作区边缘，保留原图纵向起伏。悬浮和蹲坐使用各自的固定高度偏移。向左悬浮时按原图宽度逐像素水平翻转。

DELTARUNE / Ralsei 及原始游戏图像归其原权利人所有。本目录中的游戏素材来自用户本地素材包，未添加第三方绘制素材。
