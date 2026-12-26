# Ralsei 桌宠

用《DELTARUNE》原作贴图做的 Ralsei 桌宠。特点是可以跟随鼠标，有丰富的小动画，可以同时存在多个桌宠，可以让 OBS 单独捕捉桌宠。

**[下载 Windows 稳定版](https://github.com/Ralkrusie/MyRalseiDesktopPet/releases/latest/download/Ralsei-DesktopPet-Windows.zip)** · [跨平台测试版（Windows、macOS、Linux）](https://github.com/Ralkrusie/MyRalseiDesktopPet/releases/tag/v2.0.0-rc.1)

## Windows 稳定版上手

完整解压后，双击 `Ralsei.exe` 启动。右键点 Ralsei 打开菜单。当前 Windows 包用 `Ctrl+G` 切换跟随，用 `Ctrl+Alt+Shift+R` 打开菜单。改过按键后，以「全局设置 → 快捷键」为准。

- **互动**　单击打招呼，双击戴帽或摘帽。在头顶来回移动鼠标摸摸头。
- **跟随**　在「跟随设置」里选普通、弹簧或路径跟随。勾选「跟随时左键穿透」就能隔着桌宠点击下方窗口。
- **鼠标锁定场景**　选「跟随设置 → 同步鼠标」。游戏等程序锁住鼠标时，桌宠会暂停跟随。鼠标出现，桌宠会丝滑地跟回来。
- **挂在窗口上**　停止跟随后，把他拖到窗口上沿附近松手。他会用围巾挂住，转头看向鼠标。下载包中的新桌宠默认会让挂着的窗口置顶。右键打开「活动与落点」，可分别开关「吸附应用窗口」和「悬挂时置顶窗口」。
- **动画**　「场景动画」收录了[五章共 68 段动画](SCENES.md)。左键点播，右键收藏。白羊可以试试第二章的「捂嘴笑」。记不清在哪一章，可以用「查找动画」搜「蹭鼻子」或「黑羊 摇篮曲」。想看的动作还没收录，也能从这里提议。
- **多桌宠模式**　在「伙伴管理」里连续点「邀请伙伴」，按 `Esc` 收起菜单。右键点受邀伙伴，选「送回这只（清除记录）」可单独移除它。桌面最多容纳 **64 只 Ralsei**，可以各自活动、互相问候或组建舰队跟随鼠标。

下载包内的 `使用说明.txt` 可以离线阅读。找不到桌宠、快捷键没反应或需要迁移存档时，可先查[常见问题 Q&A](docs/guide.md#常见问题-qa)。

[更新日志](CHANGELOG.md) · [OBS 捕捉设置](docs/guide.md#obs-捕捉设置) · [使用手册](docs/guide.md) · [配置参数](docs/configuration.md) · [从源码构建](docs/development.md)

## 许可证与素材

本项目的原创代码采用 [PolyForm Noncommercial License 1.0.0](LICENSE)。你可以出于非商业目的使用、修改和分享代码。分发代码或程序时，即使只分发一部分，也须附上许可全文或[官方链接](https://polyformproject.org/licenses/noncommercial/1.0.0)，并保留以 `Required Notice:` 开头的声明。

**直播与视频创作**　根据[额外许可](LICENSE)，个人创作者可以在自己的直播、录播和视频中展示桌宠并发布这些内容，即使有平台广告、打赏或订阅收入。这项许可不包括出售软件原版或修改版，也不包括将其随付费产品分发。

这是非官方同人项目。两项许可都只覆盖原创代码。使用 Ralsei 等角色、`assets/` 目录或嵌入程序的原作素材时，请另行确认相应权利。详见[素材权利声明](ASSETS_NOTICE.md)和[第三方软件声明](THIRD_PARTY_NOTICES.md)。

新条款从本分支引入上述许可的提交起生效。此前已按 [MIT](https://github.com/Ralkrusie/MyRalseiDesktopPet/blob/f9c976a545646dc94760a1c50ac96139dfa66a67/LICENSE) 授予的权利不受影响。
