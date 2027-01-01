<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="source/Desktop/Assets/Icons/app-dark.svg">
    <img src="source/Desktop/Assets/Icons/app.svg" alt="MRT 标识" width="128" height="128">
  </picture>
</p>

<h1 align="center">MROToolkit</h1>

<p align="center">
  <a href="https://github.com/xmsjx/MROToolkit/actions/workflows/ci.yml"><img src="https://github.com/xmsjx/MROToolkit/actions/workflows/ci.yml/badge.svg?branch=main" alt="Windows CI"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078D4" alt="Windows 10 / 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0--only-blue" alt="GPL-3.0-only"></a>
</p>

<p align="center"><strong>中文</strong> · <a href="README.en.md">English</a></p>

**MROToolkit（MRT）** 是一款免费开源的 Windows 笔记本控制工具，支持多模具适配，主要面向机械革命同方uniwill模具等机型，已适配部分非同方模具。你可以在同一个窗口里切换性能模式、调整风扇曲线、管理充电上限，也可以在游戏时用悬浮窗查看温度、功耗和风扇转速。

[下载与版本记录](https://github.com/xmsjx/MROToolkit/releases) · [机型兼容性](#机型兼容性) · [反馈问题](https://github.com/xmsjx/MROToolkit/issues) · [从源码构建](#从源码构建)



## 安装与上手

1. 在 [Releases](https://github.com/xmsjx/MROToolkit/releases) 中展开对应版本的 **Assets**，下载名称以 `-setup.exe` 结尾的安装包。若尚无安装包，可按下文从源码构建。
2. 在 Windows 10 或 11 的 x64 系统上运行安装包。若系统提示缺少运行时，请安装 [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)。
3. 启动 MRT，等左上角显示 **已就绪**。在首页选择性能模式，点击右上角的 **小窗** 或 **宽屏** 切换布局。

MRT 免费提供全部功能。你可以在软件内点击 **检查更新** 获取新版本。

## 两种窗口界面

**宽屏** 适合把温度、功耗和转速放在一起看。需要精细调整时，从左侧导航进入自定义性能、风扇曲线、屏幕或灯光页面。

**迷你窗** 集中了常用档位和快捷开关。点击快捷开关区的 **自定义**，可以把常用操作放到手边。

<p>
  <a href="docs/images/dashboard-wide.png"><img src="docs/images/dashboard-wide.png" alt="MROToolkit 宽屏首页" width="560"></a>
  <a href="docs/images/dashboard-mini.png"><img src="docs/images/dashboard-mini.png" alt="MROToolkit 迷你窗" width="190"></a>
</p>

### 宽屏传感器卡片

宽屏首页提供两种传感器展示方式，可在设置的 **首页传感器样式** 中切换。

* **仪表卡片**　集中展示 CPU、GPU 的温度、占用率、功耗和频率，并用圆环显示风扇转速，便于查看当前状态。

<a href="docs/images/sensors-bars.png"><img src="docs/images/sensors-bars.png" alt="宽屏条形传感器卡片：CPU、GPU 与风扇实时读数" width="720"></a>

* **折线图**　分卡显示处理器、显卡、内存、网络、硬盘和风扇，结合当前读数与趋势线，便于观察负载、传输速率和转速的变化。

<a href="docs/images/sensors-trends.png"><img src="docs/images/sensors-trends.png" alt="宽屏趋势传感器卡片：处理器、显卡、内存、网络、硬盘与风扇" width="720"></a>

## 功能一览

### 性能与散热

在首页切换静音、平衡、狂暴或自定义模式。支持双狂暴的机型还可分别选择静音狂暴和高能狂暴。显卡模式支持核显、混合或独显直连，具体选项由设备决定。

* **自定义性能**　为不同场景新建、重命名或删除配置，按设备能力设置 CPU 温度墙与 SPL、sPPT、fPPT 功耗限制、GPU 动态加速、核心与显存超频偏移，以及风扇转换灵敏度。修改后点击 **应用**，也可恢复出厂设置或进入风扇曲线编辑。Windows 电源方案的绑定在 **极客调教 → 电源计划调节** 中设置。
* **风扇曲线**　选择要编辑的配置，拖动温度节点调整风扇占空比。顶部实时显示温度、功耗和转速，方便比较调整前后的变化。
* **强冷**　点击快捷开关或按默认快捷键 `Ctrl + Shift + Q` 开启或关闭强冷。

<p>
  <a href="docs/images/custom-performance.png"><img src="docs/images/custom-performance.png" alt="自定义性能：配置管理、CPU 与 GPU 参数及风扇转换灵敏度" width="300"></a>
  <a href="docs/images/fan-curve.png"><img src="docs/images/fan-curve.png" alt="风扇曲线编辑" width="440"></a>
</p>

### 屏幕与灯光

* **屏幕参数**　选择分辨率、刷新率和 DPI 缩放。切换分辨率或刷新率后，请在 15 秒内确认，超时将恢复原设置。Windows 自定义缩放可能需要注销后生效。
* **校色与色彩增强**　导入 ICC 配置文件，选择色彩预设，调整色温、饱和度和伽马等参数。
* **灯光**　按键盘类型调整亮度、颜色和灯效。支持的机型还可控制灯带和 Logo 灯，设置空闲关灯时间或离电自动关灯。
* **外接键盘灯效**　支持的设备可通过 TopLapRGB 设置静态、动态和交互灯效，调整颜色、亮度、混合模式及作用范围，并预览效果。

**屏幕设置**

<a href="docs/images/display-settings.png"><img src="docs/images/display-settings.png" alt="屏幕与色彩设置" width="680"></a>

**内置键盘灯光**

> 图中为单分区键盘示例。单键 RGB、四分区等其他键盘类型的可选灯效和设置项有所不同。

<a href="docs/images/lighting.png"><img src="docs/images/lighting.png" alt="内置键盘灯光与灯效预览" width="680"></a>

**外接键盘灯效**

> 目前仅支持部分外接键盘，后续将继续扩展支持范围。

<a href="docs/images/lighting-external.png"><img src="docs/images/lighting-external.png" alt="TopLapRGB 外接键盘灯效与图层设置" width="680"></a>

### 电池与快捷开关

电池卡片显示可读取的电量、供电方式和充放电信息。支持限充的机型可选择电池保护档位，部分机型还可自定义充电上限。

在 **更多开关** 中可以控制触摸板、摄像头、麦克风、Fn 键锁和 Win 键等。屏幕提示（OSD）跟随软件的深浅色主题。

<a href="docs/images/more-switches.png"><img src="docs/images/more-switches.png" alt="输入设备与快捷开关" width="680"></a>

### 悬浮窗

在首页或迷你窗点击 **悬浮窗**，即可在主窗口收起后继续查看硬件状态。在设置中按分类勾选显示项目，或直接选择极简、标准、详细预设。

* **监控内容**　按需显示 CPU、GPU 的占用率、温度、频率、功耗、风扇转速与占空比，以及显存、内存、网络上传与下载、电池和时间。帧率项目包括应用 FPS、显示 FPS、1% Low 和帧时间；帧率跟随前台程序，仅在悬浮窗显示且勾选对应项目时采集。
* **外观与布局**　调整主题、字号、数值字重、文字颜色和不透明度，也可开关分类标题。在布局预览中拖动分类调整顺序，放入同一行可并排显示，拖到行间分隔线可另起一行。预览使用示例数据。
* **位置控制**　在悬浮窗上按鼠标中键可锁定或解锁位置；设置页提供打开或关闭悬浮窗、重置位置的按钮。

**悬浮窗示例**

<a href="docs/images/sensor-overlay.png"><img src="docs/images/sensor-overlay.png" alt="单行悬浮窗：FPS、GPU 与 CPU 数据" width="552"></a>

**显示项目、外观与布局设置**

<a href="docs/images/overlay-settings.png"><img src="docs/images/overlay-settings.png" alt="悬浮窗显示项目、外观设置与可拖动布局预览" width="680"></a>

### 极客调教

为支持的硬件提供 CPU 电压与频率调节、显卡超频和电压曲线编辑，以及 Windows 电源计划设置。可用项目和调节范围由 CPU、GPU 与固件能力决定。

> 超频、降压及功耗调节存在不稳定风险，请谨慎调整，并在修改后验证稳定性。截图中的数值仅用于展示界面。

**CPU 调节**

按硬件能力调整电压曲线偏移、频率上限和电流限制；支持的处理器可选择全核、分 CCD 或分核设置。可保存并应用配置、读取快照或重置参数，也可按需开启开机自动应用。

<a href="docs/images/geek-cpu.png"><img src="docs/images/geek-cpu.png" alt="极客调教：CPU 电压曲线、频率与电流限制" width="680"></a>

**显卡调节**

调整支持的显卡超频参数，并在电压曲线中编辑频率点位。支持拖动单点、框选多个点位、方向键微调和撤销；应用曲线后回读确认。

<a href="docs/images/geek-gpu-curve.png"><img src="docs/images/geek-gpu-curve.png" alt="极客调教：显卡电压频率曲线" width="680"></a>

**电源计划调节**

切换 Windows 电源方案，或将所选方案绑定到 MRT 性能模式，也可解除绑定。插电与离电的电源模式可分别选择；处理器策略通过 **交流电（AC）** 和 **电池（DC）** 分别设置，包括能效偏好、最大和最小处理器状态、系统散热方式、最小可用核心与性能提升模式。点击 **读取** 查看当前策略，修改后点击 **应用**。

<a href="docs/images/geek-power-plan.png"><img src="docs/images/geek-power-plan.png" alt="极客调教：Windows 电源方案与处理器策略" width="680"></a>

### 主题色与背景图自定义

在 **设置 → 个性化** 中选择浅色、深色或跟随系统，调整主题色和图标颜色，并设置云母材质背景与强度。迷你窗和宽屏可分别设置背景；迷你窗还可调整背景不透明度、模糊、遮罩，以及底栏、卡片和按钮的不透明度。

<a href="docs/images/personalization.png"><img src="docs/images/personalization.png" alt="个性化：主题、图标颜色、云母材质与迷你窗背景设置" width="680"></a>

**窗口背景图示例**

宽屏和迷你窗可使用不同背景图，配合透明度、模糊和遮罩调整界面效果。下方分别为宽屏与迷你窗示例，点击图片可查看原图。

<p>
  <a href="docs/images/background-wide.png"><img src="docs/images/background-wide.png" alt="宽屏自定义背景图示例" width="560"></a>
  <a href="docs/images/background-mini.png"><img src="docs/images/background-mini.png" alt="迷你窗自定义背景图示例" width="190"></a>
</p>

## 机型兼容性

MRT 已为同方（Uniwill）、宝龙达、英众（IP3）及星耀等平台的部分机型提供适配。同一系列也可能使用不同主板、键盘控制器或固件，截图中的可用功能和参数范围以实际设备为准。

|你看到的界面|适用情况|
|-|-|
|性能模式占满整行|设备未提供显卡切换功能，按可用档位排列按钮|
|狂暴按钮右上角出现 OC|独显在位且当前档位支持 GPU 超频|
|电池卡片只显示状态|设备未提供可用的电池限充控制|
|设置中可选择 GCU 或 EC|部分同方机型支持两种控制方式，切换后按提示重启 MRT|

部分同方机型可使用以下两种控制模式：

* **GCU 模式**　通过 GCU 服务控制硬件，可与官方控制台共存。MRT 复用兼容的 GCU 服务，不会停止该服务；开启界面隔离时仅关闭官方控制台界面。
* **EC 模式**　由 MRT 通过系统驱动直接接管设备支持的 EC 功能，不依赖官方控制台。为避免控制冲突，MRT 会关闭官方控制台界面并停止相关 GCU 服务，切回 GCU 模式时会将已安装的 GCU 服务设为 Windows 自动启动。

不同机型提供的模式和功能可能不同，以设置页实际显示的选项为准。

## 反馈问题与申请适配

请先在 [Issues](https://github.com/xmsjx/MROToolkit/issues) 搜索相同机型或现象。新建问题时，以下信息有助于复现问题。

* **设备**　完整型号、主板编号、CPU、GPU 和 BIOS 版本。
* **环境**　MRT 版本、Windows 版本、供电状态，以及当前控制方式（如有）。
* **复现过程**　从哪个页面开始、执行了什么操作、预期结果和实际表现。
* **诊断信息**　复现后点击 **诊断** 导出诊断包。公开上传前请检查附件中的个人信息。

## 从源码构建

使用 Windows 10 或 11 x64 和 .NET 10 SDK。在仓库根目录运行以下命令。

~~~powershell
dotnet publish source/Desktop/MROToolkit.csproj -c Release -o local-only/build/publish
~~~

可执行文件位于 `local-only/build/publish/MROToolkit.exe`。推送或提交 PR 到 `main` 或 `dev` 时，Windows CI 会检查构建、分层和测试。安装器输入见[打包说明](installer-src/README.md)。

## 许可与致谢

MROToolkit 基于 [L-Mechrevo-Next](https://github.com/xmsjx/L-Mechrevo-Next) 重构版继续开发。重构版将 WPF 界面与硬件控制核心分离，提供了 EC 模式、多机型适配、灯光控制、色彩增强和屏幕校色等功能。

感谢早期项目 [L-Mechrevo](https://github.com/LiangyuLu-lly/L-Mechrevo) 的贡献者，也感谢参与机型测试、反馈问题和提交代码的社区成员。

以下项目为 MRT 提供了基础组件或技术参考。

|领域|项目|
|-|-|
|机型识别与硬件控制|[OpenRevo](https://github.com/faintonce/open-revo)、[JiaolongControl](https://github.com/GaoXanSheng/JiaolongControl)、[DOUZHANZHE-Control](https://github.com/KanzakiK/DOUZHANZHE-Control)、[coreboot](https://github.com/coreboot/coreboot)、[Linux](https://github.com/torvalds/linux)|
|EC 协议与电池限充|[14XA Uniwill EC](https://github.com/Qxingyue/-14XA-Uniwill-EC-)、[mechrevo-wujie14-ec](https://github.com/viewv/mechrevo-wujie14-ec)、[JiaoLong16Pro-Battery-threshold](https://github.com/Zcodeoooo/JiaoLong16Pro-Battery-threshold)、[uniwill-ec-charge-limit](https://github.com/losewayy/uniwill-ec-charge-limit)|
|风扇与水冷|[wujie-fan-control](https://github.com/jpy794/wujie-fan-control)、[watercooler-manager](https://github.com/tomups/watercooler-manager)|
|硬件访问与性能调节|[G-Helper](https://github.com/seerge/g-helper)、[PawnIO](https://github.com/namazso/PawnIO)、[PawnIO.Modules](https://github.com/namazso/PawnIO.Modules)、[intel-undervolt](https://github.com/kitsunyan/intel-undervolt)|
|AMD SMU|[SMUDebugTool](https://github.com/irusanov/SMUDebugTool)、[ZenStates-Core](https://github.com/irusanov/ZenStates-Core)、[ryzen\_smu](https://github.com/leogx9r/ryzen_smu)、[Universal-x86-Tuning-Utility](https://github.com/JamesCJ60/Universal-x86-Tuning-Utility)、[RyzenAdj](https://github.com/FlyGoat/RyzenAdj)|
|键盘灯效与显示控制|[BetterRGB](https://github.com/EpicYamo/BetterRGB)、[BetterRGB-ITE8291-Adaptive](https://github.com/ZavierChen/BetterRGB-ITE8291-Adaptive)、[NullSignal](https://github.com/IYATT-yx/NullSignal)、[Mechrevo-control-center-linux](https://github.com/Here-is-Daiyu/Mechrevo-control-center-linux/)|
|传感器与设备信息|[LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)、[NvAPIWrapper](https://github.com/falahati/NvAPIWrapper)、[BlackSharp](https://github.com/Blacktempel/BlackSharp)、[DiskInfoToolkit](https://github.com/Blacktempel/DiskInfoToolkit)、[RAMSPDToolkit](https://github.com/Blacktempel/RAMSPDToolkit)|
|通信与数据处理|[MQTTnet](https://github.com/dotnet/MQTTnet)、[HidSharp](https://github.com/IntergatedCircuits/HidSharp)、[Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json)|
|界面与系统集成|[WPF](https://github.com/dotnet/wpf)、[.NET Runtime](https://github.com/dotnet/runtime)、[C#/WinRT](https://github.com/microsoft/CsWinRT)、[TaskScheduler](https://github.com/dahall/TaskScheduler)、[WPF UI](https://github.com/lepoco/wpfui)、[iNKORE UI.WPF.Modern](https://github.com/iNKORE-NET/UI.WPF.Modern)、[Windows UI Library](https://github.com/microsoft/microsoft-ui-xaml)|

项目采用 [GPL-3.0-only](LICENSE) 许可证。各组件的许可与贡献说明见[第三方声明](THIRD-PARTY-NOTICES.md)。
