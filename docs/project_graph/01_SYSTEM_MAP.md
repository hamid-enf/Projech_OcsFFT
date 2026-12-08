<!-- GENERATED FILE - DO NOT EDIT BY HAND.
     Produced by tools/build_project_graph.py (v1.0.0).
     Regenerate:  python3 tools/build_project_graph.py
     The battery check `check_r708_project_graph_fresh` fails if this
     file stops matching the tree. Edit the generator, not the output. -->

# ENF OcsFFT - System Map

One picture of the whole product: a bench instrument whose hardware,
firmware, desktop application and verification suite all live in this
repository. Every number on this page is read out of the tree by
`tools/build_project_graph.py`.

## 1. The spine

```text
  probe tip
      |
      v
  [ HARDWARE ]      STM32H743IITx - 26 peripherals, 78 assigned pins
      |             analog front end, digital lanes, DAC/PWM out
      v
  [ FIRMWARE ]      14 .c / 3 .h (non-test), portable C99 core + STM32 port
      |
      v
  [ WIRE ]          ENF-CTL: 32 commands over a 12-byte framed packet
      |             ENF-STREAM: UDP datagrams, payload ceiling in 04_
      v
  [ TRANSPORT ]     OcsFFT.Transport - serial and board transport components
      |
      v
  [ CORE ]          OcsFFT.Core - DSP, decoders, acquisition, capture files. No WPF UI.
      |
      v
  [ CHARTING ]      OcsFFT.Charting and native controls - display components
      |
      v
  [ APP ]           OcsFFT.App - the WPF workbench, 56 views
```

This is an approximate structural map, not proof of runtime wiring or
hardware throughput. Live acquisition uses PlanarLiveSession and
PlanarAcquisitionStore; see [the acquisition handoff](../ACQUISITION_HANDOFF_FA.md).

## 2. Scale, measured

| Area | Tracked files | Lines | Largest extensions |
|---|---:|---:|---|
| Desktop solution (C# / WPF) | 966 | 533,059 | cs x886, xaml x58, csproj x8, enfcap x4 |
| Embedded firmware (C99) | 54 | 41,817 | c x19, h x16, ld x7, md x4 |
| FFTA DSP library (C99, first-party) | 141 | 27,449 | c x69, h x52, md x10, py x4 |
| Bundled native libraries (CMSIS-DSP, CMSIS-Core, AcqKernel) | 754 | 361,785 | c x648, h x99, (none) x2, md x2 |
| Verification tooling (Python + probes) | 1,757 | 358,383 | py x1085, cs x419, md x111, csproj x66 |
| Python capture SDK | 5 | 1,544 | py x4, md x1 |
| Engineering documentation | 507 | 123,545 | md x427, log x46, png x11, enflab x6 |
| Continuous integration | 1 | 336 | yml x1 |
| Repository root | 55 | 61,863 | txt x34, zip x7, md x4, (none) x3 |

**Total tracked files: 4,240.**

> Line counts exclude the 10 files this generator writes into
> `docs/project_graph/`. A map that measures its own output never
> converges: the JSON's size would feed the docs total, which would
> change the JSON. The files are still counted; their lines are not.

## 3. Assembly dependency DAG

| Assembly | References |
|---|---|
| OcsFFT.App | OcsFFT.Charting, OcsFFT.Charting.Native, OcsFFT.Core, OcsFFT.Licensing, OcsFFT.Transport |
| OcsFFT.App.Planar.Tests | OcsFFT.App |
| OcsFFT.Charting | OcsFFT.Charting.Native, OcsFFT.Core |
| OcsFFT.Charting.Native | - |
| OcsFFT.Core | - |
| OcsFFT.Core.Tests | OcsFFT.Core, OcsFFT.Licensing, OcsFFT.Transport |
| OcsFFT.Licensing | OcsFFT.Core |
| OcsFFT.Transport | OcsFFT.Core |

No cycle may exist in that table. `OcsFFT.Core` references nothing
in-solution by design: it is the layer every other assembly is allowed
to depend on, and the layer that may depend on nobody.

## 4. Where the verification lives

| Gate | Size | What it proves |
|---|---|---|
| mirror corpus (`tools/mirrors/`) | 452 files, 157 named by the battery | one executable spec per shipped round |
| static battery (`tools/static_checks.py`) | 346 checks | structural laws over the tree; runs the wired mirrors |
| in-product self-test | SelfTestCases.cs | runs on the real build, against golden captures |
| firmware batteries (`firmware/enf/tests/`) | 8 files | the C core compiled and run on the host |

## 5. Reading order for a new agent

1. `MEMORY.md` - the laws. Read before editing anything.
2. This file - where the pieces are.
3. `02_SOFTWARE_GRAPH.md` or `03_HARDWARE_GRAPH.md` - your half.
4. `04_INTERFACES_AND_FORMATS.md` - whenever you cross a boundary.
5. `05_VERIFICATION_MAP.md` - before you claim something works.
6. `GAPS_AND_DEBT.md` - what is known missing, so you do not re-report it.
