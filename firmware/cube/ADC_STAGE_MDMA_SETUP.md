# ADC-stage MDMA: ownership and integration (not yet enabled for this board)

**The project owner has reserved MDMA Channel0 for the existing SDRAM/stream
path. Do not reconfigure it, bind an ENF stage handle to it, change its IRQ
handler, or use it for this feature.** Channels 1–3 are not assumed free.
The correct handles can only be selected after auditing the complete actual
Cube project, active users, initialization, interrupt routing and lifetime.
This document does not assign any other channel.

The optional ENF ADC staging path is compiled out unless
`ENF_ADC_STAGE_USE_MDMA` is defined. With it compiled out the existing CPU
copy path remains active; its throughput and loss behavior must still be
measured. When enabled, all three explicit compiler definitions
`ENF_ADC_MDMA_HANDLE_CH1`, `ENF_ADC_MDMA_HANDLE_CH2`, and
`ENF_ADC_MDMA_HANDLE_CH3` are mandatory and must name **exclusively owned**
Cube-generated `MDMA_HandleTypeDef` symbols. No handle defaults exist. Without
all three definitions, firmware compilation intentionally fails. Do not set
them until their ownership has been established; syntax examples naming
unverified physical channels are intentionally omitted.

## CubeIDE build error: missing handle mapping

If the build reports `ADC stage MDMA requires three explicit, exclusively
owned handles`, then `ENF_ADC_STAGE_USE_MDMA` is defined for that compilation
but at least one of the three mappings is absent. This is an intentional
fail-closed ownership check, not a missing include or a reason to restore the
former Channel0 default.

For a **temporary CPU-copy build only**, find and remove the definition of
`ENF_ADC_STAGE_USE_MDMA` from the active CubeIDE build configuration (Project
Properties → C/C++ Build → Settings → MCU GCC Compiler → Preprocessor →
Defined symbols), or from whichever project header/build flag defines it.
Inspect the actual compiler command for `-DENF_ADC_STAGE_USE_MDMA` if necessary;
check Debug and Release separately, and rebuild the project. Do not replace it
with `ENF_ADC_STAGE_USE_MDMA=0`: this feature uses `#if defined`, so defining
it to zero still enables the feature. This workaround restores the old CPU
stage path; it does not implement R24's no-CPU-copy path or establish its
throughput and loss characteristics.

To enable MDMA instead, first audit the actual Cube project and prove exclusive
ownership, initialization, and IRQ routing for three suitable handles. Then
supply `ENF_ADC_MDMA_HANDLE_CH1`, `ENF_ADC_MDMA_HANDLE_CH2`, and
`ENF_ADC_MDMA_HANDLE_CH3` as the corresponding handle symbol names. Do not
assign Channel0 or guess that any other channel is free. The `.ioc` tracked in
this repository does not establish ownership of the live project on the bench.

A `TCP_SND_QUEUELEN` redefinition warning is a separate lwIP configuration
issue. The compiler message before “previous definition” identifies the
second definition; inspect both that location and the generated
`LWIP/Target/lwipopts.h` together. Keep a single intentional project setting,
accounting for Cube regeneration and the actual lwIP memory configuration;
do not guess a replacement value from a partial log. The warning alone is not
the MDMA `#error`. The bench's generated files are not in this checkout.

ENF validates every handle before installing any stage callbacks. It rejects
`MDMA_Channel0` even if a different handle name aliases that peripheral, and
rejects duplicate handles/peripheral instances. START diagnostics `MDMA_MODE`
and `MDMA_CFG_CH1..3` report availability and per-handle configuration masks:
`0x4000` denotes reserved Channel0 and `0x8000` an alias. Validation does not
prove the channels are unowned elsewhere; that must be established externally.
Handles and instances must not be reassigned while stage transfers may exist.
At begin, callback chaining and abort there are additional reserved-instance
checks; a changed/unknown active peripheral causes failure rather than an
attempt to abort Channel0. A failed abort or HAL error remains latched until
full initialization. Never infer exact physical sampling from these checks.

For a future authorized integration, stage handles must be software-triggered,
block-transfer, high/very-high priority, little-endian, 16-bit source and
destination increments and data sizes, right-aligned, supported bursts and
valid transfer lengths. The IRQ must dispatch each authorized handle, and
MDMA initialization must precede ENF initialization. Preserve the owner's
other MDMA IRQ handling and SDRAM configuration. Cache-line alignment,
coherence, source retention/lap accounting, DMA and ETH contention and safe
STOP must be validated on the real board. Do not apply configuration changes
or IRQ priorities merely because the fake-HAL tests pass.

`firmware/enf/tests/run_mdma_host.sh` exercises both the compiled-out build and
explicit fake handle mapping, reserved/aliased rejection, callback preservation,
CPU fallback and fake transfer behavior, including ASan/UBSan. It is not a
Cube build, bus timing, cache, interrupt or physical acquisition test.
The protocol V2 work and the scatter/gather helper are not yet integrated with
this optional stage path or an ETH DMA/zero-copy transmitter.
