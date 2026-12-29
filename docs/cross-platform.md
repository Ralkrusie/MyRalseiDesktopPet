# Windows、macOS 与 Linux 桌宠

[跨平台预发布版 v2.0.0-rc.2](https://github.com/Ralkrusie/MyRalseiDesktopPet/releases/tag/v2.0.0-rc.2) 提供五个程序包，每个包都附有对应的 `.sha256` 校验文件。程序包自带 .NET 运行时，解压后请保留整个目录。

## 选择程序包

| 系统 | 文件 | 启动方式 |
| --- | --- | --- |
| Windows，Intel 或 AMD 64 位 | `Ralsei-win-x64.zip` | 解压后打开 `Ralsei\Ralsei.exe` |
| Mac，Apple 芯片 | `Ralsei-osx-arm64.zip` | 解压后打开 `Ralsei.app` |
| Mac，Intel 芯片 | `Ralsei-osx-x64.zip` | 解压后打开 `Ralsei.app` |
| Linux，Intel 或 AMD 64 位 | `Ralsei-linux-x64.tar.gz` | 解压后运行 `./Ralsei/Ralsei.Desktop` |
| Linux，ARM 64 位 | `Ralsei-linux-arm64.tar.gz` | 解压后运行 `./Ralsei/Ralsei.Desktop` |

Mac 包没有 Developer ID 签名和 Apple 公证。macOS 可能拦截下载的应用。可在 Mac 上按下文从源码构建并进行本机临时签名。

Linux 面向带 glibc 的桌面系统。推荐使用有合成器的 X11 会话。需要 X11、Fontconfig、ICU、中文字体等系统组件，鼠标穿透还需要 libXext 的 SHAPE 1.1。若需要场景音效，请确认 `/usr/bin` 中有 `pw-play`、`paplay` 或 `aplay` 之一。Wayland 会话通过 XWayland 启动，桌面环境可能限制移动和置顶。纯 Wayland 且没有 XWayland 时无法启动。缺少中文字体时可以安装 Noto Sans CJK。

在 Wayland 会话下，桌宠会保持同一段动作的窗口大小，避免挥手、走路或飞帽时逐帧缩放。XWayland 支持 SHAPE 1.1 时，只有当前图像的外接矩形会接收点击。缺少该扩展时，动作周围的一小圈透明区域也可能挡住鼠标。全局跟随和幽魂形态仍会关闭。

## 平台差异

| 功能 | Windows | macOS | Linux X11 | Wayland + XWayland |
| --- | --- | --- | --- | --- |
| 互动、散步、落点、变身、动画图鉴、收藏 | 支持 | 支持 | 支持 | 窗口位置受桌面限制 |
| 全局设置、音量试听、多只伙伴、找回所有桌宠、OBS | 支持 | 支持 | 支持 | 支持 |
| 窗沿悬挂、坠落接力、三种围巾 | 支持 | Quartz | 需窗口堆叠列表 | 关闭 |
| 悬挂时置顶其他应用窗口并亮起轮廓 | 支持 | 关闭 | 需 ABOVE | 关闭 |
| 仅在桌面显示 | 支持 | 置于普通窗口下方 | 需 BELOW | 关闭 |
| 开机自启 | 当前用户启动项 | 关闭 | XDG 自启动 | XDG 自启动 |
| 普通、弹簧和路径跟随，舰队编队移动 | 支持 | 支持 | 支持 | 关闭全局跟随 |
| 跟随时穿透 | 左键穿透，右键打开菜单 | 左右键一起穿透 | 左右键一起穿透 | 关闭 |
| 幽魂形态 | 支持 | 支持 | 支持 | 关闭 |
| 游戏锁鼠标时自动切换活动、系统全局快捷键 | 支持 | 关闭 | 关闭 | 关闭 |

X11 的窗口互动需要 `libxcb.so.1` 和支持 EWMH 的窗口管理器。桌宠会检查 `_NET_CLIENT_LIST_STACKING`、`_NET_WM_STATE_ABOVE` 和 `_NET_WM_STATE_BELOW`，隐藏缺少支持的选项。窗口管理器仍可拒绝调整层级。Linux 登录自启要求桌面环境读取当前用户的 XDG 自启动目录。

Windows 稳定版和跨平台版共用一个自启项。若已经指向另一份桌宠，只有主动选择「改用当前路径」并保存才会替换。安装包和用户配置都不会自动注册自启。

右键桌宠打开菜单，双击变身，拖动可以重新放置。若正在穿透，先把鼠标移到任意屏幕左上角停留 1 秒，可停止跟随并退出幽魂。有托盘或菜单栏图标时，也可从那里打开「桌宠菜单」。更多操作见[使用手册](guide.md)和 [OBS 设置](../README.md#在-obs-里同步桌宠)。

## 升级与回退

1. 在 Windows 上退出旧版。若要继承进度，确保**首次运行新版前**，旧版的 `data` 目录和新版 `Ralsei.exe` 位于同一目录。若用新解压的程序包，还可以把旧的 `pet.config.json` 复制过去以沿用自定义参数和快捷键。
2. 新版在用户数据目录尚无主存档和备份时导入旧版 `data/state.json` 和伙伴记录。原有 `data` 会保留。已使用过跨平台试用版的用户继续使用其存档。
3. 新存档在 .NET 的 `LocalApplicationData` 下的 `RalseiDesktopPet` 目录。Windows 通常是 `%LOCALAPPDATA%\RalseiDesktopPet`，Linux 通常是 `~/.local/share/RalseiDesktopPet`。主存档是 `state.json`，伙伴资料是 `companions.json`。首次保存全局设置后，这里还会有优先读取的 `pet.config.json`。备份文件以 `.bak` 结尾，启动失败时可查看同一目录的 `last-error.txt`。
4. 如需回退，先退出新版，再从旧版目录运行原程序。本机替换前若保留了 `Ralsei.WinForms.exe`，可直接运行该备份。新版期间保存的进度不会自动写回旧目录。

## 从源码构建

在项目根目录执行下列命令。需要 .NET 10 SDK 和 Python 3.9 或更新版本，首次还原依赖需要连接 NuGet。Windows 上可将 `python3` 换成 `python`。

```sh
dotnet run --project cross/Tests -c Release
dotnet run --project cross/Desktop -c Release
```

第一条运行无界面测试，第二条在桌面上启动程序。Windows 还可使用根目录的 [build.ps1](development.md)。打包时可选择一个目标或一次生成全部五个包。

```sh
python3 cross/package.py win-x64
python3 cross/package.py osx-arm64
python3 cross/package.py osx-x64
python3 cross/package.py linux-x64
python3 cross/package.py linux-arm64
# 或一次生成全部包
python3 cross/package.py all
```

输出目录为 `cross/out`，每个包旁边有独立的 `.sha256` 校验文件。打包脚本只修改分发包里的配置，默认关闭 OBS 浏览器源和菜单入口，不打包存档。在 Mac 上打包时，脚本使用系统 `codesign` 对应用做临时签名并验证。其他系统交叉构建的 Mac 包没有这一步。

### 许可文件

Windows 和 Linux 包在程序旁附带 `LICENSE`、`ASSETS_NOTICE.md`、`THIRD_PARTY_NOTICES.md` 和 `licenses/`。macOS 包在签名前将这些文件放到 `Contents/Resources/`。自包含构建直接从所选 .NET 运行时包复制许可和第三方声明。

升级依赖时，请核对各平台实际发布的组件，更新[第三方声明](../THIRD_PARTY_NOTICES.md)和 `licenses/` 下的上游许可。发布含游戏素材的版本前请确认[素材分发权限](../ASSETS_NOTICE.md)。Windows 自包含版还需遵守 [Microsoft .NET Library 许可第 3 节](../licenses/dotnet/WINDOWS-LICENSE.txt)，包括对下游分发者和最终用户的条款要求。

## 验证

无界面测试检查配置与素材、动画时序、手势和运动、渲染像素、窗口菜单、64 只伙伴的编队及恢复、设置保存和本机 OBS 事件流。目标系统上的启动检查会打开窗口约 1 秒，检查本机窗口句柄和可用的鼠标接口，然后退出。它不会读写日常使用的桌宠存档。

```sh
# Windows PowerShell
.\Ralsei\Ralsei.exe --smoke-test

# macOS
./Ralsei.app/Contents/MacOS/Ralsei.Desktop --smoke-test

# Linux
./Ralsei/Ralsei.Desktop --smoke-test
```

仓库中的 [GitHub Actions 工作流](../.github/workflows/cross-desktop.yml) 可以手动运行。它在 Windows 构建并检查 x64 包，在 macOS 与 Linux 构建两种架构，并对与运行器 CPU 匹配的包执行启动检查。Linux 使用虚拟 X11 并通过环境变量模拟 Wayland 会话标志。实际桌面的透明背景、穿透、菜单栏、多屏缩放和 OBS 合成效果仍需要在目标系统上确认。

## 代码结构

- `cross/Core` 链接 Windows 版使用的配置、播放时钟、跟随、队形和散步源码。
- `cross/Desktop` 使用 Avalonia 与 SkiaSharp，窗口、原生鼠标适配和像素合成与核心逻辑分开。两个版本共用 `src/ObsServer.cs` 和 `src/obs.html`。
- `cross/Tests` 使用无界面窗口和真实 Skia 绘制，测试存档写入独立临时目录。
- `assets` 和 `pet.config.json` 由构建系统复制到程序目录。原始游戏素材归原权利人所有。
