# Experimental SPI sample-stream reference

This is a **host-side C reference and test tool only**. It is not compiled into
`firmware/enf`, does not add a board capability, wire message, negotiated schema,
or hardware decoder, and must not be flashed. `SPI_REFERENCE_SCHEMA` labels
this in-process experiment; it is not a product protocol version.

## What the prototype does

- Decodes observed digital sample words for CPOL/CPHA 0–3, MSB/LSB first,
  1–32-bit words, either/both data lanes and optional active-high/low CS.
- Carries observed first/last sample indices, the observed assertion index when
  known, width and uncertainty flags. Unknown alignment and simultaneous sampled
  changes stay uncertain. Index is a sample coordinate, **not a bit-boundary
  estimate, an independent clock measurement, or proof of physical timing**.
- Accepts bounded chunks. A full output buffer returns `SPI_REF_BACKPRESSURE`
  *before* consuming the affected input sample; caller retries that sample with
  enough output slots. A simultaneous duplex event is not split. This is only
  an API property: if hardware DMA continues and the caller cannot retain its
  unread samples, upstream data can still be lost.
- Refuses an undeclared discontinuity. A declared seam invalidates partial-word
  state and waits for an observed CS reassertion when CS exists; without CS it
  conservatively remains unable to recover alignment. The header describes the
  pointer/non-overlap and index contracts. Buffers and pointers remain the
  caller's responsibility; no allocator or board scheduler is included.

## Reproduce the synthetic comparison

Build the current Core with `tools/net472_compile_probe.py` first. With the
existing isolated .NET 3.1 SDK/runtime and OpenSSL 1.1 lab toolchain:

```sh
export T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 tools/SpiOffloadPrototype/run_linux.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --runtime-dir "$T/sdk/shared/Microsoft.NETCore.App/3.1.2" \
  --core-dir "$HOME/sessionwork/CORE" --out "$HOME/sessionwork/NEW-SPI-RUN"
```

Replace `CORE` with the **actual fresh Core output directory** and choose a new,
nonexistent output directory. The runner builds the C driver and API checks,
runs ASan/UBSan, compares C records with the real C# `SpiDecoder`, and checks
112 mode/width/order/CS combinations against independently constructed word
values and sample edges. Long transactions, seams, bounded output retries, and
random sampled transitions are synthetic. Host wall-clock includes I/O and is
not MCU throughput or an acceptance deadline.

## Before any real firmware/host offload

A separately reviewed protocol needs explicit version/capability negotiation,
supported pins/groups, mode/word/order/CS limits, event framing, sample-index
width and timebase, configuration/run identity, sequence and missing-range
reporting, bounded buffering, counters, stop/flush and reboot semantics. Unknown
or unsupported versions must fall back to raw host decoding without relabeling
synthetic results as capture. The current board exposes only the connected
Port H lines; do not turn Port D or unconnected pins into captured data while
retaining the software's 16-line model for future hardware.

Prototype/host parity is not sufficient: validate exact wire vectors and
corruption handling, sustained and burst capacity on the actual board, raw
retention under saturation, physical SCLK/data timing and sampling adequacy,
continuity/end-of-stream loss, recovery and downgrade behavior. C records do
not yet establish native chart bit-guide parity or an authenticated transport.
