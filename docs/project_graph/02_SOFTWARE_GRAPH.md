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
| OcsFFT.App | WinExe | net10.0-windows | latest | 122 | 152,840 | 53 | 141 |
| OcsFFT.App.Planar.Tests | Exe | net10.0-windows | (default) | 2 | 3,249 | 0 | 2 |
| OcsFFT.Charting | Library | net10.0-windows | latest | 18 | 6,316 | 2 | 22 |
| OcsFFT.Charting.Native | Library | net10.0-windows | latest | 43 | 12,095 | 0 | 106 |
| OcsFFT.Core | Library | net10.0 | latest | 615 | 279,065 | 0 | 1990 |
| OcsFFT.Core.Tests | Exe | net10.0 | latest | 1 | 267 | 0 | 3 |
| OcsFFT.Licensing | Library | net10.0 | latest | 4 | 825 | 0 | 12 |
| OcsFFT.Transport | Library | net10.0 | latest | 18 | 20,049 | 0 | 52 |

## 2. Dependencies

### OcsFFT.App

- project references: OcsFFT.Charting, OcsFFT.Charting.Native, OcsFFT.Core, OcsFFT.Licensing, OcsFFT.Transport
- NuGet packages: (none)
- binary references: (none)
- framework references: (none)

### OcsFFT.App.Planar.Tests

- project references: OcsFFT.App
- NuGet packages: (none)
- binary references: (none)
- framework references: (none)

### OcsFFT.Charting

- project references: OcsFFT.Charting.Native, OcsFFT.Core
- NuGet packages: (none)
- binary references: (none)
- framework references: (none)

### OcsFFT.Charting.Native

- project references: (none)
- NuGet packages: (none)
- binary references: (none)
- framework references: (none)

### OcsFFT.Core

- project references: (none)
- NuGet packages: System.Management 9.0.0, System.Security.Cryptography.ProtectedData 9.0.0
- binary references: (none)
- framework references: (none)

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
- framework references: (none)

## 3. Subsystems

One row per source folder, so a change can be located before it is made.

### OcsFFT.App

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 4 | 2,522 | 4 |
| Controls | 22 | 16,323 | 35 |
| Dialogs | 8 | 1,065 | 10 |
| Robotics | 2 | 863 | 3 |
| SelfTest | 1 | 5,117 | 1 |
| Services | 11 | 4,719 | 26 |
| Views | 74 | 122,231 | 85 |

### OcsFFT.App.Planar.Tests

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 2 | 3,249 | 2 |

### OcsFFT.Charting

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 1 | 244 | 1 |
| Views | 17 | 6,072 | 22 |

### OcsFFT.Charting.Native

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 43 | 12,095 | 106 |

### OcsFFT.Core

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 27 | 6,377 | 86 |
| Acquisition | 19 | 11,248 | 42 |
| Analytics | 6 | 1,337 | 13 |
| Assistant | 4 | 1,149 | 23 |
| Audio | 14 | 7,452 | 55 |
| Automation | 15 | 4,534 | 44 |
| Calibration | 1 | 748 | 5 |
| Can | 3 | 674 | 8 |
| Capture | 52 | 17,292 | 107 |
| Channels | 1 | 127 | 1 |
| Devices | 5 | 1,296 | 17 |
| Diagnostics | 3 | 721 | 4 |
| Education | 4 | 1,408 | 19 |
| Features | 5 | 984 | 7 |
| Fft | 35 | 10,960 | 92 |
| Health | 7 | 1,647 | 22 |
| Inventory | 1 | 1,604 | 14 |
| Motion | 3 | 1,105 | 12 |
| Motor | 2 | 447 | 7 |
| Pipeline | 2 | 607 | 13 |
| Power | 11 | 2,812 | 36 |
| Rf | 26 | 13,271 | 161 |
| Robotics | 22 | 9,550 | 136 |
| SelfTest | 102 | 78,732 | 276 |
| Signals | 227 | 98,330 | 756 |
| Storage | 3 | 1,456 | 6 |
| Streams | 6 | 1,819 | 15 |
| Ui | 6 | 935 | 11 |
| Units | 3 | 443 | 5 |

### OcsFFT.Core.Tests

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 1 | 267 | 3 |

### OcsFFT.Licensing

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 4 | 825 | 12 |

### OcsFFT.Transport

| Folder | Files | Lines | Public types |
|---|---:|---:|---:|
| (root) | 18 | 20,049 | 56 |

## 4. The twenty largest source files

Size is not a defect, but every one of these is a place where a change
is hard to review, and the top of this list has historically been where
defects hid longest.

| Lines | File | Assembly |
|---:|---|---|
| 48,632 | OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs | OcsFFT.Core |
| 31,768 | OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs | OcsFFT.App |
| 12,825 | OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs | OcsFFT.App |
| 7,598 | OcsFFT_Solution/src/OcsFFT.Core/SelfTest/NextGenAnalogEngineTests.cs | OcsFFT.Core |
| 7,588 | OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs | OcsFFT.App |
| 6,403 | OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs | OcsFFT.Transport |
| 5,877 | OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs | OcsFFT.App |
| 5,276 | OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs | OcsFFT.App |
| 5,117 | OcsFFT_Solution/src/OcsFFT.App/SelfTest/NativeChartingTests.cs | OcsFFT.App |
| 4,734 | OcsFFT_Solution/src/OcsFFT.Transport/EnfDeviceSelfTest.cs | OcsFFT.Transport |
| 4,428 | OcsFFT_Solution/src/OcsFFT.App/Views/DspLabWindow.CurriculumAndAdvanced.cs | OcsFFT.App |
| 4,257 | OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs | OcsFFT.App |
| 4,177 | OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeChartSurface.cs | OcsFFT.Charting.Native |
| 4,012 | OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoSignalPeeler.cs | OcsFFT.Core |
| 3,324 | OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs | OcsFFT.App |
| 3,272 | OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml.cs | OcsFFT.App |
| 3,185 | OcsFFT_Solution/tests/OcsFFT.App.Planar.Tests/ScopeRollingWindowIntegration.cs | OcsFFT.App.Planar.Tests |
| 3,179 | OcsFFT_Solution/src/OcsFFT.App/Views/LabExpansionHubWindow.xaml.cs | OcsFFT.App |
| 3,017 | OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs | OcsFFT.Transport |
| 2,969 | OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarAcquisitionStore.cs | OcsFFT.Core |

## 5. Namespaces

- **OcsFFT.App** (6): `Enf.OcsFFT.App`, `Enf.OcsFFT.App.Controls`, `Enf.OcsFFT.App.Dialogs`, `Enf.OcsFFT.App.Robotics`, `Enf.OcsFFT.App.Services`, `Enf.OcsFFT.App.Views`
- **OcsFFT.Charting** (2): `Enf.OcsFFT.Charting`, `Enf.OcsFFT.Charting.Views`
- **OcsFFT.Charting.Native** (1): `Enf.OcsFFT.Charting.Native`
- **OcsFFT.Core** (29): `Enf.OcsFFT.Core`, `Enf.OcsFFT.Core.Acquisition`, `Enf.OcsFFT.Core.Analytics`, `Enf.OcsFFT.Core.Assistant`, `Enf.OcsFFT.Core.Audio`, `Enf.OcsFFT.Core.Automation`, `Enf.OcsFFT.Core.Calibration`, `Enf.OcsFFT.Core.Can`, `Enf.OcsFFT.Core.Capture`, `Enf.OcsFFT.Core.Channels`, `Enf.OcsFFT.Core.Devices`, `Enf.OcsFFT.Core.Diagnostics`, `Enf.OcsFFT.Core.Education`, `Enf.OcsFFT.Core.Features`, ...`
- **OcsFFT.Core.Tests** (1): `Enf.OcsFFT.Core.Tests`
- **OcsFFT.Licensing** (1): `Enf.OcsFFT.Licensing`
- **OcsFFT.Transport** (1): `Enf.OcsFFT.Transport`
