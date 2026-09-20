# ENF OcsFFT — Manual Test Protocol

**ENF directive (2026-09-20, standing):** every time a manual test is asked
for, the request comes as a numbered card — exact steps, exact commands, the
EXPECTED result of each step, nothing else. Never a tangled wall of prose.
If a step's result differs from the expectation, report that step number
and what appeared instead.

## The self-test paste rule (ENF directive)

- `Failed: 0` → reply only "green <passed>/0".
- Failures → copy ONLY the `FAILURES (...)` block at the end of the log
  (between the last two `====` separator lines) and paste that back.
  Never paste the full log — it wastes tokens.

## Current card — R116d (SCPI console smoke, ~1 minute)

| # | Action | Expected |
|---|--------|----------|
| 1 | Tools → Run self-test…, wait for the end | `Failed: 0` (green 1217/0) — or paste the FAILURES block |
| 2 | View → SCPI Console… | the console opens, scope window appears |
| 3 | type `ACQuire:SRATe 2.5E6` + Enter | `(no response)`, no error line |
| 4 | type `ACQuire:SRATe?` + Enter | `2500000` |
| 5 | type `ACQuire:RUN` + Enter | `(no response)`; the scope starts running |
| 6 | wait ~2 s, type `MEAS:VOLT:DC? CH1` + Enter | a number near 0 (NOT 9.91E+307) |
| 7 | type `ACQuire:STOP` + Enter | `(no response)`; the scope stops |
| 8 | close the console | — |

If every row matches, reply: "card R116d OK". If a row differs, reply the
row number + what you saw.
