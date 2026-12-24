# SnapPin 本地识别组件

SnapPin.Ocr 使用 CPU 在本机运行，通过标准输入和输出管道与主程序传输图像和文字。它没有下载模型或提交截图的功能。

- 文字检测和识别采用 [PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR) 的中文 PP-OCRv4 移动版模型。ONNX 文件取自 [RapidOCR 1.4.4](https://pypi.org/project/rapidocr-onnxruntime/1.4.4/) 的发行包。模型文件未修改，使用 Apache License 2.0，许可见 Apache-2.0.txt。
- 推理引擎来自 [Microsoft ONNX Runtime 1.22.1](https://github.com/microsoft/onnxruntime/tree/v1.22.1)，采用 Microsoft.ML.OnnxRuntime.Managed 和 Windows x64 CPU 运行库。版权归 Microsoft Corporation，许可见 ONNXRuntime-LICENSE.txt 和 ThirdPartyNotices.txt。
- System.Memory、System.Buffers、System.Numerics.Vectors、System.Runtime.CompilerServices.Unsafe 使用 MIT 许可，版权归 .NET Foundation 及贡献者。许可见 DotNet-LICENSE.txt。
- 源码中的 tools/Get-Ocr.ps1 列出了归档来源与 SHA-256 摘要。运行时无需 Python。
