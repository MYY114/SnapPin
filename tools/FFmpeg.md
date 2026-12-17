# 录屏组件

SnapPin 通过独立命令行进程使用 FFmpeg 7.1-essentials_build-www.gyan.dev（Windows x64，未修改）。录制、预览、裁剪、导出和列举摄像头会按需启动该进程。截图和本机文字识别不需要 FFmpeg。程序不会在运行时联网安装组件。

- [构建提供者 Gyan](https://www.gyan.dev/ffmpeg/builds/) · [FFmpeg 7.1 源码](https://github.com/FFmpeg/FFmpeg/tree/n7.1) · [FFmpeg 网站](https://ffmpeg.org/)
- 二进制来自 [imageio-ffmpeg 0.6.0 的 win_amd64 wheel](https://pypi.org/project/imageio-ffmpeg/0.6.0/#files) 内的 `imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v7.1.exe`。可运行 `ffmpeg.exe -buildconf` 查看具体构建选项。
- SHA-256 为 `2ce797a0f88d7f067180338fb227f7b1928ea727bd9a4d7a1d022f7c52af71a3`。
- FFmpeg 版权所有者为 FFmpeg 开发者及其贡献者。本构建含 libx264，使用 GNU GPL v3 或更新版本，许可全文见同目录的 [COPYING.GPLv3](COPYING.GPLv3)。SnapPin 自身代码按 MIT 许可提供。

本地开发可使用 `tools/Get-Encoder.ps1` 取回并核验上述构建。如需对外分发包含此二进制的版本，还需准备对应构建的完整源码、所用第三方库源码和构建脚本。
