# STM32 LA RLE retention and wire seam probe

This compiles the actual `enf_stm32_port.c` against the repository's **fake** HAL; the wire case also links the real `ENF_LogicStreamPoll`, `ENF_LogicBlock`, and `ENF_EmitLogicStream` to a synthetic send callback. It is not an MCU, Cube link, network, hardware DMA, throughput, or zero-loss test.

Run with a new output directory **outside** the checkout:

```sh
python3 tools/LogicRleRetentionProbe/run_linux.py --out "$HOME/sessionwork/rle-retention-control"
python3 tools/LogicRleRetentionProbe/run_mutations.py --out "$HOME/sessionwork/rle-retention-mutants"
```

The control checks normally and with ASan/UBSan; it hashes the product and harness inputs before/after. An independent sample-event list checks 20,000 pseudo-random pushes, gaps, peeks and partial commits. Other cases fill all 65,536 queue entries with a nontrivial pattern, force cursor wrap, marker-adjacent equal values, saturated gap, and failed send/retry. The seven mutants must **compile** and fail their named assertion. The first, pre-fix baseline was 1 pass / 10 failures for the initial 11 checks; the expanded control is 20/0 queue and 6/0 actual wire-poll checks per build, plus 7/7 mutants.

The queue preserves already stored runs when its raw ring overruns or the queue fills, using two existing `run == 0` entries to carry a gap between runs. If capacity is exhausted, *new* samples can be dropped and counted after the preserved prefix; pending gaps are saturated at `UINT32_MAX`. A time/rate-derived raw-ring loss is still an **estimate**: modulo NDTR cannot detect unseen complete DMA laps, and the legacy wire does not label the estimate. No test can establish the exact physical drop count without an appropriate hardware counter/contract. STOP tail and total delivery remain separate open problems.
