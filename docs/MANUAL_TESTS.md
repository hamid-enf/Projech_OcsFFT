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

## Current card — R121 (E3.3 core: self-test only)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… | `Failed: 0` → reply "green 1319/0" (or paste the FAILURES block) |

## Open card — R118 (2.5 UI: pattern search + auto-detect, ~2 minutes)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… | `Failed: 0` → reply "green 1241/0" |
| 2 | Workbench → Logic Analyzer | the LA window opens |
| 3 | Source = "UART demo ('ENF' D0 / 'OCS' D1)" → Capture | lanes appear; hint silent |
| 4 | Click **Auto-detect** | hint: "Auto-detect: UART on D0: ~… baud … — decoder mapping applied; press Decode." |
| 5 | Press **Decode** | rows appear (E N F / O C S bytes) |
| 6 | Pattern box: `ENF` + Enter | SearchStatus "1/1 @ …s D0"; the row is selected; the chart zooms to it |
| 7 | Pattern box: `45 4E 46` + Enter | the same match (hex == text) |
| 8 | Pattern box: `ZZ` + Enter | "0 matches" (read as text, honestly absent) |
| 9 | Source = "SPI demo (…)" → Capture → **Auto-detect** | hint: an SPI guess (CLK/CS/data) + mapping applied |

If every row matches, reply "card R118 OK"; otherwise the row number + what you saw.

## Previous card — R116d (SCPI console smoke, ~1 minute)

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
