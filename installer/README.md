# SnapPin 安装包构建

兼容版安装包会把 Microsoft .NET Framework 4.8 离线运行时一起打包，因此不需要目标电脑预先安装运行时。

## 准备运行时

从 Microsoft 官方链接下载离线安装包，放到：

```
installer/runtime/ndp48-x86-x64-allos-enu.exe
```

下载地址：<https://go.microsoft.com/fwlink/?linkid=2088631>

本机校验值（用于核对文件完整性）：

- 大小：121,346,568 bytes
- SHA256：`0A3A390C47E639D0F7FC65B21195FEE6B7F65B066F80F70C60FAB191D14B7E40`
- Authenticode：Microsoft Corporation，状态 Valid

`installer/runtime/` 已在 `.gitignore` 中忽略，不要把这个大文件提交到仓库。

## 编译

```powershell
Set-Location <SnapPin 项目根>
.\tools\Get-Encoder.ps1
.\tools\Get-Ocr.ps1
dotnet build SnapPin.csproj -c Release
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\SnapPin.iss
```

产物：

```
dist\SnapPin-Setup-<版本>-Compatible.exe
```

安装时如果目标电脑已有 .NET Framework 4.8，会跳过运行时安装；没有时会把内置离线运行时静默安装后再启动 SnapPin。
