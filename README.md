# ENF OcsFFT

**Serial Console · Oscilloscope · FFT/IFFT Analyzer · Signal Lab · Logic Analyzer — and 17 more: a 22-instrument workbench**
*A commercial-grade, industrial signal workbench for Windows — an ENF project.*

> **فارسی:** این مخزن پروژه‌ی اصلی OcsFFT است: یک برنامه‌ی WPF (‎.NET Framework 4.7.2) که با استانداردهای صنعتی توسعه می‌یابد — بخش سریال مانیتور (فاز ۱، بازپیاده‌سازی کامل [ENF Serial Command Console پایتون](https://github.com/hamid-enf/Serial_App))، سپس اسیلوسکوپ، آنالایزر FFT/IFFT، آزمایشگاه سیگنال و لاجیک آنالایزر. چارت‌ها با SciChart SDK v8 و ریاضیات FFT با کتابخانه‌ی C خودمان (FFTA). **مخزن خصوصی است؛ لطفاً عمومی نکنید.**

---

## Start here — the project graph

**[`docs/project_graph/`](docs/project_graph/)** is the living map of this
repository: hardware, firmware, wire ABI, the C# solution, and every gate.
Most of it is **generated** from the tree by
[`tools/build_project_graph.py`](tools/build_project_graph.py), and the
static battery fails the day it stops matching — so it cannot go stale.

| Read | For |
|---|---|
| [`MEMORY.md`](docs/project_graph/MEMORY.md) | the laws, before changing anything |
| [`01_SYSTEM_MAP.md`](docs/project_graph/01_SYSTEM_MAP.md) | where everything lives |
| [`03_HARDWARE_GRAPH.md`](docs/project_graph/03_HARDWARE_GRAPH.md) | MCU, clocks, memory, pins |
| [`04_INTERFACES_AND_FORMATS.md`](docs/project_graph/04_INTERFACES_AND_FORMATS.md) | the ENF-CTL ABI and the limits |
| [`GAPS_AND_DEBT.md`](docs/project_graph/GAPS_AND_DEBT.md) | what the project does **not** have |

```sh
python3 tools/build_project_graph.py          # regenerate
python3 tools/build_project_graph.py --check  # exit 1 if stale
```

---

## Status

| Phase | Scope | State |
| --- | --- | --- |
| 0 | Repo, libs, foundations | ✅ done |
| 1 | Serial console (C# port of the Python app) | 🔶 code complete — **awaiting acceptance test on hardware** ([checklist](docs/phases/PHASE1_REPORT.md)) |
| 2 | SciChart deep-dive + competitor research | ✅ done (SciChart v8 integrated; five competitor scans in `docs/research/`) |
| 3–5 | Oscilloscope → FFT analyzer → signal lab/logic → the analyzer packs | ✅ software delivered — stages 3.7–3.9 · 4.3 · 5.2–5.5, the 22-instrument workbench (details: [`docs/ROADMAP.md`](docs/ROADMAP.md)) |
| 6 | High-speed transports (STM32H7 + real AFE) | 🔶 Firmware/host acquisition stack is present; P0 was historically reported 12/12 on-board. Real-rate capture integrity and the current high-rate SPI behavior still require raw-capture/bench confirmation; software counters are not proof of losslessness. |
| 7 | Licensing activation | ⬜ model decision pending (the `OcsFFT.Licensing` engine is wired) |

Full roadmap: [`docs/ROADMAP.md`](docs/ROADMAP.md) · Continuity log: [`docs/SESSION_LOG.md`](docs/SESSION_LOG.md) · Current agent handoff (2026-10-27): [`docs/NEXT_AGENT_HANDOFF_2026-10-27.md`](docs/NEXT_AGENT_HANDOFF_2026-10-27.md)

## Build (Windows / VS2022)

```text
1. Open OcsFFT_Solution/OcsFFT.sln     (no NuGet restore needed — zero packages)
2. F5                                    → Enf.OcsFFT.App.exe
3. tests/run-tests.bat                   → run the current Core/integration self-tests; record the actual pass/fail count from this checkout (the count changes over time)
```

Details & troubleshooting: [`docs/BUILD.md`](docs/BUILD.md)

## Repository layout

```
OcsFFT_Solution/     layered solution (Core · Transport · Licensing · App · Tests)
libs/SciChart/       SciChart SDK v8 (net462) + licence      [referenced from Phase 3]
libs/FFT_lib/        ENF FFTA — C FFT/analysis library       [integrated from Phase 4]
docs/                roadmap, session log, architecture (ADRs), research, phase reports
```

## Architecture at a glance

- **Core** (no WPF, no hardware): models, hex/ASCII codec, RX aggregator, terminal
  buffer + renderer, config store (atomic + backup + quarantine), logging
- **Transport**: `ITransport` seam — serial/USB today, Ethernet for ≥1 MHz capture later
- **Licensing**: editions + feature gates (`IsFeatureEnabled`) with a swappable
  provider so offline/online/hybrid activation drops in later; dev master-switch
  while under development
- **App**: one reader/writer thread, 33 ms frame-tick UI drain, bounded buffers
  everywhere — a 2 Mbaud firehose costs ~30 UI updates per second

Details: [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)

## Licensing & credits

- Application: **proprietary, ENF** — all rights reserved. Not for redistribution.
- SciChart® SDK v8 used under the SC-BUNDLE-SDK-PRO licence (see `libs/SciChart`).
- FFT math: ENF FFTA C library (`libs/FFT_lib`).
- Phase-1 behaviour ported from the MIT-licensed
  [ENF Serial Command Console](https://github.com/hamid-enf/Serial_App) (Python, same author).

---
*Signed ENF · engineered to industrial standards, phase by phase.*
