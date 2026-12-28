# 安装输入

在 Windows 和 PowerShell 7 下，先按仓库 README 发布桌面程序。准备脚本从发布目录读取应用、语言资源、依赖、字体、二维码和 PawnIO 模块。每次使用新的暂存目录。

```powershell
$stage = Join-Path 'local-only/package' ([guid]::NewGuid().ToString('N'))
$script = ./installer-src/prepare-inputs.ps1 -PublishDir local-only/build/publish -StageDir $stage -DriverDir installer-src/files/UWACPIDriver
```

默认生成无 GCU 版的安装输入。`-DriverDir` 指向含 `UWACPIDriver.inf`、`UWACPIDriver.sys` 和 `uwacpidriver.cat` 的 10.48.11.331 驱动目录，脚本逐项校验 SHA-256。完整包另传 `-GcuDir`，目录内须有 `30.7z`、`40.7z`、`50.7z`。驱动和载荷由构建方提供。

核对暂存目录的 `inputs.json` 后，可用 Inno Setup 6 编译 `$script`。将 `installer-src/ChineseSimplified.isl` 放入 Inno Setup 的 `Languages` 目录。安装包输出到暂存目录的 `dist/update`。

手动 Windows 打包工作流先上传更新包和 `version.json`。要生成无 GCU 安装器，请在仓库机密 `MRT_UWACPI_URL` 中配置驱动 ZIP 的 HTTPS 地址，三个驱动文件放在 ZIP 根目录。缺少该配置时工作流会提示并跳过安装器。
