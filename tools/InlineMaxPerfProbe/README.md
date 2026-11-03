# Inline MAXPERF and observed STOP: reproducible fake-port tests

```sh
python3 tools/InlineMaxPerfProbe/run_linux.py --out "$HOME/sessionwork/inline-maxperf-fresh"
python3 tools/AdcStopDrainProbe/run_linux.py --out "$HOME/sessionwork/stop-drain-fresh"
bash firmware/enf/tests/run.sh
```

Output directories must be new and outside the checkout. The first runner
compiles the product control, logic and stream C with fake engine/port/TX;
normal and ASan/UBSan, then 16 compilable mutants with named behavioral
witnesses. The same 23-assertion fixture on committed R524 firmware produced
**8 passed / 15 failed**, versus **23/0** after R525. A baseline can be
reproduced by extracting `git archive cb9fa8d firmware/enf` to a disposable
directory, copying this fixture plus `tools/AdcStopDrainProbe/stop_test.c`
and `tools/AdcWireProbe/firmware_wire.c` alongside, and compiling the sources
and flags in `run_linux.py` against that extracted firmware. No `git checkout`
or branch change is needed.

The fixture checks validated-before-side-effect transactions, both inline
mode transitions, DAC/PWM/armed-LA callbacks, freeze failure and sticky BUSY,
ordinary LA after a fault, retry idempotence, legacy no-freeze fallback, EOS
submission order and exact frozen RAW14 packed two-channel contents. Direct
`ENF_LogicCommand` now refuses a MAXPERF **transition** with `ENF_ST_ORDER`;
use the CTL dispatcher for that transition. Same-mode direct configuration is
unchanged. Input hashes and each build/run log are written to the output.

The separately re-run STOP drain fixtures report **107/0 portable**, **41/0
STM32-port plus fake HAL**, and **23/23** mutants; the old inline fault mutant
now disables both layered fault guards. Removing one guard alone is not a
behavioral kill. All totals are synthetic. The physical ADC tail, in-flight
conversion, hidden DMA laps, network delivery, HAL, output hardware, and board
rates are not proven. Legacy ports still flush before engine stop and can miss
their physical tail. `logic_maxperf`/`logic_stop` are `void` callbacks; DAC
and pattern stop return codes are currently ignored in this transition, so
an ACK is not proof of quiescence. Competing engines can also be restarted by
other command paths; that interlock needs separate work.
