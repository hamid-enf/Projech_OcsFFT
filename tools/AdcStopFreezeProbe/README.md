# STM32 STOP observed-prefix probe

```sh
python3 tools/AdcStopFreezeProbe/run_linux.py --out "$HOME/sessionwork/stop-freeze-fresh"
```

`--out` must be new and outside the checkout. The program compiles the actual
STM32 adapter with its fake HAL: normal `-Wall -Wextra -Werror`, plus
ASan/UBSan. It exercises independent/shared timers, direct/staged capture,
all three channels, sample identity, 64-bit wrap past `UINT32_MAX`, an
already-observed ring-overwrite report, and timer stop *before* invalidation
and staging. Linker wrappers verify the stop order and exactly three fake DMA
aborts. Twelve isolated mutants must compile and trigger the named assertion;
compiler/setup failures do not count. A source SHA-256 manifest and per-build
and mutant logs are written to scratch.

The additional fake post-snapshot conversion is **intentionally not claimed
as observed**. Real ADC/DMA may complete after the sampled NDTR, an entire DMA
lap between polls is invisible, and HAL error, cache behavior, board pacing and
host/network drain are not proven. R523's optional portable hook consumes the
observed prefix and refuses a HAL/stale-cursor fault; legacy ports retain their
old ordering. See [the combined portable+port probe](../AdcStopDrainProbe/README.md).
Neither model proves end-to-end STOP or zero loss.
