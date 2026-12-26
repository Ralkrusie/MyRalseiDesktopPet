# 第三方软件声明

[PolyForm Noncommercial License 1.0.0 和直播与视频创作额外许可](LICENSE) 只覆盖桌宠的原创代码。第三方软件各自适用其许可条款，游戏内容另见[素材权利声明](ASSETS_NOTICE.md)。

## Windows 稳定版（WinForms）

此版本使用系统安装的 .NET Framework 4.8、Windows Forms、System.Drawing、System.Web.Extensions 和 Windows 系统接口。便携包不附带 .NET Framework 安装程序，也不含下表的跨平台组件。OBS 浏览器源通过本地网页工作，项目未捆绑 OBS Studio。

## 跨平台版（Avalonia）

自包含发行包附带以下组件的许可文本。Windows 和 Linux 用户可在程序旁找到 `licenses/`，macOS 用户可在 `Ralsei.app/Contents/Resources/` 下找到该目录。不同系统使用的原生组件有所不同，部分上游声明涵盖多个平台。

| 组件 | 许可与随包文件 |
| --- | --- |
| [Avalonia 11.3.23](https://github.com/AvaloniaUI/Avalonia/tree/11.3.23)，含 Desktop、Fluent 主题、渲染及平台后端 | MIT，见 `licenses/ui/Avalonia-LICENSE.txt` 和 `Avalonia-NOTICE.md` |
| [MicroCom.Runtime 0.11.0](https://www.nuget.org/packages/MicroCom.Runtime/0.11.0) | MIT，见 `licenses/ui/MicroCom.Runtime-LICENSE.txt` |
| [Tmds.DBus.Protocol 0.21.3](https://www.nuget.org/packages/Tmds.DBus.Protocol/0.21.3) | MIT，见 `licenses/ui/Tmds.DBus.Protocol-COPYING.txt` |
| [Avalonia.Angle.Windows.Natives 2.1.25547.20250602](https://www.nuget.org/packages/Avalonia.Angle.Windows.Natives/2.1.25547.20250602) | Windows 的 ANGLE 使用 BSD 三条款许可，相关声明见 `licenses/ui/ANGLE-*.txt` |
| [SkiaSharp 2.88.9](https://www.nuget.org/packages/SkiaSharp/2.88.9)、[HarfBuzzSharp 8.3.1.1](https://www.nuget.org/packages/HarfBuzzSharp/8.3.1.1) 及原生库 | 绑定使用 MIT。许可及原生依赖声明见 `licenses/graphics/LICENSE.txt` 和 `THIRD-PARTY-NOTICES.txt` |
| [.NET 10 运行时](https://github.com/dotnet/core/blob/main/license-information.md) | 见构建所用运行时包的 `licenses/dotnet/LICENSE.TXT` 和 `THIRD-PARTY-NOTICES.TXT`。Windows 另见下文 |

**Windows 自包含版**的单文件程序包含受 [Microsoft .NET Library 许可](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm)约束的运行时。使用或分发此版本前，请阅读并同意随包的 `licenses/dotnet/WINDOWS-LICENSE.txt`。分发者还须遵守第 3 节的分发条件。具体适用范围见 [Microsoft 的 Windows 许可说明](https://github.com/dotnet/core/blob/main/license-information-windows.md)。

This software is based in part on the work of the FreeType Team (https://freetype.org/) under the FreeType Project License.

This software is based in part on the work of the Independent JPEG Group.

## 开发工具

部分素材处理脚本会调用 UTdrSpriteLibrary、Pillow 或 NumPy。桌宠发行包未附带这些工具及 Python 解释器。
