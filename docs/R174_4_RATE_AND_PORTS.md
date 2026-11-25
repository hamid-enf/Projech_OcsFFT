# R174.4 — the analyzer's rate is the user's, and the lanes know their port (0.1.281)

## 1. The rate

His bench saw one duration for every depth. The depth was fixed first
(R174.1), but a record's **length is depth ÷ rate**, and the analyzer had the
rate compiled in at 1 MS/s. It is a control now, in the capture deck:

| offered | why |
|---|---|
| 1 MS/s (default), 2, 5, 10 MS/s | the fast end — a 10 MS/s capture sees a 100 ns edge |
| 500, 200, 100, 50, 10 kS/s, 1 kS/s | the slow end — 10 000 samples at 1 kS/s is **10 s** |

The five depths and the ten rates are the two axes of one table, and the
readout states the cell: `10,000 samples · 0.0 MB · 10.000 ms at 1 MHz`.

Three honest consequences, all wired:

* **Live**: the rate is fixed while the record is running (a record is not
  re-labelled mid-flight) — a change is refused by name and the combo snaps
  back;
* **the decoders**: every option that reads `Fs` (a UART's samples-per-bit,
  the demo frames, the markers' snap) now follows the chosen rate — one
  property, not a constant sprinkled around;
* **the Lanes page**: a µs width is a TIME; its sample count is re-derived at
  the new rate (10 µs is 10 samples at 1 MS/s, 1 sample at 100 kS/s).

## 2. The ports

His words: «این ۷ تا رو یه پورت، اون ۵ تا رو یه پورت». The Lanes page now has
port headers, and the groups are the wire's own granularity:

* **PORT H — PH8..PH15 (D0..D7)**: one DMA group;
* **PORT D — PD2..PD7 (D8..D13)**: one DMA group; PD0/PD1 are the SDRAM's
  and are never touched;
* **NOT ON THIS BOARD**: D14/D15 — this port reads fourteen lanes.

The trigger strip is built for the **fourteen real lanes** only (it used to
offer sixteen qualifiers, two of which could never be honoured) and carries
`H:` / `D:` group marks.

## Proof in this tree

* `mirror_r174_4_rate_and_ports.py` — **11/11**: every offered rate is inside
  the board's window; the default is 1 MS/s; 10 k samples are 10 ms at 1 MS/s
  and 100 ms at 100 kS/s; the whole depth×rate table is monotone; his 32 ms
  was the old 32 768-sample tail; the port map; fourteen lanes; the trigger
  strip's count; the live refusal; the µs width at two rates.
* Core self-test: three cards (the rate window, the depth→time law, the lane
  map).
* `static_checks.py`: the combo, the state-not-constant, the live refusal, the
  port headers, the census-bounded strip.
