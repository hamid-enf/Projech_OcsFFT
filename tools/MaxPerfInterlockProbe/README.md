# MAXPERF competing-output interlock — synthetic firmware probe

This builds the **actual portable ENF C sources** with fake engines, fake
DAC/PWM/logic callbacks and a captured TX buffer. It is not an ARM link, a
Windows application test, or a board/physical quiescence measurement. The
fixture opts into two fake pattern-capable PWM descriptors; normal ADC wire
probes retain their original descriptor table. Successful callbacks only model
their return value, not the real electrical state.

```sh
python3 tools/MaxPerfInterlockProbe/run_linux.py \
  --out "$HOME/sessionwork/maxperf-interlock-fresh"
```

The output must be a NEW directory outside the checkout. GCC normal and
ASan/UBSan builds must both pass. Each listed mutation must compile and cause
its **named behavioral assertion**; compiler/setup errors and missing
witnesses are not counted. Input hashes before and after testing are recorded.

For a same-fixture historical baseline (Bash, GNU `git`, `tar`, `gcc`), use a
fresh scratch path and the R526 commit, not a branch switch:

```sh
B="$HOME/sessionwork/maxperf-before-r527-fresh"
mkdir -p "$B/tree"
git archive ee12b34 firmware/enf | tar -x -C "$B/tree"
F="$B/tree/firmware/enf"
gcc -std=c99 -Wall -Wextra -Werror -O2 -DENF_INTERLOCK_PATTERN_BOARD -I"$F" \
  "$F"/{enf_crc.c,enf_config.c,enf_pack.c,enf_stream.c,enf_ctl.c,enf_device.c,enf_fft.c,enf_dac.c,enf_pwm.c,enf_logic.c} \
  tools/MaxPerfInterlockProbe/interlock_test.c -Wl,--wrap=ENF_RawAdcPack -lm -o "$B/baseline"
"$B/baseline"  # deliberately exits 1; old firmware lacks the new latch
```

The assertion set covers legacy and packed ADC START, direct and wire DAC and
PWM plan/data/sync, non-DMA static PWM, optional STOP, failed/missing output
callbacks, sticky output fault, finite/live LA ARM, preservation of the ADC
frozen tail/EOS after an output failure, and callback failure in ordinary
DAC reconfiguration/apply/STOP and PWM apply/STOP. It also exercises a held
PWM pattern subsequently hidden by a new upload, an incomplete held plan,
same/other-output replacement, sync and static retune. During ordinary
MAXPERF, an idle incomplete upload stays staged; held/running hardware is
stopped before enabling the mode. Output failure blocks new acquisitions and
DMA-output operations; best-effort STOP remains available. The latch is
cleared only by a **complete device AND port reset**; a new software object,
reconnect or successful STOP alone does not establish a hardware reset.

Important limitations: the real STM32 `port_dac_stop` and `pat_halt_slot`
currently ignore HAL stop/abort results, `logic_maxperf` and `logic_stop` are
void, and the port can have resources not represented in the portable state.
An ACK or a fake callback returning zero is not proof that physical DMA,
timers, GPIO, test tones, or an in-flight ADC conversion stopped. Static PWM
as a board-only stimulus is allowed in ordinary MAXPERF by software policy,
not physically certified. STOP late packets, hardware rates/loss/cache and
LA >1 MS/s remain open. Test actual board firmware and reset behavior only in
a controlled environment; do not infer zero loss from this probe.
