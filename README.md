# Ralsei 桌宠

Ralsei 可以跟着鼠标跑、在桌边散步，或者停下来给你倒杯茶。桌宠使用原作贴图，支持三种跟随方式、五章共 62 段可点播和收藏的动画，最多可同时显示 64 只。[场景图鉴](SCENES.md)

**[新版 Windows、macOS 与 Linux 使用说明](docs/cross-platform.md)** · [从源码构建](docs/development.md)

**[下载跨平台预发布版 v2.0.0-rc.1](https://github.com/Ralkrusie/MyRalseiDesktopPet/releases/tag/v2.0.0-rc.1)**，按系统和处理器选择程序包，完整解压到独立目录。Windows 已通过桌面测试，macOS 和 Linux 仍待实机验证。Mac 包未经签名和公证。

日常使用可继续下载 **[Windows 稳定版 v1.2.0](https://github.com/Ralkrusie/MyRalseiDesktopPet/releases/download/v1.2.0/Ralsei-DesktopPet-Windows.zip)**。稳定版采用 WinForms，菜单和存档位置与下文有区别。

右键点角色打开菜单。点第一项「什么也不做」或按 `Esc` 可以直接收起菜单。若已启用穿透或幽魂，可从托盘或菜单栏选择「退出幽魂」。将指针停在任一屏幕左上角 1 秒可以停止跟随并退出幽魂。

## 跟随鼠标

Windows、macOS 和 Linux X11 下，打开「跟随设置」即可预选跟随方式。切换方式不会改变跟随开关。单宠模式下用右键菜单里的「开始跟随鼠标」或「开启鼠标同步」启动。Wayland 需要 XWayland，暂时关闭全局跟随和点击穿透。

- **普通跟随**　鼠标挪一点，他会在原地等你。走远了，他才迈步追上来。
- **弹簧跟随**　试试把鼠标快速一甩，他可能一头冲过光标，再晃回来。
- **路径跟随**　他会浮在光标旁边。往右移，他就跟在左侧，换个方向，他也会换边。

**在 Windows 上玩游戏**，先选「活动与落点 → 桌边漫游」，再选「跟随设置 → 同步鼠标」。检测到游戏锁定鼠标时，Ralsei 会回到桌边漫游。指针恢复自由后，他会回来跟随。也可以选「持续跟随」，在「全局设置 → 快捷键」查看或更改菜单和跟随快捷键。

**邀请伙伴**，在「全局设置 → 外观与声音」开启「多人模式」并保存。选「伙伴管理 → 邀请伙伴」让伙伴独立活动。要编队跟随，先选「舰队管理 → 以这只为队首」，再用「添加队员」邀请伙伴。

## 在 OBS 里同步桌宠

在「全局设置 → OBS 浏览器源」打开「启用 OBS 浏览器源」，选择采集显示器，点「保存并应用」。分发包默认关闭浏览器源。只想临时开启时，可在启动命令后加 `--obs`，例如 `.\Ralsei.exe --obs`。

在 OBS 添加「浏览器」来源，关闭「本地文件」，网址填 `http://127.0.0.1:17645/`。将宽高设成 OBS 基础画布的宽高，再把该来源放到游戏上方，覆盖整个画布。隐藏之前用于桌宠的「窗口采集」，避免出现两只。

在全局设置中勾选「在一级菜单显示 OBS 设置」后，右键桌宠，选「OBS 浏览器源」即可切换采集屏幕。默认网址会同步选定屏幕上的所有桌宠。要让不同 OBS 来源分别固定到不同屏幕，可以在各自的网址末尾加 `?display=1` 或 `?display=2`，数字以桌宠菜单里的显示器编号为准。

OBS 会同步跟随轨迹、动画和透明度。若先打开了 OBS，再启动桌宠后画面仍为空，点浏览器来源属性里的「刷新当前页面缓存」。

[直播与视频创作许可](#许可证与素材) · [使用手册](docs/guide.md) · [配置参数](docs/configuration.md) · [从源码构建](docs/development.md)

## 许可证与素材

本项目的原创代码采用 [PolyForm Noncommercial License 1.0.0](LICENSE)。你可以出于非商业目的使用、修改和分享代码。分发代码或程序时，即使只分发一部分，也须附上许可全文或[官方链接](https://polyformproject.org/licenses/noncommercial/1.0.0)，并保留以 `Required Notice:` 开头的声明。

**直播与视频创作**　根据[额外许可](LICENSE)，个人创作者可以在自己的直播、录播和视频中展示桌宠并发布这些内容，即使有平台广告、打赏或订阅收入。这项许可不包括出售软件原版或修改版，也不包括将其随付费产品分发。

这是非官方同人项目。两项许可都只覆盖原创代码。使用 Ralsei 等角色、`assets/` 目录或嵌入程序的原作素材时，请另行确认相应权利。详见[素材权利声明](ASSETS_NOTICE.md)和[第三方软件声明](THIRD_PARTY_NOTICES.md)。

新条款从本分支引入上述许可的提交起生效。此前已按 [MIT](https://github.com/Ralkrusie/MyRalseiDesktopPet/blob/a6d2cdbcdb9651bebda4b81867154c9ce0bbeace/LICENSE) 授予的权利不受影响。

使用或分发自带 .NET 运行时的 Windows 跨平台版前，请阅读并同意适用于该运行时的 [Microsoft .NET Library 许可条款](licenses/dotnet/WINDOWS-LICENSE.txt)。
