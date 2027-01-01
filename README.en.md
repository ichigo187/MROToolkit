<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="source/Desktop/Assets/Icons/app-dark.svg">
    <img src="source/Desktop/Assets/Icons/app.svg" alt="MRT logo" width="128" height="128">
  </picture>
</p>

<h1 align="center">MROToolkit</h1>

<p align="center">
  <a href="https://github.com/xmsjx/MROToolkit/actions/workflows/ci.yml"><img src="https://github.com/xmsjx/MROToolkit/actions/workflows/ci.yml/badge.svg?branch=main" alt="Windows CI"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078D4" alt="Windows 10 / 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0--only-blue" alt="GPL-3.0-only"></a>
</p>

<p align="center"><a href="README.md">中文</a> · <strong>English</strong></p>

**MROToolkit (MRT)** is a free, open-source Windows laptop control utility. It primarily supports Mechrevo laptops built on Uniwill platforms, with support for select models from other platforms. Switch performance modes, edit fan curves, manage charge limits, and monitor temperatures, power draw, and fan speeds from one app.

[Downloads and releases](https://github.com/xmsjx/MROToolkit/releases) · [Compatibility](#compatibility) · [Report an issue](https://github.com/xmsjx/MROToolkit/issues) · [Build from source](#build-from-source)

## Installation and getting started

1. Open [Releases](https://github.com/xmsjx/MROToolkit/releases), expand **Assets**, and download the installer ending in <code>-setup.exe</code>. If no installer is available, build from source as described below.
2. Run the installer on Windows 10 or 11 x64. If prompted for a runtime, install the [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0).
3. Launch MRT and wait for **Ready** in the upper left. Choose a performance mode, and use **Compact** or **Wide** in the upper right to switch layouts.

All features are free. Use **Check for updates** in the app to get newer versions.

## Two window layouts

The **wide dashboard** brings temperatures, power draw, and fan speeds together. Use the sidebar to open custom performance profiles, fan curves, display settings, or lighting controls.

The **compact window** keeps performance modes and quick controls within reach. Use **Customize** in the quick controls area to choose the actions you need.

<p>
  <a href="docs/images/dashboard-wide.png"><img src="docs/images/dashboard-wide.png" alt="MROToolkit wide dashboard" width="560"></a>
  <a href="docs/images/dashboard-mini.png"><img src="docs/images/dashboard-mini.png" alt="MROToolkit compact window" width="190"></a>
</p>

### Wide dashboard sensor cards

Choose between two layouts using **Home sensor style** in Settings.

* **Gauge cards** show CPU and GPU temperatures, utilization, power draw, and clock speeds, with circular fan speed gauges.

<a href="docs/images/sensors-bars.png"><img src="docs/images/sensors-bars.png" alt="Gauge cards showing CPU, GPU, and fan readings" width="720"></a>

* **Line charts** provide separate cards for the processor, GPU, memory, network, storage, and fans. Current readings and trend lines help track changes in load, transfer rates, and fan speeds.

<a href="docs/images/sensors-trends.png"><img src="docs/images/sensors-trends.png" alt="Line charts for processor, GPU, memory, network, storage, and fans" width="720"></a>

## Features

### Performance and cooling

Switch between Silent, Balanced, Turbo, or Custom on the home page. Models with two turbo levels also offer separate Quiet Turbo and High Power Turbo modes. GPU modes include integrated, hybrid, and discrete graphics where supported.

* **Custom performance** — Create, rename, or delete profiles. Depending on the device, adjust CPU temperature and SPL/sPPT/fPPT power limits, GPU Dynamic Boost, core and memory clock offsets, and fan transition sensitivity. Click **Apply** to apply changes, restore factory settings, or open the fan curve editor. Windows power plan bindings are configured under **Advanced tuning → Power plan tuning**.
* **Fan curves** — Select a profile and drag temperature points to set fan duty. Live temperature, power, and fan speed readings help compare the results.
* **Fan boost** — Toggle maximum cooling from the quick controls or with the default shortcut <code>Ctrl + Shift + Q</code>.

<p>
  <a href="docs/images/custom-performance.png"><img src="docs/images/custom-performance.png" alt="Custom performance profiles, CPU and GPU parameters, and fan transition sensitivity" width="300"></a>
  <a href="docs/images/fan-curve.png"><img src="docs/images/fan-curve.png" alt="Fan curve editor" width="440"></a>
</p>

### Display and lighting

* **Display settings** — Choose resolution, refresh rate, and DPI scaling. Confirm resolution or refresh rate changes within 15 seconds, or the previous settings will be restored. Windows custom scaling may require signing out.
* **Color calibration and enhancement** — Import ICC profiles, select color presets, and adjust color temperature, saturation, and gamma.
* **Device lighting** — Adjust brightness, colors, and effects for supported keyboard types. Compatible models also support lightbars, logo lighting, idle shutoff, and automatic shutoff on battery.
* **External keyboard effects** — Use TopLapRGB on supported devices for static, animated, and interactive effects. Adjust colors, brightness, blend modes, and effect scope with a live preview.

**Display settings**

<a href="docs/images/display-settings.png"><img src="docs/images/display-settings.png" alt="Display and color settings" width="680"></a>

**Built-in keyboard lighting**

> This example shows a single-zone keyboard. Available effects and settings differ for per-key RGB, four-zone, and other keyboard types.

<a href="docs/images/lighting.png"><img src="docs/images/lighting.png" alt="Built-in keyboard lighting and effect preview" width="680"></a>

**External keyboard effects**

> Only select external keyboards are currently supported. Support will continue to expand.

<a href="docs/images/lighting-external.png"><img src="docs/images/lighting-external.png" alt="TopLapRGB external keyboard effects and layers" width="680"></a>

### Battery and quick controls

The battery card shows available charge, power source, and charging or discharging information. Supported models offer charge protection presets, and some allow a custom charge limit.

Use **More switches** to control the touchpad, camera, microphone, Fn Lock, and Windows key where supported. On-screen notifications follow the app's light or dark theme.

<a href="docs/images/more-switches.png"><img src="docs/images/more-switches.png" alt="Input devices and quick controls" width="680"></a>

### Desktop overlay

Click **Overlay** on the home page or in the compact window to keep monitoring while the main window is hidden. Select individual metrics by category in Settings, or choose Minimal, Standard, or Detailed presets.

* **Metrics** — Display CPU and GPU utilization, temperature, clocks, power, fan speed, and fan duty, plus VRAM, RAM, upload and download rates, battery, and time. Frame metrics include application FPS, display FPS, 1% Low, and frame time. Frame collection follows the foreground application and runs only while the overlay is visible and the corresponding metrics are selected.
* **Appearance and layout** — Adjust the theme, font size, numeric font weight, text color, opacity, and category labels. Drag categories in the layout preview to reorder them, place them in the same row, or drop them on a row divider to start a new row. The preview uses sample data.
* **Position** — Middle-click the overlay to lock or unlock its position. Settings also provides controls to show or hide the overlay and reset its position.

**Overlay example**

<a href="docs/images/sensor-overlay.png"><img src="docs/images/sensor-overlay.png" alt="Single-row overlay with FPS, GPU, and CPU readings" width="552"></a>

**Metrics, appearance, and layout settings**

<a href="docs/images/overlay-settings.png"><img src="docs/images/overlay-settings.png" alt="Overlay metric selection, appearance, and draggable layout preview" width="680"></a>

### Advanced tuning

Tune CPU voltage and frequency, GPU overclocking and voltage-frequency curves, and Windows power plans on supported hardware. Available controls and ranges depend on the CPU, GPU, and firmware.

> Overclocking, undervolting, and power tuning can cause instability. Adjust carefully and check stability after changes. Screenshot values illustrate the interface only.

**CPU tuning**

Adjust voltage curve offsets, frequency limits, and current limits where supported. Compatible processors offer all-core, per-CCD, or per-core settings. Save and apply configurations, read snapshots, reset parameters, or optionally apply settings at startup.

<a href="docs/images/geek-cpu.png"><img src="docs/images/geek-cpu.png" alt="CPU voltage curve offsets, frequency limits, and current limits" width="680"></a>

**GPU tuning**

Adjust supported GPU overclocking parameters and edit frequency points on the voltage-frequency curve. Drag individual points, select multiple points, fine-tune with arrow keys, or undo changes. Applied curves are read back for verification.

<a href="docs/images/geek-gpu-curve.png"><img src="docs/images/geek-gpu-curve.png" alt="GPU voltage-frequency curve editor" width="680"></a>

**Power plan tuning**

Switch Windows power plans, bind a selected plan to an MRT performance mode, or remove a binding. Choose separate power modes for plugged-in and battery use. Configure processor policies separately under **AC** and **DC**, including energy performance preference, maximum and minimum processor state, cooling policy, minimum unparked cores, and boost mode. Click **Read** to load current policies and **Apply** after editing.

<a href="docs/images/geek-power-plan.png"><img src="docs/images/geek-power-plan.png" alt="Windows power plans and processor policies" width="680"></a>

### Theme colors and backgrounds

In **Settings → Personalization**, choose Light, Dark, or Follow system, adjust accent and icon colors, and configure the Mica background and its intensity. The compact and wide windows can use separate backgrounds. The compact window also offers background opacity, blur, and shading, plus separate opacity controls for the bottom bar, cards, and buttons.

<a href="docs/images/personalization.png"><img src="docs/images/personalization.png" alt="Theme, icon colors, Mica, and compact window background settings" width="680"></a>

**Window background examples**

Use separate images for the wide and compact windows, with opacity, blur, and shading adjustments. The examples below show both layouts. Click an image to view it at full size.

<p>
  <a href="docs/images/background-wide.png"><img src="docs/images/background-wide.png" alt="Wide window with a custom background" width="560"></a>
  <a href="docs/images/background-mini.png"><img src="docs/images/background-mini.png" alt="Compact window with a custom background" width="190"></a>
</p>

## Compatibility

MRT supports select models based on Uniwill, Baolongda, IP3, and Xingyao platforms. Models in the same series may use different motherboards, keyboard controllers, or firmware. Available features and parameter ranges depend on the device.

| What you see | What it means |
| --- | --- |
| Performance modes span the whole row | The device does not provide GPU switching; available performance modes fill the row |
| An OC badge on the Turbo button | A discrete GPU is present and the current mode supports GPU overclocking |
| The battery card only shows status | The device does not provide usable charge limit controls |
| GCU and EC options in Settings | Some Uniwill models support both control modes; restart MRT when prompted after switching |

Some Uniwill models offer two control modes:

* **GCU mode** — Controls hardware through the GCU service and can coexist with the vendor control center. MRT reuses a compatible GCU service without stopping it. Interface isolation closes only the control center interface.
* **EC mode** — MRT directly controls supported EC functions through a system driver, independently of the vendor control center. To avoid conflicts, MRT closes the control center interface and stops the related GCU service. Switching back to GCU mode sets the installed GCU service to start automatically with Windows.

Available modes and features vary by device. Refer to the options shown in Settings.

## Report an issue or request device support

Search [Issues](https://github.com/xmsjx/MROToolkit/issues) for your model or symptoms first. Include the following when opening a new issue:

* **Device** — Full model name, motherboard identifier, CPU, GPU, and BIOS version.
* **Environment** — MRT version, Windows version, power source, and control mode if available.
* **Steps to reproduce** — Starting page, actions taken, expected result, and actual behavior.
* **Diagnostics** — Export a diagnostic package from the app after reproducing the issue. Check attachments for personal information before uploading them publicly.

## Build from source

Use Windows 10 or 11 x64 and the .NET 10 SDK. Run this command from the repository root:

~~~powershell
dotnet publish source/Desktop/MROToolkit.csproj -c Release -o local-only/build/publish
~~~

The executable is at <code>local-only/build/publish/MROToolkit.exe</code>. Windows CI checks builds, layer boundaries, and tests for pushes and pull requests targeting <code>main</code> or <code>dev</code>. See [installer inputs](installer-src/README.md).

## License and acknowledgements

MROToolkit builds on the [L-Mechrevo-Next](https://github.com/xmsjx/L-Mechrevo-Next) rewrite, which separated the WPF interface from the hardware control core and introduced EC mode, support for multiple device platforms, lighting controls, color enhancement, and display calibration.

Thanks to contributors to the early [L-Mechrevo](https://github.com/LiangyuLu-lly/L-Mechrevo) project and community members who help with testing, issue reports, and code contributions.

The following projects provide components or technical references for MRT.

| Category | Projects |
| --- | --- |
| Device identification and hardware control | [OpenRevo](https://github.com/faintonce/open-revo)、[JiaolongControl](https://github.com/GaoXanSheng/JiaolongControl)、[DOUZHANZHE-Control](https://github.com/KanzakiK/DOUZHANZHE-Control)、[coreboot](https://github.com/coreboot/coreboot)、[Linux](https://github.com/torvalds/linux) |
| EC and charge limits | [14XA Uniwill EC](https://github.com/Qxingyue/-14XA-Uniwill-EC-)、[mechrevo-wujie14-ec](https://github.com/viewv/mechrevo-wujie14-ec)、[JiaoLong16Pro-Battery-threshold](https://github.com/Zcodeoooo/JiaoLong16Pro-Battery-threshold)、[uniwill-ec-charge-limit](https://github.com/losewayy/uniwill-ec-charge-limit) |
| Fan and liquid cooling | [wujie-fan-control](https://github.com/jpy794/wujie-fan-control)、[watercooler-manager](https://github.com/tomups/watercooler-manager) |
| Hardware access and performance tuning | [G-Helper](https://github.com/seerge/g-helper)、[PawnIO](https://github.com/namazso/PawnIO)、[PawnIO.Modules](https://github.com/namazso/PawnIO.Modules)、[intel-undervolt](https://github.com/kitsunyan/intel-undervolt) |
| AMD SMU | [SMUDebugTool](https://github.com/irusanov/SMUDebugTool)、[ZenStates-Core](https://github.com/irusanov/ZenStates-Core)、[ryzen_smu](https://github.com/leogx9r/ryzen_smu)、[Universal-x86-Tuning-Utility](https://github.com/JamesCJ60/Universal-x86-Tuning-Utility)、[RyzenAdj](https://github.com/FlyGoat/RyzenAdj) |
| Keyboard lighting and display | [BetterRGB](https://github.com/EpicYamo/BetterRGB)、[BetterRGB-ITE8291-Adaptive](https://github.com/ZavierChen/BetterRGB-ITE8291-Adaptive)、[NullSignal](https://github.com/IYATT-yx/NullSignal)、[Mechrevo-control-center-linux](https://github.com/Here-is-Daiyu/Mechrevo-control-center-linux/) |
| Sensors and device information | [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)、[NvAPIWrapper](https://github.com/falahati/NvAPIWrapper)、[BlackSharp](https://github.com/Blacktempel/BlackSharp)、[DiskInfoToolkit](https://github.com/Blacktempel/DiskInfoToolkit)、[RAMSPDToolkit](https://github.com/Blacktempel/RAMSPDToolkit) |
| Communication and data processing | [MQTTnet](https://github.com/dotnet/MQTTnet)、[HidSharp](https://github.com/IntergatedCircuits/HidSharp)、[Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) |
| UI and Windows integration | [WPF](https://github.com/dotnet/wpf)、[.NET Runtime](https://github.com/dotnet/runtime)、[C#/WinRT](https://github.com/microsoft/CsWinRT)、[TaskScheduler](https://github.com/dahall/TaskScheduler)、[WPF UI](https://github.com/lepoco/wpfui)、[iNKORE UI.WPF.Modern](https://github.com/iNKORE-NET/UI.WPF.Modern)、[Windows UI Library](https://github.com/microsoft/microsoft-ui-xaml) |

MROToolkit is licensed under GPL-3.0-only. [License](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md)

## Disclaimer

MROToolkit is an independent project unaffiliated with Mechrevo. Adjusting power limits or overclocking carries risks.
