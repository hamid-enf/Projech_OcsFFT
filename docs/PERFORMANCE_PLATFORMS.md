# Performance Platforms — R253-b (ENF's three questions, researched honestly)

The questions (2026-10-01): (1) would a real GPU make rendering faster, and
what is the minimum card? (2) does changing the platform — WPF on newer .NET,
plain C#, C++/Qt, Java — change rendering performance? (3) how do Proteus and
Multisim render real-time without the problems we fight? Sources at the
bottom; every claim that came from a source is marked.

## 1. Would a GPU really help? Yes — but know WHAT it buys

**The honest diagnosis first:** the HD 530 is not too slow for this workload.
Our own rounds proved it: the chart draw is 6-13 ms in the healthy phase
(R251-k A/B — backend-independent), and the WebGL experiment showed that when
the GPU is kept busy, the same machine reaches fps 83 at 3 x 500 kS/s
(R251-r). The enemy is not fill rate — it is **power management**: the iGPU
downclocks when idle and a wake-up costs 300-700 ms, which is exactly our
fmax/dmax signature. Labcenter's own documentation confirms the road:
"integrated Intel graphics not recommended (may force GDI rendering mode)"
[Labcenter system requirements] — the commercial world hits the same wall.

**What a discrete card buys:**
- The power-management stall class collapses (discrete cards under display
  load hold their clocks; the aggressive idle-downclock behavior is mostly an
  iGPU power budget play).
- Headroom we do not need: our frames are min/max-decimated lines — a few
  thousand points. ANY modern GPU — even the weakest — is 10x overkill.
- A quieter GC/DWM environment (the compositor gets its own headroom).

**The minimum card (asked for):** the workload asks for driver maturity and
stable clocks, not compute. In order of pragmatism:
1. **Used GTX 1650 4GB** (~€50-70, 75 W, no power connector, mature driver,
   silent variants exist) — the pragmatic minimum and the sweet spot.
2. New: **RTX 3050 6GB** (~€140-160, 70 W, current driver support for years).
3. Cheapest new that is still sane: **GT 1030 GDDR5 / RX 6400** — fine for
   this app, but the 1650 used is better value. (Avoid the GT 1030 DDR4
   variant — crippled memory.)
- Avoid: Intel Arc A3xx on an older platform (driver maturity, wants
  Resizable BAR), any card that needs a PSU connector your machine lacks.

**The free experiment first:** the IGCC power settings fix (Maximum
Performance + Display Power Saving OFF) costs nothing and attacks the same
stall class. The card buys CERTAINTY, not a new capability — with the
two-channel law the iGPU's job also just got 33% lighter.

## 2. Platform migration — the honest ranking for THIS app

What we actually are: a **data pipeline + thin 2D line renderer** on Windows,
with the renderer isolated behind our own chart controls (the seam matters —
see the conclusion).

| Platform | Data pipeline | Rendering | Port cost | Verdict for us |
|---|---|---|---|---|
| **WPF on .NET 8 (from net472)** | faster (JIT, GC Gen0/1, Span; "night and day" for runtime+memory [reddit r/dotnet migration thread; medium migration guide]) | **same engine class** — WPF's retained-mode DWM-composited renderer is essentially unchanged; our driver/DWM stall class migrates with us | low-moderate (SciChart ships .NET 6+ builds; our code is plain C#) | **worth doing eventually for GC + memory + support; NOT a stall fix** — expect smaller GC pauses (our gen1 dips), ~0% on fmax |
| WinUI 3 | same runtime wins | newer composition stack, but immature tooling; SciChart parity absent | high (UI rewrite) | no |
| Avalonia | same runtime wins | its own Skia renderer (actually decent) — but no SciChart → chart layer rewrite | high | no |
| **C++ / Qt** | the ceiling (no GC, deterministic) | the scope-app gold standard — PulseView IS Qt C++ with O(log N) mips [sigrok/PulseView] | **total rewrite** (286 files, self-test culture, board protocol) | the performance ceiling exists, but our per-frame work is already tiny — C++ makes fast things faster; it does not fix driver stalls |
| Java (JavaFX/Swing) | GC pauses trade our Gen1 dips for Java GC pauses | custom painting is fast, charts weaker | total rewrite | no |

**The conclusion the table hides:** our architecture already put the answer in
place. The chart controls (SimpleLineChart / SimpleHeatmapChart /
DigitalLaneChart) are a SEAM — if the renderer ever must change, it changes
behind that seam without leaving C#. The data pipeline (the part .NET 8 speeds
up) is already measured per-phase by the census, and it is innocent
(tmax/rmax/smax all small). So: migrate to .NET 8 for the runtime and memory
when convenient — a weekend, not a rewrite — and expect the render stalls to
behave exactly as the WebGL experiment predicted: an environment question,
not a framework question.

## 3. How do Proteus and Multisim do real-time rendering "without problems"?

Four reasons, and none of them is magic:

1. **They walk the same GPU road.** Proteus ships three rendering modes —
   Windows GDI / OpenGL Hardware / Direct2D Hardware — and falls back to GDI
   when the card is weak [Proteus display options documentation]; Labcenter's
   requirements literally warn against integrated Intel graphics. Their
   "smooth" is the same DirectX/OpenGL path we ride; without a card they get
   the same slow GDI road.
2. **Their problem is smaller.** A simulator scope draws simulation-timestep
   data generated IN-PROCESS — no 1.5M samples/s wire, no rings, no OS
   scheduling against a real-time stream. We are doing the harder problem:
   our "simulator" is a real board across UDP.
3. **They decimate and nobody audits.** Their traces reduce to pixels per
   frame with no instrument-grade honesty requirement — a simulator may lose
   a glitch to decimation; an instrument may not (that is why our envelope is
   min/max, not decimation — the PicoScope law).
4. **Nobody measures their drops.** There is no census in Proteus; a 400 ms
   frame hitch during a sim is invisible to the user because the sim's own
   timestep absorbs it. We MEASURE every frame gap because we are building a
   measurement instrument — the watchdog that reports our stutters would
   report theirs too, if they had one.

**The one-sentence answer:** they are not better at rendering — they render
less, to a more forgiving audience, on the same GPU road; when the GPU is
missing they are SLOWER than us (GDI), and their own documentation admits it.

## Actionable outcomes (feed the roadmap)

1. FREE, now: the IGCC driver fix (already on the card) — attacks the stall
   class without hardware.
2. CHEAP, when wanted: a used GTX 1650 — certainty for the fps front.
3. FREE, a weekend: .NET 8 migration for the runtime/GC/memory wins — do it
   in a quiet round, expect no stall change (and re-run the census to prove
   it to ourselves).
4. The two-channel law (R253-a, shipped) already cut the iGPU's per-frame
   work by a third — the cheapest "GPU upgrade" we ever shipped.
5. The chart-control seam stays the law: any future renderer change happens
   behind SimpleLineChart/Heatmap/Lane, never inside the windows.

## Sources

- Labcenter (Proteus) system requirements + display options documentation (GDI/OpenGL/Direct2D modes; iGPU warning) — also recorded in docs/COMPETITOR_STUDY.md
- sigrok/PulseView (Qt C++, O(log N) mip rendering) — the C++ ceiling reference, docs/COMPETITOR_STUDY.md
- Microsoft Q&A + r/dotnet WPF .NET Framework → .NET 8 migration threads (runtime/GC/memory wins; WPF apps migrate "quite easy")
- Our own board rounds: R251-k (D3D9 A/B — the 6-13 ms healthy draw, backend-independent stalls), R251-r (WebGL load experiment — fps 83 under load), R251-s (2 x 100k clean at fps 38-46 — the evidence behind the two-channel law)
- PicoScope streaming-mode knowledge base (aggregation vs decimation — the instrument-grade honesty difference vs simulator scopes)
