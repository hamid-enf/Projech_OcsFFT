# Phase 1 Acceptance Report — Serial Console (C# port)

> **این گزارش برای تست عملی شماست.** برنامه را بیلد کنید، این چک‌لیست را مو‌به‌مو اجرا کنید و نتیجه (pass/fail + توضیح خطا) را به سشن بعدی بدهید. اگر همه سبز بود، فاز ۱ رسماً بسته می‌شود و فاز ۲ (بررسی عمیق SciChart + اسکن ۲۰-۳۰ رقیب) شروع می‌شود.

**Build:** `OcsFFT_Solution/OcsFFT.sln` → VS2022 → F5 (راهنمای کامل: [`../BUILD.md`](../BUILD.md))
**Test suite:** `tests/run-tests.bat` — انتظار: همه `[PASS]` و `Failed: 0`

---

## A. Build & smoke

| # | Check | Expected |
| --- | --- | --- |
| A1 | Solution builds (Debug, AnyCPU) | 0 errors |
| A2 | Test suite runs | `Failed: 0`, exit code 0 |
| A3 | App launches | Window "ENF OcsFFT — Serial Console" opens in dark theme; banner "Development build — every feature unlocked" visible |
| A4 | Status bar shows | `Disconnected` · RX/TX counters · `Profile: Default` · badge `PRO · dev` |
| A5 | Command panel | 20 blank "Command 1..20" buttons in 2 columns |

## B. Terminal & capture

| # | Check | Expected |
| --- | --- | --- |
| B1 | Connect to a device (e.g. 115200 8N1) | Green dot, "Connected · COMx · 115200 · 8-N-1", INFO line in terminal |
| B2 | Receive data | RX text cyan; auto-scroll follows |
| B3 | Scroll up while receiving | Auto-scroll pauses; scroll back down → resumes |
| B4 | Timestamps toggle | Prefix `HH:mm:ss.fff` at **line starts only**, not mid-sentence |
| B5 | Hex mode | Output re-renders as `41 42 …`; Hex+ASCII shows classic hexdump |
| B6 | Mode toggle keeps history | Switching ASCII↔Hex↔Both re-renders the same captured data |
| B7 | Clear (Ctrl+L) | Terminal empties (capture too) |
| B8 | Buffer label | Grows with data; matches config buffer size after settings change |
| B9 | Save TXT / CSV / BIN | Files contain the full captured session (not just visible lines) |
| B10 | Copy / Copy all / Select all | Clipboard gets the text |

## C. Sending

| # | Check | Expected |
| --- | --- | --- |
| C1 | Type + Enter | Sent; amber TX echo appears; input clears |
| C2 | Shift+Enter | Newline inserted, not sent |
| C3 | HEX send (`48 65` + HEX ✓) | Raw bytes on wire (verify with echo device) |
| C4 | Invalid hex (`4G`) | Friendly message, nothing sent |
| C5 | Line endings None/LF/CR/CRLF | Terminator applied (scope/logic analyzer shows it) |
| C6 | ↑/↓ history | Walks history; ↓ returns to draft; duplicates collapse to top |
| C7 | History dropdown (▾) | Last 25 sends listed; click refills the input |

## D. Command buttons

| # | Check | Expected |
| --- | --- | --- |
| D1 | + Add → fill name/command → OK | Button appears at the end |
| D2 | Click button | Sends once; flashes; TX echo |
| D3 | Ctrl+Click / right-click → Edit | Editor opens with all fields |
| D4 | Per-button line ending (Inherit vs CRLF) | Override wins over global |
| D5 | Duplicate / Delete / Move up/down | Works; delete asks for confirmation |
| D6 | Colour pick | Button keeps readable text colour (black/white by luminance) |
| D7 | Auto-repeat toggle (e.g. 500 ms) | Repeating state (thick amber border); keeps firing; one click toggles off |
| D8 | Ctrl+Shift+S / "✕ All" | All auto-repeats stop |
| D9 | Disabled button | Greyed; click shows notice instead of sending |
| D10 | Columns combo (1–8) | Grid reflows; survives restart |

## E. Profiles

| # | Check | Expected |
| --- | --- | --- |
| E1 | Profiles menu lists profiles with ● on active | ✔ |
| E2 | New / Rename / Duplicate / Delete | All work; last profile cannot be deleted |
| E3 | Switch profile | Buttons + send history swap; status bar name updates |
| E4 | Import / Export (.json) | Round-trips buttons and history |
| E5 | Free-tier gates (temporary!) | Tools→Settings→Licensing: uncheck dev unlock → adding >8 buttons or >1 auto-repeat or >3 profiles shows the PRO notice; re-check restores everything |

## F. Robustness

| # | Check | Expected |
| --- | --- | --- |
| F1 | Connect while port busy (open in another app) | Friendly error, app stays alive |
| F2 | Unplug USB while connected | "Connection lost… unplugged" message; clean disconnect state |
| F3 | Flood test (device at 921600+ for 30 s) | UI stays responsive; no unbounded memory; if drops occur they are counted in the status bar |
| F4 | Kill config.json mid-run / corrupt it | Next start: quarantine notice + defaults or .bak restore |
| F5 | Restart app | Everything persists: port/baud, buttons, profiles, theme, window size |
| F6 | Themes | Dark/Light switch live; terminal re-renders with correct colours |
| F7 | Logs | Tools→Open logs folder: daily file exists with connect/disconnect events |

## G. Licensing foundation (verification of the base)

| # | Check | Expected |
| --- | --- | --- |
| G1 | Dev banner visible while dev-unlocked; dismissable | ✔ |
| G2 | About dialog shows edition + "development unlock active" | ✔ |
| G3 | With dev unlock OFF and no licence → edition FREE, serial console still fully usable (core) | ✔ |

---

## Result template (fill and hand back)

```
Date:
Build: OK / errors: <paste>
Tests: Passed X / Failed Y — <paste failures>
Checklist: A…G — failures: <ids + notes>
Overall: Phase 1 ACCEPTED / needs fixes (list)
```

**بعد از پذیرش فاز ۱ → شروع فاز ۲:** بررسی عمیق SciChart v8 + اسکن ۲۰–۳۰ محصول مشابه (لیست اولیه در `docs/research/COMPETITOR_SCAN.md`) + پروژه‌ی دودی چارت با داده‌ی ۱ مگاهرتز.
