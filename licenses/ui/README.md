# 跨平台版界面组件

以下版本来自跨平台版的 NuGet 依赖。授权原文随包提供，表中组件名链接到对应的上游版本。

| 组件 | 许可和声明 |
| --- | --- |
| [Avalonia 11.3.23](https://github.com/AvaloniaUI/Avalonia/tree/03bd7e694d8ae1247663b8a9a36f536f785c2bd3) | [MIT](Avalonia-LICENSE.txt) · [上游第三方声明](Avalonia-NOTICE.md) |
| [MicroCom.Runtime 0.11.0](https://www.nuget.org/packages/MicroCom.Runtime/0.11.0) | [MIT](MicroCom.Runtime-LICENSE.txt) · [上游许可来源](https://github.com/kekekeks/MicroCom/blob/4b8a38f773c109bad558ee3713d9f16d80776e42/LICENSE) |
| [Tmds.DBus.Protocol 0.21.3](https://github.com/tmds/Tmds.DBus/tree/8cb04f66c330b64244e996ff68f685f27f7381a0) | [MIT](Tmds.DBus.Protocol-COPYING.txt) |
| [Avalonia.Angle.Windows.Natives 2.1.25547.20250602](https://github.com/AvaloniaUI/angle/tree/cb8b4e1307a9d8f5ff56b8c5973bea4158ffead8) | [ANGLE 三条款 BSD 许可](ANGLE-LICENSE.txt)，仅用于 Windows |

Avalonia 包括 Avalonia.Desktop、Avalonia.FreeDesktop、Avalonia.Native、Avalonia.Remote.Protocol、Avalonia.Skia、Avalonia.Themes.Fluent、Avalonia.Win32 和 Avalonia.X11。NuGet 包版权标注为 Copyright 2013-2026 © The AvaloniaUI Project。Windows 的 ANGLE 包标注为 Copyright 2013-2025 © The AvaloniaUI Project。

## ANGLE 的附加声明

以下内容依据 ANGLE 的 [Windows 构建配置](https://github.com/AvaloniaUI/angle/blob/cb8b4e1307a9d8f5ff56b8c5973bea4158ffead8/azure-pipelines.yml) 和 [依赖版本记录](https://github.com/AvaloniaUI/angle/blob/cb8b4e1307a9d8f5ff56b8c5973bea4158ffead8/DEPS) 收录。

- [xxHash](https://github.com/AvaloniaUI/angle/tree/cb8b4e1307a9d8f5ff56b8c5973bea4158ffead8/src/common/third_party/xxhash) 采用 [BSD 两条款许可](ANGLE-xxHash-LICENSE.txt)。源文件另标注 Copyright (C) 2012-2016, Yann Collet。
- [zlib](https://chromium.googlesource.com/chromium/src/third_party/zlib/+/e8ff3f35551275330696606d7fef3a2a0f73a831/) 采用 [zlib 许可](ANGLE-zlib-LICENSE.txt)。压缩辅助代码标注 Copyright 2014 The Chromium Authors，参见 [Chromium 的 BSD 条款](Avalonia-NOTICE.md#chromium)。
- [Arm ASTC Encoder](https://github.com/ARM-software/astc-encoder/tree/2319d9c4d4af53a7fc7c52985e264ce6e8a02a9b) 采用 [Apache 2.0 许可](ANGLE-astc-encoder-LICENSE.txt)。Copyright 2020-2025 Arm Limited。
- [Khronos 图形接口头文件](https://github.com/AvaloniaUI/angle/tree/cb8b4e1307a9d8f5ff56b8c5973bea4158ffead8/include) 中，`khrplatform.h` 的[授权原文](ANGLE-Khronos-LICENSE.txt)单独附上。`gl2.h`、`gl2ext.h` 和 `gl3.h` 采用 MIT 许可，Copyright 2013-2020 The Khronos Group Inc. `gl2platform.h`、`egl.h`、`eglext.h` 和 `eglplatform.h` 采用 [Apache 2.0 许可](ANGLE-astc-encoder-LICENSE.txt)，Copyright 2007-2020、2013-2020 和 2017-2020 The Khronos Group Inc.
