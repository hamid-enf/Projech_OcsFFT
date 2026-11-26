# R24 implementation status — work in progress

The owner's goal is a genuinely new, block-oriented acquisition architecture,
not additional tuning of the legacy per-sample Scope pipeline. `report.txt` at
`5881df1` contains the R24 mandates. This file records what has actually been
implemented and tested; it is not an acceptance certificate.

## Implemented in this increment

- An isolated ENF2 raw-planar frame format with explicit u64 grid origin,
  stream and frame identity, rate/epoch, channel mask, count and exact gap
  records; invalid or unsupported wire formats are rejected.
- A transactional single-owner continuity ledger with separately accounted
  missing frame sequences, inferred exact-G grid gaps, and explicit grid gaps.
  Its initial and terminal positions must come from trustworthy negotiation or
  source witnesses; a TCP EOF is not a terminal witness.
- An ordered-source interface, a bounded reusable-buffer stream reader and a
  fail-closed ingress combining source and ledger. Test TCP loopback is real
  loopback, not a board TCP implementation.
- A portable C firmware header encoder with matching validation, and C-to-C#
  interoperability fixture. This is a helper; it is not connected to the
  current board, timers, DMA, lwIP, protocol handshake or Scope.
- A bounded 64-byte-aligned unmanaged raw-segment ring with single writer and
  pinned synchronous readers. An isolated pipeline joins the ordered source,
  wire ledger and store; if a target slot is pinned it retains one frame and
  refuses to read another until the caller retries. This is not a guarantee
  that an external producer cannot overflow upstream. Raw bytes are copied
  into fixed-size slots; there is no transport-to-segment zero-copy yet.
- A frame-local 64-sample integer reducer reusing the existing AVX2 kernels
  with scalar fallback and partial-tail handling. A cursor primitive advances
  all channels together and reports unavailable grid ranges, without claiming
  they are all display-only skips. Neither is yet wired to UI, a multilevel
  pyramid, FFT, trigger or recording.
- Synthetic tests and negative-control mutation tests; see the contract and
  `tools/FrameV2Probe` for scope and commands. No user acquisition recording
  is created by these tests.

## Not yet implemented / not demonstrated

No complete new Scope live path exists. The existing production Scope still
uses compatibility consumers, legacy rings/pump and old ENFS/UDP. The new
code is not selected by it. G0 is only as trustworthy as its eventual producer;
exact physical ADC G, independent clock handling, rate epoch time anchors,
terminal witness and device overload accounting still need design and actual
board validation. TCP session negotiation, reconnect, STOP and backpressure are
not implemented. No DMA or SDRAM ownership changed; Channel0 is reserved by
the owner and other channels cannot be assumed free. There is no deployed
zero-copy firmware path, ENFDEEP3, a zero-copy producer-to-pool adapter,
multicore multilevel reducer, cursor consumer migration, application capacity
benchmark, or SciChart startup change in this increment. None of R24's end-to-end acceptance gates
has passed and no GS/s performance or losslessness is claimed.

## Engineering constraints and corrections to R24

- A bounded store cannot guarantee continuous lossless acquisition if an
  uncontrollable producer runs longer than all available downstream capacity;
  it must stop safely where physically possible or explicitly record loss and
  incomplete capture. A slow display can skip without forcing a lossless
  recorder to skip, but a slow disk eventually exhausts finite buffers.
- Link bandwidth is not the sole limiting resource: CPU, RAM, PCIe, disk,
  protocol framing and source capabilities matter. A declared link rate is not
  measured end-to-end capacity. Reserve ratios, 8 GB/s per core, multi-core
  scaling and 2 GB/s recording must be measured on the specified system, not
  hard-coded as promises. A loss-free payload can still be physically invalid.
- Zero-copy at one layer cannot imply that the NIC, SDRAM, cache hierarchy,
  reducer and storage collectively generate only one DRAM read per byte. DMA
  locality, cache eviction, ownership, recording, packet layout, multi-reader
  access and bus architecture determine actual traffic.
- Fixed per-frame work still yields per-byte memory bandwidth costs; quadrupling
  a frame does not guarantee constant time for copy/transfer/reduction. Avoid
  per-sample conversion on the receive hot path, but benchmark complete work.
- A u64 G on the wire does not prove a physical count: independent ADC clocks,
  missed DMA wraps, unobserved triggers and aggregate K windows require honest
  representation and measured board-specific semantics.
- Tiered JIT switches, ReadyToRun, warm-up and blanket prewarming are hypotheses;
  compare controlled cold/warm trials before changing runtime policy. R23's
  dseq losses were not all in the first five seconds.
- 10–40 GS/s raw implies 10–40 GB/s per 8-bit channel before overhead, far
  above the current STM32 internal ADC and 100 Mbit/s Ethernet. Future hardware
  is required. No host has been measured for the claimed 1.5x capacity.

Continue implementation without asking the owner to perform incremental
hardware tests as a substitute for completing the architecture. Full validation
will still require actual target Windows machines, real board, transport and
recording devices after implementation, with explicit consent for recording.
