using System;
using System.Collections.Generic;

namespace RalseiPet
{
    internal static class ConfigNotes
    {
        internal static Dictionary<string,string> Build()
        {
            var result = new Dictionary<string,string>();
            foreach (string line in Fields.Trim().Split('\n'))
            {
                int space = line.IndexOf(' ');
                result.Add(line.Substring(0, space), line.Substring(space + 1).Trim());
            }
            return result;
        }

        const string Fields = @"
menuHotkey 菜单快捷键|选择组合键。在鼠标所在的位置打开桌宠菜单。
fleetHotkey 切换跟随状态|单桌宠模式下开关跟随，多桌宠模式下让舰队暂时散开或重新集合。同步鼠标时，这个键也可决定解锁后是否恢复跟随。
multiplayerEnabled 多桌宠模式|在同一桌面上最多显示 64 只桌宠。右键打开「伙伴管理」即可邀请伙伴。关闭后保留伙伴和编队，下次开启时恢复。
desktopOnly 显示层级|选择「仅在桌面显示」后，应用窗口会盖住所有桌宠，并暂停窗口吸附。可从托盘切回置顶。
loginStartup 开机自启|登录 Windows 后自动启动这份桌宠。只影响当前用户。
defaultWindowSnapEnabled 新伙伴默认吸附应用窗口|新伙伴停止跟随后，拖到应用窗口上沿即可挂住。已有桌宠可在各自的右键菜单「围巾设置」中调整。
defaultWindowPinEnabled 新伙伴悬挂时默认置顶窗口|新伙伴挂上窗口后，让窗口保持在普通应用上方。已有桌宠的设置保持不变。
scarfGradient 柔性围巾变色依据|按拉伸长度时，颜色随窗沿下方的可用空间调整，拉到底才变成薄荷青。按剩余比例时，每次计时都从薄荷青开始。
scarfSecondsPerStep 每格时长|可填 0.01–300 秒，最多两位小数。下次计时生效。
obsEnabled 启用 OBS 浏览器源|在 OBS 的浏览器来源中使用 http://127.0.0.1:17645/，同步桌宠的位置、动画和透明度。
showObsMenu 在一级菜单显示 OBS 设置|在桌宠右键菜单和托盘菜单显示「OBS 采集显示器」，方便直播时切屏。
obsDisplayName 采集显示器|选择默认网址要同步的屏幕。带有 ?display= 编号的网址始终使用指定屏幕。
playSolo 自动播放收藏动画|单桌宠模式下，待机或跟随停稳后随机播放适合当前形态的收藏动画。
fleetFollowStyle 跟随方式|选择普通、弹簧或路径跟随，与右键菜单同步。
fleetClickThrough 跟随时左键穿透|跟随时，左键可以点击桌宠下方的窗口。
menuHotkeyAllModes 所有模式都可使用|开启后，普通形态和幽魂形态都可使用快捷键。关闭时仅在幽魂形态生效。
sceneSoundsEnabled 播放动画音效|播放动作自带的声音。
sceneVolumePercent 桌宠音量|控制所有伙伴的音效。0% 静音，100% 原音量。
muteGhostSounds 幽魂形态静音|进入幽魂形态时停止音效，退出后恢复声音偏好。
defaultScale 默认大小|首次启动时使用的大小。已有桌宠可在右键菜单调整大小。
opacityPercent 整体不透明度|100% 时完全可见。调低后，角色和飞帽都会变淡。
gameFramesPerSecond 游戏帧率|每秒的游戏刻数。帧时长和渐变按这个基准换算，范围为大于 0 至 240。
finalFrameHoldEnabled 允许部分动画在末帧停顿|开启后按每个动画的设置收尾。关闭后，所有动画都按原有帧时长结束。
finalFrameHoldSeconds 末帧最短停留时间|需要停顿的动画会在淡出或结束前，让最后一帧完整显示至少这么久。原本停得更久的动画会保留原时长。填 0 可按原节奏播放。
windEnabled 启用风向系统|所有桌宠共同经历同一阵风和无风时段，各只按形态和动作显示对应姿势。
windIntervalSeconds 风况变化间隔|每隔这么多秒重新抽取风向和风力。时间越长，同一次抽到的风况持续越久。
windCalmProbability 无风概率|每次抽取风况时，无风的机会占多少。0% 表示每次都有风，100% 表示总是无风。
interaction 鼠标互动与跟随|调整悬停、抚摸、穿透和各跟随方式。
hoverDelaySeconds 看向鼠标前的等待时间|指针在待机角色附近停留多久，角色才看向它。可设为 0.1–5 秒。
petCooldownSeconds 两次摸头的最短间隔|触发摸头动作后，再等 1–60 秒才能触发下一次。
dimWhileSyncFollowing 同步鼠标跟随时淡化|在「同步鼠标」下，跟随期间使用下方比例，停止跟随后恢复原有外观。只调整透明度。
followHoverOpacityPercent 淡化不透明度|同步跟随淡化、穿透时鼠标碰到桌宠、幽魂形态共用此比例。例如整体不透明度为 80%、这里为 50%，实际显示为 40%。
followHoverFadeSeconds 变淡和恢复所用时间|同步跟随和鼠标悬停共用此渐变时长。范围为 0–3 秒，填 0 会立即切换。
followHoverHoldSeconds 移开鼠标后保持多久|跟随穿透时，移开指针后继续保持较淡的外观。填 0 秒会立即开始恢复。
followPathFastCursorSpeed 暂缓停靠的鼠标速度|路径跟随时，鼠标达到这个速度就暂缓停靠。数值越小，越容易触发。单位为屏幕像素/秒，填 0 可关闭。
followPathSlowDelaySeconds 鼠标减速后再等多久|路径跟随时，鼠标低于上面设定的速度后，再等这么多秒才恢复停靠判断。
followPathHorizontalDistance 环绕鼠标的距离|数值越小，队形越紧凑。两只及以上按同心椭圆站位，各圈最多容纳 8、16、24、32 只。环距也会按角色体形调整。可填 1–200。
followPathVerticalOffset 单只成队时的悬浮高度|一只伙伴时，负数上移，正数下移。两只及以上时鼠标在独立的小椭圆的两个焦点之间切换。范围为 −200 到 200 个原图像素。
followPathBobAmplitude 上下浮动的幅度|角色从悬浮位置向上或向下最多偏移 0–100 个原图像素。填 0 可关闭浮动。
followPathBobPeriodSeconds 上下浮动一次的时间|完成一次上下起伏需要 0.1–120 秒。时间越长，起伏越慢。
followSeconds 旧版限时跟随|旧版「跟我走一会」持续的秒数。当前的「跟随鼠标」会一直跟随，直到关闭。
followHaltDelaySeconds 确认停稳前的等待时间|三种跟随方式都使用此项。角色到位后，继续停留 0–3 秒才算停稳。
followFinishIdleAnimation 队首播完收藏动画再跟随|开启后，队首会播完待机时抽到的收藏再起步。其他队员在舰队起步时收起自动动画，按「重新集合」会打断全体成员的动画。
followGap 基础跟随距离|调大后，普通跟随可以在离鼠标更远的地方停下，弹簧跟随的绳子也会变长。可填 4–100 个原图像素，会随桌宠一起放大。
followResumeMargin 重新起步的额外距离|普通跟随停稳后，调大余量能让鼠标多移动一段再起步。可填 2–200 个原图像素。
followMinSpeedMultiplier 靠近鼠标时的速度|普通跟随接近停靠点时，按基础移动速度的这个倍数前进。填大于 0 的数，且不能超过远距离追赶的倍数。
followMaxSpeedMultiplier 远距离追赶的速度上限|普通跟随时，鼠标越远，角色追得越快。最高可设为基础移动速度的 1–50 倍。
dispersalSpeedMultiplier 散开飞行速度|单桌宠和舰队共用。调整散开时飞回落点、向外飞散，以及同步鼠标时返回活动范围的速度。可设 0.1–10 倍，1 倍为原速。
followSpringHz 弹簧拉回的快慢|鼠标把绳子拉紧后，数值越大，角色越快被拉向鼠标。可设为 1–20 Hz。
followSpringDamping 松绳后的滑行|阻尼越小，松绳后滑得越远。想让角色更快停住就调大。可填 0.2–2。
followSpringMaxSpeed 弹簧跟随的速度上限|角色每秒最多移动 20–3000 个原图像素。桌宠放大后，同样的速度会走过更长的屏幕距离。
followSpringWakePixels 重新起步的鼠标位移|弹簧跟随停稳后，鼠标须移出停靠范围，且比停稳时的位置移动超过这个距离。可填 2–300 个屏幕像素。
followSpringPassSpeed 滑过鼠标所需的甩动速度|甩动达到这个速度时，角色会尝试滑到鼠标另一侧再停下。单位为屏幕像素/秒，填 0 可关闭。
landingLiftPixels 旧版落地动作高度|仅供仍引用旧落地画面的自定义动作使用。数值越大，白羊在该画面里站得越高（0–6 原图像素）。
movement 移动与漫游|设置散步范围、步态和沿屏幕边缘移动的速度。
pixelsPerSecond 基础移动速度|每秒走过的原图像素数，实际屏幕距离随显示倍数变化。
pixelsPerCycle 步态周期距离|走完一个步态循环所经过的原图像素数。
nearbyRadius 附近散步半径|从散步中心到活动边界的原图距离。
nearbyPauseMin 散步最短停留|附近散步两段移动之间的最短等待秒数。
nearbyPauseMax 散步最长停留|附近散步两段移动之间的最长等待秒数，至少等于最短停留。
edgePause 桌边漫游停留|沿屏幕边缘走完一段后停留的秒数。
hoverSpeedMultiplier 顶边悬浮速度倍率|桌边漫游沿屏幕顶边悬浮时，相对于基础移动速度的倍率。
ambient 收藏自动播放|调整已收藏动画的抽取间隔和重复限制。
playForFleetHead 跟随中的队首|队首停稳后独立抽取适合当前形态的收藏。舰队中只有队首时也使用这个开关。
playForFleetMembers 跟随中的其他队员|每只队员停稳后独立计时，舰队起步时停止自动点播的动画。
playForDispersedFleet 散开后的成员|保留在舰队名单的成员在各自待机时播放收藏。重新集合会中断正在播放的动画。
playOutsideFleet 队外桌宠|自由活动的桌宠各自待机时独立抽取收藏。
intervalSecondsMin 最短等待时间|在上方为对应身份开启自动播放后，两段收藏动画之间至少等这么久。
intervalSecondsMax 最长等待时间|从最短和最长时间之间随机选择下次播放的间隔。
avoidRecentCount 避免重复播放|有其他动画可选时，跳过最近播过的几段。可填 0–8，填 0 允许连续重复。";
    }
}
