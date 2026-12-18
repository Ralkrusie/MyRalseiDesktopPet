# Ralsei 桌宠场景图鉴

桌宠右键菜单按 `I` 进入「场景动画」，再按编号点播。例如 `B6` 表示第二章的「换下管家服」。菜单也收录三个白羊动作，`B9` 挥挥手、`CD` 推眼镜、`D0` 摆弄耳朵。右键动画名称可加入「收藏动画」，双击角色可切换形态。

五章共 68 项。不知道编号时，打开右键菜单按 `I → S`，试试搜「捂嘴笑」「黑羊 摇篮曲」或「蹭鼻子」。

## 第一章

| 编号 | 事件 | 形态 | 秒 | 原作镜头与桌宠演出 |
| --- | --- | --- | --- | --- |
| `A1` | 坐下 | 黑羊 | 2.57 | chapter1/gml_Object_obj_elevatorcontroller_Step_0.gml:456–505、640–663。电梯上行时黑羊从正面坐下，固定在 sit 第 2 帧；抵达后按 -0.25 收起坐姿，再换正面原图。节选黑羊镜头，缩短电梯里的对白。 |
| `A2` | 战斗胜利 | 黑羊 | 2.57 | chapter1/gml_Object_obj_heroparent_Create_0.gml:125–139、gml_Object_obj_heroparent_Draw_0.gml:170–186。胜利状态从第 0 帧起以 0.334 帧/tick 播完戴帽 victory 全部 17 帧，随后改用右向站姿。桌宠取每张 3 ticks，沿同一原点展示尾段轻微起伏。 |
| `A3` | 被Kris拥抱 | 黑羊 | 3.68 | chapter1/gml_Object_obj_dummyenemy_Step_0.gml:879–997。选拥抱 Ralsei 时 Kris 从左侧靠近，目标相对黑羊原点为 (-24,+10) 个游戏像素；原游戏将图放大两倍。黑羊转左脸红，Kris 以 0.25 张/tick 伸手、停留、以 -0.25 松手，再返回。桌宠截短行程并保留 15 ticks 的接近和退回。 |
| `A4` | 行深礼 | 黑羊 | 2.90 | chapter1/gml_Object_obj_checkers_enemy_Step_0.gml:455–547、gml_Object_obj_checkers_enemy_Draw_0.gml:37–48。二人同时俯身，戴冠棋子随后以 0.5 帧/tick 回礼；对话结束后一齐恢复。此处同框取三人，压紧战斗站位并保留首轮回礼。 桌宠保留两次棋子回礼。 第一次回礼末帧停 4 tick，第二次保留 12 tick。 |
| `A5` | 治疗祷言 | 黑羊 | 2.55 | chapter1/gml_Object_obj_heroparent_Create_0.gml:125–139、gml_Object_obj_heroparent_Draw_0.gml:14–18、37–43、101–121，gml_Object_obj_heroparent_Alarm_4.gml:1–7、gml_GlobalScript_scr_spell.gml:36–64。使用第一章戴帽的 spellready，按每帧五拍蓄力两轮，随即出手。出手图每两拍推进一张，第 15 拍闹钟执行咒语、清除施法状态，所以取 0–7 帧，随后恢复战斗待机。脚边光环、抬手时的金色小星均在角色原帧上；节选施术者一侧，受术对象在画外。 |
| `A6` | 摇篮曲 | 黑羊 | 2.78 | 对 Ponman 唱摇篮曲。三张原帧带着口形和粉色音符，每张 5 ticks，桌宠取四轮，开头和末尾各留一小段无音符的姿势。 |

## 第二章

| 编号 | 事件 | 形态 | 秒 | 原作镜头与桌宠演出 |
| --- | --- | --- | --- | --- |
| `B1` | 吃棉花糖 | 白羊 | 2.67 | chapter2/gml_Object_obj_ch2_susie_ralsei_fun_Create_0.gml:1–13。两人在游乐场各自举着棉花糖聊天，原脚本给予两张交谈帧与 Susie 四张帧相同的 0.1 速度。两人落点差 (75,-15) 游戏像素，转为原图 (38,-8)。取两轮四拍，留足看清嘴和手的时间。 |
| `B2` | 要回眼镜 | 白羊 | 3.87 | chapter2/gml_Object_obj_ch2_sceneex1_Create_0.gml:12–22、gml_Object_obj_ch2_sceneex1_Step_0.gml:131–183。Susie 戴着 Ralsei 的眼镜模仿他，两人分别用第一组同步姿势；Ralsei 向旁边挪了 (8,-3) 游戏像素，按 10 ticks 一格收手。Susie 收敛表情后，两人依照原脚本切回正常侧身，眼镜已物归原主。对白压成停顿。 |
| `B3` | 收到礼物盒 | 白羊 | 4.40 | chapter2/gml_Object_obj_ch2_city07_Step_0.gml:322–360。Kris 把游乐场的蓝盒给他，Ralsei 正面脸红、转向右侧，再背过身。礼盒先跳高 14 再落下 50 游戏像素进入物品，使 Ralsei 恢复正面。保留原盒与原来 3/8 ticks 的上下两段，在桌宠中节选接礼后的镜头。 将整条礼盒轨迹右移 3 个原图像素，使停留时盒心对准白羊。 |
| `B4` | 投球 | 白羊 | 2.13 | chapter2/gml_Object_obj_ch2_city07_Step_0.gml:369–398。想为 Kris 赢奖品时，Ralsei 背身举球、回身投出，脚本用独立棒球从 (1467,244) 飞到 (1388,165)，5 ticks 后隐藏。依照原脚本，第 10 tick 切到离手画面，球飞向左上方，持续五拍；把第 2 张持球帧缩短两拍以接上独立球，节选投球手镜头。 |
| `B5` | 三人合体 | 白羊 | 4.57 | chapter2/gml_Object_obj_ch2_scene10_Step_0.gml:606–616、650–686。截取三人展示姿势至落地的同一场戏。Ralsei 变成凳子，Susie 与 Kris 合体正面收手、抬臂，转背后跳到凳子上；落地一刻 Ralsei 切为 splat。按两个角色物件的原点与房间位置差 / 2 重建，同一机位简化跳跃轨迹，对话段缩短。 对齐合体、抓握、举臂与压扁四个动作，依次播放原作的装备、抓握、闪光和落地声。 |
| `B6` | 换下管家服 | 白羊 | 1.57 | 第二章 obj_ch2_scene20_Step_0 第 452–485 行。Susie 催他脱下制服后，转 16 tick，响铃，换回常服摆姿势。截取 Ralsei 的镜头。 |
| `B7` | 进入战斗 | 白羊 | 1.77 | 第二章 obj_ch2_scene25_Step_0 第 230–245 行。11 张入场帧每帧停 3 tick，随后接原速战斗待机。 |
| `B8` | 旋转茶杯 | 白羊 | 2.90 | 第二章 obj_teacup_Step_0 的四个杯柄方向按角度切换。桌面版固定杯心，按原节拍自转三圈。 |
| `B0` | 旋转Pose | 白羊 | 1.50 | 第五章温泉 Onsen Step 第 850–873 行：每 3 tick 转一个朝向，最后静音摆 Pose。截取 Ralsei 的单人镜头。 |
| `BA` | 战斗胜利 | 白羊 | 2.87 | 从战斗待机接入 21 张胜利原帧。每张 3 ticks，转身时逐步对齐脚底，最后的侧身站姿停留 18 ticks。 |
| `BB` | 治疗祷言 | 白羊 | 2.47 | 用 4 张蓄力原帧循环两次，接着每 2 ticks 播放一张施法原帧，共 11 张，再回到战斗待机。 |
| `BC` | 摇篮曲（唱歌） | 白羊 | 2.77 | 采用第五章的起唱姿势和 3 张清唱口型，唱四轮后收声。只播动作，无音频。 |
| `BD` | 捂嘴笑 | 白羊 | 1.40 | 白羊捂住嘴，连笑三下。桌宠交替播放 `spr_ralsei_laugh` 的两张原帧，最后回到第 0 帧，静音收尾。 |

## 第三章

| 编号 | 事件 | 形态 | 秒 | 原作镜头与桌宠演出 |
| --- | --- | --- | --- | --- |
| `C1` | 打电动 | 白羊 | 4.00 | chapter3/gml_Object_obj_room_green_room_Create_0.gml:50–55、464–465。左沙发、白羊、苏西的世界坐标分别为 (400,240)、(530,240)、(582,236)。白羊 1 帧起每 20 tick 换手、苏西 0 帧起每 30 tick 换手。完整放下沙发，沙发底部贴地，保留双方的原始间距。 |
| `C2` | Susie搭肩 | 白羊 | 2.47 | chapter3/gml_Object_obj_ch3_PTB01_Step_0.gml:254–255、398–426。苏西站在 (1264,206)，手搭在 (1226,210) 的白羊肩上，白羊先低头再向右回应。保留游戏中两人的相对原点与前后遮挡，以两次短停代替对白等待。 |
| `C3` | 料理频道 | 白羊 | 2.67 | chapter3/gml_Object_obj_chefs_init_Create_0.gml:3–7、gml_Object_obj_chefs_ralsei_Create_0.gml:1–5 和 gml_Object_obj_victory_chef_Step_0.gml:50–55。料理小游戏中的 Ralsei 厨师在右侧持锅抬腿；此处截取厨师自己的两轮四帧，使用素材元数据的 3 帧/秒。 |
| `C4` | 演出结束 | 白羊 | 2.15 | 第三章 obj_ch3_GSB02_Step_0 第 314 行的摇滚收势。只取准备和摆好姿势的前 2.15 秒。 |
| `C5` | 跳舞 | 白羊 | 3.20 | chapter3/gml_Object_obj_shadowman_enemy_Step_0.gml:796–814。Ralsei 使用专属跳舞行动时以 image_speed=0.25 循环八张原图，影人切为吹萨克斯的姿态。桌面取白羊一人的三个舞步循环。 |
| `C6` | 主唱长音 | 白羊 | 2.28 | chapter3/gml_GlobalScript_scr_rhythmgame_init.gml:48–54、gml_Object_obj_rhythmgame_chart_Step_0.gml:155–165、207–216。节奏游戏的主唱以闭口待命，长按音符时切为开口唱，到音符结尾闭口。桌面选一个约一秒的长音，无音频。 |
| `C7` | 和饮水机聊天 | 白羊 | 3.00 | chapter3/gml_Object_obj_watercooler_enemy_Step_0.gml:248–282 及同对象 Create 第 5 行。三人同时端杯围在饮水机旁聊天。保留脚本坐标 (x−70,y−50)、(x−130,y)、(x−80,y+50) 与两倍游戏显示的原始间距。原场景用单帧等对白，这里停留 3 秒。 |
| `C8` | 换频道 | 白羊 | 3.87 | chapter3/gml_Object_obj_lightemup_controller_Create_0.gml:43–57 和 Step 第 55–101 行。频道从 1 起按 1、2、3、4、0、1 回绕，每次同时切换三人服装。站位按世界坐标除以二，新造型各留约 2/3 秒，省略弹幕和瞄准操作。 |
| `C9` | 西部剧 | 白羊 | 2.47 | chapter3/gml_Object_obj_shootout_controller_Create_0.gml:82–88、Step 第 484–490、560–579、585–591、612–645 行。白羊化马，Kris 和苏西各自坐在对应的鞍位。截取地面跑、轻点起跳、落地继续跑；用游戏的重力和分层骑手坐标，地面时按马的步态分别上下起伏。取可举手但未发射的 Kris 姿势。 |
| `C0` | 合影 | 白羊 | 2.17 | chapter3/gml_Object_obj_shutta_photo_controller_Other_11.gml:67–81、185–227。截取 Shuttah 拍照行动的 final_pose 和 capture 两态。白羊的 funnyface 在同一拍连续赋值 0、1，实际显示第 1 帧；拍下时切为 funnyface2。苏西和 Kris 画在同一张原图里，同时从第 1 帧换到第 2 帧。两组演员相差 (−48,−3) 原图像素，按游戏前后层摆放。将等待玩家按快门和对照片的停留缩成 25、40 ticks。 |
| `CA` | 提裙礼 | 白羊 | 2.50 | 第三章 obj_ch3_GSA02_Step_0 第 262–270 行。掌声中每 5 tick 换一帧，第四帧停满 60 tick 后恢复正面站姿。 |
| `CB` | Pose | 白羊 | 1.90 | chapter3/gml_Object_obj_dw_ch3_curtainroomnpc_Step_0.gml:455–550。摄影师说「Everyone pose!」，三人站定的原作坐标为 Ralsei (2284,213)、Kris (2352,222)、Susie (2402,209)。取站定后的短镜头，摆好姿势后静音定格。 |
| `CC` | 和 Kris 拉绳操纵 Susie | 白羊 | 3.08 | 第三章教程 Draw 第 354–413、696 行。Susie 从左端反摆到右端，再回弹停稳；头顶枣红线的上端滞后一拍。组合图 0/2/3/4 帧分别表现左拉、居中和向右发力，右倾取自 obj_susiezilla_krisandralsei_Draw_0。 |

## 第四章

| 编号 | 事件 | 形态 | 秒 | 原作镜头与桌宠演出 |
| --- | --- | --- | --- | --- |
| `D1` | 被Susie拉起 | 白羊 | 2.53 | chapter4/gml_Object_obj_ch4_DCB02_Step_0.gml 512–532。双人图先停在两人蹲下拉手的第 0 帧，苏西说他们要一起行动后，20 tick 推进至第 7 帧。桌面节选压短对白停留，保留松手前的停顿。 |
| `D2` | Susie揉揉头 | 白羊 | 2.40 | chapter4/gml_Object_obj_ch4_DCB02_Step_0.gml 541–566。苏西挨过去，双人原图在第 0 帧静止 12 tick，以 0.2 帧/tick 揉头，紧接着换遮脸的双人原图。保留两段动作，压短对白循环。 |
| `D3` | 拥抱Kris和Susie | 白羊 | 1.93 | chapter4/gml_Object_obj_ch4_PDC06_Step_0.gml 40–73 和 Create_0 15–17。相聚时原作将三位演员换为群像，前进 12 个游戏像素，然后组合克里斯和苏西、Ralsei 身体和前景头部。三人拥抱的两个局部图同步每 4 tick 换一帧。以两轮蹭脸代替对白等待。 |
| `D4` | 尝蛋糕 | 白羊 | 3.27 | chapter4/gml_Object_obj_room_castle_kris_susie_Create_0.gml 20–50，Step_0 356、514、533–562。桌椅及蛋糕切片沿用游戏中的相对位置。手抬起的第 1 帧独立切片换到吃过的状态；随后咽下、惊讶、微笑。省略同桌朋友与对白。 |
| `D5` | 接过茶 | 白羊 | 8.10 | chapter4/gml_Object_obj_dw_church_waterfalltearoom_Create_0.gml 101–145，Step_0 283–291、306–310、560–658。Gerson 在桌后俯身，原图第 4 帧拿杯、第 6 帧停 30 tick 倒茶，第 10 帧把杯子放回桌上并推近。Ralsei 随后伸手拿杯，啜茶两次；老师抬眼、低头。桌椅按房间坐标合成，桌宠近景用第 9 帧的杯缘定位交接，杯子沿游戏方向左移 3、下移 5 个原图像素。省略旁座、等待对白和转黑。 |
| `D6` | 胡子 | 白羊 | 3.00 | chapter4/gml_Object_obj_pippins_enemy_Step_0.gml 288–310、gml_Object_obj_pippins_marker_Create_0.gml 1–3、Step_0 10–32，gml_Object_obj_heroparent_Create_0.gml 152、Step_0 43–49。苏西在 Pippins 战斗的重复作弊分支给白羊画胡子。首 30 ticks 为干净的战斗待机，随后原游戏的记号笔图层在角色同一原点以 0.1 帧/tick 画完四帧，停在第 3 帧。主体待机每 5 ticks 换帧；保留完成态 30 ticks，节选一次涂画。 |
| `D7` | splat | 白羊 | 1.50 | chapter4/gml_Object_obj_ch4_DCA05_Step_0.gml 234–252 同步播放 snd_splat、切换摔趴贴图并 c_shakeobj；obj_shakeobj_Step_0 每 tick 水平交替衰减。截取前 45 tick，仅使用原作这一张贴图。 |
| `D8` | 我也喜翻你 | 白羊 | 3.33 | chapter4/gml_Object_obj_ch4_PDC06_Step_0.gml:182–218。Ralsei 扑到 Susie 身上，4 拍后撞上，9 拍后停住；对白压成短暂停顿。Susie 以 0.2 帧/拍与他推搡，随后切换推开与摔趴的两张独立原帧。落点按两角色原位置差设置，以每拍 -12 游戏像素和摩擦 1 向左滑出。 |
| `D9` | 倒茶 | 白羊 | 3.40 | 第四章倒茶。杯子下方保留原茶桌右上角的 33×17 像素；第 2 帧拿起杯子，第 7 帧放回。 |
| `DA` | 单足旋转 | 白羊 | 2.80 | 第五章 Aqua 战 obj_aqua_enemy_Step_0 第 707–716 行。白羊以每 6 tick 一帧单足旋转，两圈后收势。 |
| `DB` | Nuzzle | 白羊 | 1.00 | 第四章 obj_mizzle_enemy_Step_0 第 400–445 行。只展示白羊侧身闭眼蹭鼻子的动作，按战斗中的节奏播放 spr_ralsei_nuzzle3 的全部 10 帧，每帧 3 tick。 |

## 第五章

| 编号 | 事件 | 形态 | 秒 | 原作镜头与桌宠演出 |
| --- | --- | --- | --- | --- |
| `E1` | 拥抱Green | 白羊 | 0.77 | chapter5/gml_Object_obj_ch5_DWCR01_Step_0.gml 641–656。Ralsei 转向 Green 后，独立演员隐去，换一张同时含双方的原图。0.25 帧/tick 到第 2 帧停住 15 tick；截取近景。 |
| `E2` | 明白了吗，小公主？ | 白羊 | 2.37 | chapter5/gml_Object_obj_dw_fcastle_right_endingscene_Step_0.gml 562–585。独立 Flowery 隐去，点鼻子的四帧合成原图接手；第 0 帧停 35 tick，其后两个动作各 4 tick，最后一帧留到对白结束。 第 35 tick 触鼻时播放原木琴音。 |
| `E3` | 放下蛋糕 | 白羊 | 2.70 | chapter5/gml_Object_obj_credits_ch5_castle_rooms_susie_Step_0.gml 35–52。转向左边端着蛋糕停 15 tick，30 tick 俯身放下。第 6 帧是独立蛋糕，留在同一个原点。人物再转为向左的站姿并微笑。 |
| `E4` | 跳下床 | 黑羊 | 4.47 | chapter5/gml_Object_obj_room_garden_hospital_intro_Step_0.gml 15–16、34–60、81–85、100–123。选 flag 307 为 1 的玩偶分支，场景中黑羊睁眼，然后卷成球跳下花床、蹲落再站起。床和人物的世界坐标按原版两倍比例换算；24 tick 跳跃按原速度、重力每两 tick 采样一次，只截短苏醒前等待。 |
| `E5` | 拍手鼓掌 | 白羊 | 2.00 | chapter5/gml_Object_obj_dw_fcastle_cafe_Other_13.gml 2842–2854。Green 挥手完毕，苏西与 Ralsei 同时鼓掌。本段单取 Ralsei 正面的三帧，0.4 帧/tick，正好 60 tick 后结束。 |
| `E6` | 举起印象派画作 | 白羊 | 2.00 | chapter5/gml_Object_obj_netskie_enemy_Step_0.gml 481–530、552–560。Netskie 战斗随机抽取两种展示之一，且按当前形态选戴帽或无帽原图。此项单独预览绘画分支。举起展品的姿势是单张原帧；对白等待压缩为 60 tick。 |
| `E7` | 举起印痕化石 | 白羊 | 2.00 | chapter5/gml_Object_obj_netskie_enemy_Step_0.gml 481–530、552–560。Netskie 战斗随机抽取两种展示之一，且按当前形态选戴帽或无帽原图。此项单独预览化石分支。举起展品的姿势是单张原帧；对白等待压缩为 60 tick。 |
| `E8` | 举起印象派画作 | 黑羊 | 2.00 | chapter5/gml_Object_obj_netskie_enemy_Step_0.gml 481–530、552–560。Netskie 战斗随机抽取两种展示之一，且按当前形态选戴帽或无帽原图。此项单独预览绘画分支。举起展品的姿势是单张原帧；对白等待压缩为 60 tick。 |
| `E9` | 举起印痕化石 | 黑羊 | 2.00 | chapter5/gml_Object_obj_netskie_enemy_Step_0.gml 481–530、552–560。Netskie 战斗随机抽取两种展示之一，且按当前形态选戴帽或无帽原图。此项单独预览化石分支。举起展品的姿势是单张原帧；对白等待压缩为 60 tick。 |
| `E0` | 果汁 | 白羊 | 3.67 | chapter5/gml_Object_obj_dw_fcastle_cafe_Other_13.gml:4893–4903、4924–4945、4960–4964。咖啡馆里，白羊端着果汁走入镜头 30 ticks，按 0.2 帧/tick 播放四张步态，停在第 0 帧；和 Kris 说话时切到微笑的持杯原图，再恢复普通表情。杯子从始至终画在手里。桌宠跟拍并缩短横向距离与对白。 |
| `EA` | 洗香香 | 白羊 | 6.33 | chapter5/gml_Object_obj_ch5_DWC_Onsen_Step_0.gml:805–810、822–846，obj_actor_Step_0:1–37。泡完温泉，白羊顶着毛巾朝左站着，走近伙伴 40 ticks；转向右边等了 20 ticks，听到苏西提醒毛巾后抬眼（脚本数字 387 对应 spr_ralsei_towel_r_lookup）。节选白羊近景，缩短横向行程和对白。 接温泉 obj_ch5_DWC_Onsen_Step_0 第 844–903 行：取下浴巾、四向转身、响铃摆姿势，汉化补丁的“洗香香！” 先停 10 tick，再上浮渐隐。 字层按游戏中角色与文字的倍率折半，使用 27×7 像素的清晰点阵。 |
| `EB` | 可爱男孩 | 白羊 | 4.03 | chapter5/gml_Object_obj_lovelyboy_Step_0.gml 1–68、gml_Object_obj_pink_enemy_Step_0.gml 2596–2641、2685–2716、2886–2902。首次施放时滚鼓、两束灯合拢，第 25 tick 玩偶出现并播放 snd_audience_aww；每 7 tick 生成粉心，持续上浮约 20 tick。解除时原声 snd_wing，两次各 26 颗原帧白烟。桌宠将对话停留定为玩偶展示 74 tick；粒子位置固定，按桌面画布收拢。 heroparent_Draw_0 以 2 倍画常规角色，玩偶用 1 倍。桌宠按这一比例取样玩偶、爱心和白烟，灯束沿用 2 倍素材的相对尺寸。 |
| `EC` | 扶起Seth | 白羊 | 2.30 | 第五章 obj_dw_cliff_seth_miniboss_Step_0 1127–1165。CLI 资源号 3223 对应双人合图。桌宠静音播放，35 tick 后两人站定，5 tick 后 Seth 脸红道谢。节选近景并压缩对白停留。 |
| `ED` | 挖沙 | 白羊 | 6.97 | 第五章 obj_dw_fcastle_sandtrap_Other_12 389–405、517–600。Susie 和 Ralsei 在沙坑两侧先挖，随后 Yellow 走到后方加入，三人以 0.25 帧/tick 挖 90 tick，再停住，Susie 抬头眨眼。CUT3 三人挖掘标记分别为 (1860,1754)、(1982,1758)、(1916,1666)，按房间的 2 倍像素倍率换算。桌面截短 Yellow 的入场与对白。 按同脚本 899–941 行还原三人的挖沙声，收手后在两次眨眼帧播放木琴音。 |
| `EE` | 公主 | 白羊 | 2.50 | 第五章 obj_dw_castle_church_climb_Other_19 689–732，scr_animate_time 16–29。滚鼓响时九帧按 1/3 帧/tick 转身，最后一帧停 3 tick 再比耶。魔法声与星光同时出现，星光向左上方飞 30 tick，逐渐染粉、淡出。对白只保留定格。 |
| `EF` | 律师装 | 白羊 | 1.83 | 第五章 obj_yellow_enemy_Step_0 189–203。庭审开始时三人换装，桌宠截取 Ralsei 戴高帽向前指的原版单帧。 |
| `EG` | 蓝色律师装 | 黑羊 | 1.83 | 第五章 CLI 原帧 spr_ralsei_lawyer_dark（7905），与律师装同姿势的蓝色变体。当前导出的 GML 未定位到这一变体的直接调用，作为单帧服装预览。 |
| `EH` | 灵媒装 | 白羊 | 1.83 | 第五章 obj_blue_enemy_Step_0 第 476–491 行。庭审可随机出现「Ralsei使用了千里眼！」或绘制法庭速写，两句都用 spr_ralsei_lawyer_psychic。这套服装名是据该资源名起的桌宠展示名。 |
| `EI` | 吃奶酪 | 白羊 | 6.70 | 第五章 Green 的餐桌。Susie 与 Ralsei 同吃，Susie 的前臂与身体逐帧同步，奶酪按两口一档缩小。 |
| `EJ` | 装饰小树 | 白羊 | 3.00 | 八张片尾原图里同时画着角色、树和星。蹲下拾星、举过头、挂到树梢，最后留出看星星的时间。 |
| `EK` | 单足旋转 | 黑羊 | 2.80 | Aqua 战斗选用戴帽版旋转，七张原帧各 6 ticks。桌宠取连续两轮。 |
| `EL` | Nuzzle it | 白羊 | 2.00 | 第五章 obj_room_castle_susie_Step_0 第 280–328 行。Kris 和白羊从两侧蹲下，一起蹭 Susie 玩偶。两人同步播放 4 帧，每帧 5 tick，循环三轮。 |
