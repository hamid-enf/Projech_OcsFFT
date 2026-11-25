# Configured-session ADC format integrity (R282.504)

`enf_stream.c:fmt_code` specifies the legacy wire format per transfer mode.
Previously `EnfDevice` accepted any structurally valid format for a configured
SID. For example, an I16 packet in SUM mode was committed by the parser but
`EnfDevice` looked for SUM windows, emitted no frame and discarded the data;
the reverse mismatch had the analogous problem. This is a synthetic
reproduction, **not** a claim that a physical board emitted a wrong format.

After a successful START and verified SET echo, the device-owned legacy parser
requires RAW = I8 **or** I16, SKIP = I16, MINMAX = 2, AVG = 3, RMS = 5 and
SUM = 6. It rejects an incompatible *data* packet transactionally, including
staged events and dseq, increments `MalformedDatagrams`, and marks the active
axis estimated. RAW retains historically permitted I8/I16 switching regardless
of configured resolution; packed RAW is separately negotiated. Event-only
packets, other SIDs, and a standalone/grid-only parser are not newly constrained.
There is no protocol change, retry promise, data recovery, or zero-loss claim.
If deployed older firmware violates its documented mode mapping, it will now be
rejected: investigate/version that firmware rather than silently reinterpret it.

The fake board exercises all 29 unexpected combinations, atomic event handling,
same-sequence synthetic recovery, RAW format changes, other SID, event-only,
standalone parsing and reconfigure. Original baseline **6 passed / 58 failed**
(before adding two START-reconfigure controls); final **66/0**. Seven compiled
behavioral mutations must trip named failures. Positive sender compatibility
comes separately from `AdcGridIntegrityProbe` actual portable C sender with mock
engine/TX, including 36 mode/resolution/mask combinations; it is not a board.

```sh
T="$HOME/.cache/ocsfft-lab-tools"; D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"; R="$T/refs/v4.7.2"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
CORE="$HOME/sessionwork/new-core"; O="$HOME/sessionwork/new-format-probe"
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$R" --out "$CORE"
python3 tools/AdcSessionFormatProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$R" --core-dir "$CORE" --out "$O"
python3 tools/AdcSessionFormatProbe/run_mutations.py --dotnet "$D" --csc "$C" --refs "$R" --core-dir "$CORE" --out "$HOME/sessionwork/new-format-mutants"
```

Windows/.NET Framework, the real firmware, board, loss and STOP are not covered.
