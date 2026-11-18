<!-- GENERATED FILE - DO NOT EDIT BY HAND.
     Produced by tools/build_project_graph.py (v1.0.0).
     Regenerate:  python3 tools/build_project_graph.py
     The battery check `check_r708_project_graph_fresh` fails if this
     file stops matching the tree. Edit the generator, not the output. -->

# Software Graph

Every assembly, what it targets, what it depends on, and what is inside it.

## 1. Assemblies

| Assembly | Output | Targets | Lang | C# files | C# lines | XAML | Public types |
|---|---|---|---|---:|---:|---:|---:|
| OcsFFT.App | WinExe | net10.0-windows, net472 | 7.3 | 103 | 108,404 | 53 | 115 |
| OcsFFT.Charting | Library | net10.0-windows, net472 | 7.3 | 16 | 16,366 | 7 | 23 |
| OcsFFT.Charting.Native | Library | net10.0-windows, net472 | 7.3 | 41 | 11,487 | 0 | 102 |
| OcsFFT.Core | Library | net10.0, net472 | 7.3 | 509 | 230,369 | 0 | 1701 |
| OcsFFT.Core.Tests | Exe | net472 | 7.3 | 1 | 265 | 0 | 3 |
| OcsFFT.Licensing | Library | net10.0, net472 | 7.3 | 4 | 825 | 0 | 12 |
| OcsFFT.Transport | Library | net10.0, net472 | 7.3 | 17 | 14,485 | 0 | 49 |

## 2. Dependencies

### OcsFFT.App

- project references: OcsFFT.Charting, OcsFFT.Charting.Native, OcsFFT.Core, OcsFFT.Licensing, OcsFFT.Transport
- NuGet packages: (none)
- binary references: (none)
- framework references: (none)

### OcsFFT.Charting

- project references: OcsFFT.Charting.Native, OcsFFT.Core
- NuGet packages: (none)
- binary references: SciChart.Charting.dll, SciChart.Core.dll, SciChart.Data.dll, SciChart.Drawing.dll
- framework references: SciChart.Charting, SciChart.Core, SciChart.Data, SciChart.Drawing

### OcsFFT.Charting.Native

- project references: (none)
- NuGet packages: (none)
- binary references: (none)
- framework references: (none)

### OcsFFT.Core

- project references: (none)
- NuGet packages: System.Management 9.0.0
- binary references: (none)
- framework references: Microsoft.CSharp, System.Management, System.Numerics, System.Security, System.Web.Extensions

### OcsFFT.Core.Tests

- project references: OcsFFT.Core, OcsFFT.Licensing, OcsFFT.Transport
- NuGet packages: (none)
- binary references: (none)
- framework references: (none)

### OcsFFT.Licensing

- project references: OcsFFT.Core
- NuGet packages: (none)
- binary references: (none)
- framework references: (none)

### OcsFFT.Transport

- project references: OcsFFT.Core
- NuGet packages: System.IO.Ports 9.0.0, System.Management 9.0.0
- binary references: (none)
- framework references: System.Management

## 3. Subsystems

One row per source folder, so a change can be located before it is made.

### OcsFFT.App

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 5 | 2,696 | 5 |
| Controls | 13 | 3,350 | 19 |
| Dialogs | 9 | 1,157 | 11 |
| Robotics | 2 | 863 | 3 |
| SelfTest | 1 | 1,915 | 1 |
| Services | 11 | 3,889 | 22 |
| Views | 62 | 94,534 | 70 |

### OcsFFT.Charting

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 2 | 503 | 2 |
| Views | 14 | 15,863 | 21 |

### OcsFFT.Charting.Native

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 41 | 11,487 | 102 |

### OcsFFT.Core

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 26 | 6,370 | 85 |
| Analytics | 6 | 1,337 | 13 |
| Assistant | 4 | 1,149 | 23 |
| Audio | 14 | 7,449 | 55 |
| Automation | 10 | 4,197 | 33 |
| Calibration | 1 | 748 | 5 |
| Can | 3 | 674 | 8 |
| Capture | 37 | 13,931 | 81 |
| Channels | 1 | 124 | 1 |
| Devices | 7 | 2,831 | 19 |
| Diagnostics | 3 | 721 | 4 |
| Education | 3 | 1,370 | 18 |
| Features | 5 | 984 | 7 |
| Fft | 28 | 9,931 | 81 |
| Health | 7 | 1,647 | 22 |
| Motion | 3 | 1,105 | 12 |
| Motor | 2 | 447 | 7 |
| Pipeline | 2 | 607 | 13 |
| Power | 11 | 2,812 | 36 |
| Rf | 18 | 10,408 | 124 |
| Robotics | 17 | 7,820 | 116 |
| SelfTest | 92 | 65,127 | 263 |
| Signals | 194 | 85,379 | 646 |
| Streams | 6 | 1,823 | 15 |
| Ui | 6 | 935 | 11 |
| Units | 3 | 443 | 5 |

### OcsFFT.Core.Tests

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 1 | 265 | 3 |

### OcsFFT.Licensing

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 4 | 825 | 12 |

### OcsFFT.Transport

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 17 | 14,485 | 52 |

## 4. The twenty largest source files

Size is not a defect, but every one of these is a place where a change
is hard to review, and the top of this list has historically been where
defects hid longest.

| Lines | File | Assembly |
|---:|---|---|
| 45,779 | OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs | OcsFFT.Core |
| 21,157 | OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs | OcsFFT.App |
| 11,692 | OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs | OcsFFT.App |
| 5,759 | OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs | OcsFFT.Charting |
| 5,151 | OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs | OcsFFT.App |
| 4,920 | OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs | OcsFFT.App |
| 4,610 | OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs | OcsFFT.Charting |
| 4,123 | OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeChartSurface.cs | OcsFFT.Charting.Native |
| 3,973 | OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoSignalPeeler.cs | OcsFFT.Core |
| 3,926 | OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs | OcsFFT.Transport |
| 3,893 | OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs | OcsFFT.App |
| 3,146 | OcsFFT_Solution/src/OcsFFT.App/Views/LabExpansionHubWindow.xaml.cs | OcsFFT.App |
| 3,087 | OcsFFT_Solution/src/OcsFFT.App/Views/DspLabWindow.CurriculumAndAdvanced.cs | OcsFFT.App |
| 2,957 | OcsFFT_Solution/src/OcsFFT.Transport/EnfDeviceSelfTest.cs | OcsFFT.Transport |
| 2,698 | OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs | OcsFFT.Transport |
| 2,650 | OcsFFT_Solution/src/OcsFFT.App/Views/DspLabWindow.xaml.cs | OcsFFT.App |
| 2,596 | OcsFFT_Solution/src/OcsFFT.App/Views/DspLabWindow.CompleteLab.cs | OcsFFT.App |
| 2,536 | OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs | OcsFFT.App |
| 2,496 | OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs | OcsFFT.App |
| 2,268 | OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.xaml.cs | OcsFFT.App |

## 5. Namespaces

- **OcsFFT.App** (6): `Enf.OcsFFT.App`, `Enf.OcsFFT.App.Controls`, `Enf.OcsFFT.App.Dialogs`, `Enf.OcsFFT.App.Robotics`, `Enf.OcsFFT.App.Services`, `Enf.OcsFFT.App.Views`
- **OcsFFT.Charting** (2): `Enf.OcsFFT.Charting`, `Enf.OcsFFT.Charting.Views`
- **OcsFFT.Charting.Native** (1): `Enf.OcsFFT.Charting.Native`
- **OcsFFT.Core** (26): `Enf.OcsFFT.Core`, `Enf.OcsFFT.Core.Analytics`, `Enf.OcsFFT.Core.Assistant`, `Enf.OcsFFT.Core.Audio`, `Enf.OcsFFT.Core.Automation`, `Enf.OcsFFT.Core.Calibration`, `Enf.OcsFFT.Core.Can`, `Enf.OcsFFT.Core.Capture`, `Enf.OcsFFT.Core.Channels`, `Enf.OcsFFT.Core.Devices`, `Enf.OcsFFT.Core.Diagnostics`, `Enf.OcsFFT.Core.Education`, `Enf.OcsFFT.Core.Features`, `Enf.OcsFFT.Core.Fft`, ...`
- **OcsFFT.Core.Tests** (1): `Enf.OcsFFT.Core.Tests`
- **OcsFFT.Licensing** (1): `Enf.OcsFFT.Licensing`
- **OcsFFT.Transport** (1): `Enf.OcsFFT.Transport`
