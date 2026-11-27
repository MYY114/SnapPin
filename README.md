# SnapPin

轻量截图 + 贴图工具，仿 Snipaste 的核心体验：`F1` 截图、`Ctrl+T` 贴图、`Ctrl+Alt+S` 滚动长截图，全部热键可自定义。

![icon](Assets/icon.png)

## 功能

- **区域截图**：全屏冻结遮罩，拖拽选区，八向手柄可继续调整；带尺寸标注、7 倍放大镜和实时取色（`#RRGGBB`）。
- **标注编辑**：矩形、椭圆、箭头、画笔、文字、马赛克、序号、高亮；9 色板、5 档线宽、撤销（`Ctrl+Z`）、复制（`Ctrl+C`）、保存（`Ctrl+S`）。
- **贴图**：`Ctrl+T` 把截图钉在屏幕上，可拖动、滚轮缩放、`Ctrl+滚轮` 调透明度、双击关闭；`F3` 直接把剪贴板图片贴出。
- **滚动长截图**：自动滚动 / 手动滚动两种模式，按行重叠自动拼接，完成后直接进入标注编辑器。
- **取色**：`F4` 取屏幕颜色并写入剪贴板。
- **托盘常驻**：关闭主界面不退出；单实例运行；可设置开机自启、保存目录、贴图默认透明度。

## 默认热键

| 功能 | 热键 |
| --- | --- |
| 区域截图 | `F1` |
| 剪贴板贴图 | `F3` |
| 滚动长截图 | `Ctrl+Alt+S` |
| 屏幕取色 | `F4` |

热键在「设置」窗口中点击输入框后直接按键即可录制，支持 `Ctrl / Alt / Shift / Win` 组合、字母数字、`F1–F24`、`PrintScreen` 等。

## 使用

1. 运行 `SnapPin.exe`，程序缩到托盘。
2. 按 `F1`，拖拽选择区域，`Enter` 或双击确认进入标注编辑器。
3. 编辑器内 `Ctrl+S` 保存到默认目录（可在设置中修改），`Ctrl+T` 贴到屏幕。
4. 需要长截图时按 `Ctrl+Alt+S` 框选滚动区域，在控制条上选择「自动滚动」或「手动滚动」。

截图默认保存在 `%USERPROFILE%\Pictures\SnapPin`，配置保存在 `%APPDATA%\SnapPin\settings.ini`。

## 构建

需要 .NET Framework 4.8 开发环境（Visual Studio 2019+ 或 dotnet SDK）：

```bash
dotnet build SnapPin.csproj -c Release
```

产物位于 `bin\Release\net48\SnapPin.exe`，单文件绿色运行，无需安装。

## 说明

- 仅支持 Windows（依赖 Win32 热键、屏幕捕获与 DPI 接口）。
- 高 DPI 下按系统缩放捕获，坐标已做换算。

## License

MIT
