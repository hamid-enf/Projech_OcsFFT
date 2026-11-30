# ENF OcsFFT

**Serial Console · Oscilloscope · FFT/IFFT Analyzer · Signal Lab · Logic Analyzer — a native .NET 10 multi-instrument workbench**
*A commercial-grade, industrial signal workbench for Windows — an ENF project.*

> **فارسی:** این مخزن پروژه‌ی اصلی OcsFFT است: یک برنامه‌ی WPF روی **‎.NET 10** (`net10.0-windows` / `net10.0`) برای Windows که با استانداردهای صنعتی توسعه می‌یابد — بخش سریال مانیتور (بازپیاده‌سازی کامل [ENF Serial Command Console پایتون](https://github.com/hamid-enf/Serial_App))، اسیلوسکوپ، آنالایزر FFT/IFFT، آزمایشگاه سیگنال، لاجیک آنالایزر و ابزارهای تحلیل. موتور رندرینگ نمودارها **۱۰۰٪ بومی WPF و WriteableBitmap** است (`OcsFFT.Charting.Native` + `OcsFFT.Charting`؛ کتابخانهٔ SciChart و مسیرهای قدیمی V2/`DeviceStreamSource`/`StreamPump` به‌طور کامل حذف شده‌اند) و ریاضیات FFT با کتابخانه‌ی C خودمان (FFTA) اجرا می‌شود. **مخزن خصوصی است؛ لطفاً عمومی نکنید.**

---

## Start here — the project graph

**[`docs/project_graph/`](docs/project_graph/)** is the living map of this
repository: hardware, firmware, wire ABI, the C# solution, and every gate.
Most of it is **generated** from the tree by
[`tools/build_project_graph.py`](tools/build_project_graph.py), and the
a check can detect drift when run. Generated inventory is not proof of
runtime behavior; some curated notes are historical.

| Read | For |
|---|---|
| [`MEMORY.md`](docs/project_graph/MEMORY.md) | historical engineering notes; verify current assumptions |
| [`01_SYSTEM_MAP.md`](docs/project_graph/01_SYSTEM_MAP.md) | where everything lives |
| [`03_HARDWARE_GRAPH.md`](docs/project_graph/03_HARDWARE_GRAPH.md) | MCU, clocks, memory, pins |
| [`04_INTERFACES_AND_FORMATS.md`](docs/project_graph/04_INTERFACES_AND_FORMATS.md) | the ENF-CTL ABI and the limits |
| [`GAPS_AND_DEBT.md`](docs/project_graph/GAPS_AND_DEBT.md) | historical audit; verify against current code |

```sh
python3 tools/build_project_graph.py          # regenerate
python3 tools/build_project_graph.py --check  # exit 1 if stale
```

---

## وضعیت واقعی دریافت از برد — شروع از اینجا

مسیر دریافت سخت‌افزاری اکنون به‌صورت یکپارچه روی **`PlanarLiveSession` + `PlanarAcquisitionStore` + `PlanarChannelStreamSource`** (دریافت ENFS/UDP از `EnfDevice`) قرار دارد و مسیر آزمایشی `ENF2` همراه با `DeviceStreamSource`/`StreamPump` به‌طور کامل از کد و فیرمور حذف شده‌اند. با این حال، نرخ بالای بدون افت روی برد واقعی و تایید کامل روی ویندوز `.NET 10` هنوز نیازمند آزمون نهایی بر روی سخت‌افزار است؛ اجرای عادی یا شمارنده‌های نرم‌افزاری به‌تنهایی گواه بی‌افتی در ۳ MS/s نیستند. جزئیات و سابقهٔ تاریخی: [وضعیت و تحویل پروژه (فارسی)](docs/ACQUISITION_HANDOFF_FA.md).

`report.txt` اکنون لاگ برد است، نه متن دستور معماری R24. نسخهٔ دستور تاریخی
در [R24_SPEC_ARCHIVED_FA.txt](docs/R24_SPEC_ARCHIVED_FA.txt) حفظ شده است.

## Status

| Phase | Scope | State |
| --- | --- | --- |
| 0 | Repo, libs, foundations | ✅ done |
| 1 | Serial console (C# port of the Python app) | 🔶 code complete — **awaiting acceptance test on hardware** ([checklist](docs/phases/PHASE1_REPORT.md)) |
| 2 | Charting engine evolution | ✅ migrated — 100% native WPF + `WriteableBitmap` chart engine (`OcsFFT.Charting.Native` + `OcsFFT.Charting`; SciChart SDK completely removed) |
| 3–5 | Oscilloscope → FFT analyzer → signal lab/logic → the analyzer packs | ✅ software delivered — stages 3.7–3.9 · 4.3 · 5.2–5.5, the 22-instrument workbench (details: [`docs/ROADMAP.md`](docs/ROADMAP.md)) |
| 6 | High-speed transports (STM32H7 + real AFE) | 🔶 Firmware/host acquisition stack is present; P0 was historically reported 12/12 on-board. Real-rate capture integrity and the current high-rate SPI behavior still require raw-capture/bench confirmation; software counters are not proof of losslessness. |
| 7 | Licensing activation | ⬜ model decision pending (the `OcsFFT.Licensing` engine is wired) |

Full roadmap: [`docs/ROADMAP.md`](docs/ROADMAP.md) · Continuity log: [`docs/SESSION_LOG.md`](docs/SESSION_LOG.md) · Historical handoff (2026-10-27): [`docs/NEXT_AGENT_HANDOFF_2026-10-27.md`](docs/NEXT_AGENT_HANDOFF_2026-10-27.md)

## Build (Windows / .NET 10)

```text
1. Install the .NET 10 SDK and restore the solution's NuGet dependencies.
2. Open OcsFFT_Solution/OcsFFT.sln in a Visual Studio version supporting .NET 10 WPF, or use dotnet run below.
3. Run the current Core/integration self-tests; record the result for this checkout (the count changes over time).
```

```powershell
cd OcsFFT_Solution
dotnet run --project .\src\OcsFFT.App\OcsFFT.App.csproj -c Release
dotnet run --project .\tests\OcsFFT.Core.Tests\OcsFFT.Core.Tests.csproj -c Release
```

Details & troubleshooting: [`docs/BUILD.md`](docs/BUILD.md)

## Repository layout

```
OcsFFT_Solution/     layered .NET 10 solution (Core · Transport · Licensing · Charting.Native · Charting · App · Core.Tests)
libs/FFT_lib/        ENF FFTA — C FFT/analysis library + CMSIS-DSP
libs/AcqKernel/      native C acquisition kernel helper (`acq_kernel.c`)
firmware/            STM32H743IIT6 ENF acquisition library & Cube project
tools/               static gates, mirrors, probes, and project graph generator
docs/                roadmap, session log, architecture, specs, and project graph
```

## Architecture at a glance

- **Core** (no WPF, no hardware): models, hex/ASCII codec, RX aggregator, terminal
  buffer + renderer, unified `PlanarAcquisitionStore`/`PlanarLiveSession`, config store, logging
- **Transport**: `ITransport` seam plus STM32 ENF board/UDP acquisition (`EnfDevice` / `EnfProtocol`)
- **Charting.Native & Charting**: 100% native WPF + `WriteableBitmap` trace/heatmap/digital rendering with `NativeRenderPolicy.MaxFps` pacing and cached chrome/fonts (no third-party chart SDK)
- **Licensing**: editions + feature gates (`IsFeatureEnabled`) with a swappable
  provider so offline/online/hybrid activation drops in later; dev master-switch
  while under development
- **App**: one reader/writer thread, bounded buffers, and direct `PlanarChannelStreamSource` rendering — high-rate hardware streams stay decoupled from UI framing

Details: [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)

## Licensing & credits

- Application: **proprietary, ENF** — all rights reserved. Not for redistribution.
- Charting: 100% first-party ENF native WPF / `WriteableBitmap` engine (`OcsFFT.Charting.Native` & `OcsFFT.Charting`).
- FFT math: ENF FFTA C library (`libs/FFT_lib`).
- Phase-1 behaviour ported from the MIT-licensed
  [ENF Serial Command Console](https://github.com/hamid-enf/Serial_App) (Python, same author).

---
*Signed ENF · engineered to industrial standards, phase by phase.*
