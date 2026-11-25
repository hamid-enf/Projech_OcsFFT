# H743 ADC 8-bit START: revision/readback regression

A reported `START refused: status 0x03` is real board evidence, but 0x03
alone does not identify an internal step or the installed firmware. This probe
checks one reproducible source defect, not the board itself.

`projeh_ocs_fft_v0.21.zip` (SHA-256
`032fb4d30ab2ee83a96dfc8261b0c5d2b7abf81a79ce462af6c1fb098c01bc87`)
contains a Cube project configured for `STM32H743xx`. Its
`Drivers/STM32H7xx_HAL_Driver/Inc/stm32h7xx_ll_adc.h` retains the public
`ADC_RESOLUTION_8B` field at `100` for H743 Rev.Y, while
`Drivers/STM32H7xx_HAL_Driver/Src/stm32h7xx_hal_adc.c` writes `111` when
`HAL_GetREVID() > REV_ID_Y`. The older adapter compared the physical field
with `100` unconditionally and thus rejected the simulated newer revision.
The fixed adapter mirrors the HAL condition and still rejects a genuinely
wrong register field. The actual silicon revision, flashed firmware, HAL
version and failure step on the user's board remain unobserved.

Run from the checkout root with a C99 compiler:

```sh
sh firmware/enf/tests/run.sh
W="$(mktemp -d "$HOME/adc-revision.XXXXXXXX")"
python3 tools/AdcRevisionProbe/run_mutations.py --out "$W/mutations"
```

The port stub models Rev.Y and a revision above Y for all five ADC resolutions
and checks corrupted 8-bit register readback on both. The baseline with the
old comparison and the corrected revision-aware stub was **198/199**; the
fixed adapter and stub were **199/199** in both normal and ASan/UBSan runs.
The rest of that run included firmware-host **288/288** normal/sanitized and
FFTA parity **27/27** portable/CMSIS-host. Four targeted source mutations
must each compile and fail their specific assertion; a compile failure or
missing output is a setup error, not a detected mutant. Check the sanitizer
lines instead of assuming they ran: `run.sh` reports an explicit SKIP if the
compiler cannot build them.

The runtime model is based on the bundled HAL; it does **not** execute that
HAL, build for ARM, flash firmware, or sample a physical ADC. An additional
syntax-only host compile of the adapter's extracted two resolution helpers
against the actual Cube H743 headers is useful but is not a full firmware
build. Rebuild and flash the corrected adapter only using the owner's normal
firmware workflow, then verify the board separately. A PC-only build cannot
change already-flashed STM32 code. Do not silently substitute another ADC
resolution or weaken the readback to make the status disappear.
