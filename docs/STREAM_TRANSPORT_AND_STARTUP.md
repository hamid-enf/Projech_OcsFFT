# Capture startup and transport decisions

> **Current architecture note:** Legacy `DeviceStreamSource` / `StreamPump` and experimental `ENF2` code have been retired; rolling hardware acquisition now flows exclusively through `PlanarLiveSession`, `PlanarAcquisitionStore`, and `PlanarChannelStreamSource` over `ENF-CTL` / `ENF-STREAM` (`EnfDevice`). Historical test-probe notes below (`StartRaceProbe`, `StreamRateIntegrityProbe`, `report.txt` at `R282.682`) are preserved for provenance.

## Present evidence, not a diagnosis

The controlled R282.682 board run in `report.txt` used two channels at
3 MS/s/channel, 8-bit RAW, with a 100 microsecond display window. Its Ethernet
adapter `ReceivedDiscardedPackets` increased from 26,209 to 26,474, while the
parser counted 265 skipped dseq positions. The preceding run also had equal
deltas (641) but its adapter snapshot window was wider. This repeated
correlation motivates investigating the PC receive path, but adapter counters
cover all adapter traffic and do not identify the packets or exact loss layer.
The system-wide UDP receive-error counter did not increase; that counter does
not exclude adapter-level discards. No TCP or USB experiment was performed.

A separate problem exists before the deep-record sink is attached. In the
latest run `pre_record_ring_overflow=178378` channel-samples, while total
`display_ring_overflow=214698` includes that prefix, so the figures must not
be added together. The record offered 178,378 fewer channel-samples than the
planar session appended. The record was `INCOMPLETE` for multiple reasons;
zero disk-queue drops do not restore the missing prefix or prove the tail.

## TCP versus the current UDP implementation

TCP supplies an ordered byte stream with retransmission while the connection
remains healthy. It can recover some network losses without exposing missing
sequence positions to an application. It does not provide packet boundaries,
prove ADC acquisition, preserve samples discarded before the TCP sender, or
ensure the application wrote everything to disk. Retransmission and
head-of-line blocking can delay delivery; a continuously running ADC cannot
necessarily pause. The firmware must either buffer the worst supported stall,
backpressure/stop the acquisition honestly, or explicitly count loss when its
finite buffers fill. A disconnect or unacknowledged tail remains uncertain.

This repository's production ENF stream plane is UDP, and its control responses
also arrive there; changing the PC's socket alone cannot create a TCP stream.
A real comparison needs an explicit negotiated protocol implemented in both
firmware and host, framing and limits for the byte stream, startup/STOP/EOS and
reconnect semantics, bounded firmware and host queues, source sample indices,
and measurable losses at every stage. TCP over the existing 100 Mbit/s link
does not increase physical link speed. Two channels at 3 MS/s, 8-bit RAW,
are 6 MB/s of sample payload before protocol overhead; actual sustainable
TCP throughput and stall coverage must be measured on this board.

The repository also has a bounded opt-in UDP replay implementation for the
RAW archive path. It requires firmware negotiation and compatible capture
semantics and is not automatically enabled for the reported Scope recording.
Do not label it lossless or turn it on blindly: its retention, failure,
reordering, disk and STOP behavior require a separate real-board evaluation.

## USB3 and transport-independent work

USB3 is a possible future transport, not a property established by this report.
Verify the actual board, peripheral/bridge, firmware, connectors and host
stack before selecting it. USB transfer retries likewise do not guarantee the
ADC, buffers, recording, disconnect handling or final tail are lossless. Keep
an explicit sequence/sample index, bounded ownership, source and sink loss
counters, and independent STOP/end-of-stream evidence for every transport.

Deep recording is off by default; the user must select the dedicated deep
record checkbox before a rolling ENF Run. Its state is frozen for that Run;
changing it during acquisition affects the next Run. It is separate from the
native session Start/Stop recording control and RAW ADC archive checkbox. The
UI identifies `%LOCALAPPDATA%\ENF\OcsFFT\records` as the destination and
warns that files can be very large. No legacy environment switch bypasses this
opt-in; already-created files are never removed automatically.

When explicitly enabled, Scope's rolling ENF path creates and attaches its
ENFDEEP2 writer to all ordered taps **before** `board.Start` can replay the buffered prefix.
The ingress rate is the configured transfer-effective board grid before host
decimation. Triggered mode is not changed. If disk setup fails, rolling can
continue without a recorder and reports that fact in the status and log.
File names include a unique token and `unverified`; creation refuses an
existing path. A START failure leaves a partial, unverified file, never a
complete-capture verdict. Failed-start writer retirement holds the run gate
until tap detachment and actual writer close finish off the UI thread.
Normal stop still waits for the STOP/EOS barrier before detachment.

The executable staging fixture extracts this Scope logic and uses the actual
ENF host and writer with a fake board. With a test-only four-sample tap ring,
START replays 80 samples, evicts 76 from the display ring and all 80 still
appear in the file, for legacy and planar modes. The synthetic fixture also
covers START refusal, post-START publication failure, a held tap lock and
writer close, trigger mode, and pump failure. It does not exercise real WPF,
board, network, or performance under sustained disk load. Successful prefix
capture does not establish physical losslessness, network delivery or tail.

## Preparation and expanded fake-transport tests

The core now has `EarlyRecordAttachment.AttachApproximate` for an ordered set
of **fresh** taps and an ENFDEEP2 writer. The caller must guarantee that no
producer or concurrent sink mutation runs during attachment. The helper checks
that no frame has arrived and rolls back previously installed sinks on an
attachment error; it cannot undo replay or a concurrent producer, and the
caller still owns and must retire the writer. A new `DeepRecordStream`
constructor option uses `FileMode.CreateNew` so a collision cannot overwrite
an existing record. If construction fails after a file was opened, the handle
is closed; a partial file may remain and must not be treated as a capture.

`CheckEarlyStartRecording` exercises the actual ENF host START buffering with
a fake board and a real temporary ENFDEEP2 file, separately for legacy and
planar taps and accepted and refused START ACKs. It verifies the replayed data,
channel order, counters and file readback. Moving the fixture's attachment
until after START made both accepted-ACK variants fail; refused-ACK variants
still passed. A second test covers an existing sink during multi-tap
attachment, duplicate and non-fresh taps, and file-name collision without
overwriting. These tests do not run the WPF ownership or retirement code, a
physical device or actual network/disk stress.

The helper is now wired into rolling Scope startup. The ENFDEEP2 file format
still cannot by itself certify a complete acquisition or record START/STOP/EOS
provenance; consult the run's log and its verdict. Existing failed-START board
STOP and tap disposal retain their prior synchronous behavior, so these tests
do not establish that every failed-start path is nonblocking on the UI.

## Ingress recording rate and staging fixture

The rolling deep writer receives tap frames *before* host decimation, while
`_activeSampleRate` describes the decimated display grid. Previously the file
header used the latter unchanged, so below the board's rate floor a recording
could assign a false duration and timeline to the samples. The header now
uses the configured pre-decimation board grid directly, refusing invalid or
overflowing metadata instead of silently substituting a rate.
This is independent of transport. It corrects metadata for new files only;
existing files are not rewritten. It does not repair the late attachment or
assert that the delivered index is physically exact.

The `StreamRateIntegrityProbe/check_record_rate.py` fixture extracts the
actual Scope calculation, uses a real ENFDEEP2 writer and checks the header,
readback and duration. A compiled negative control removes the multiplication
and must fail the named low-rate/header assertions. Its source wiring check
is static; there is no WPF execution or real device.

The `StartRaceProbe` staging extraction was also brought up to date with the
planar staging fields. On CoreCLR 3.1 with fake WMI/serial stubs, it ran
86/86 synthetic checks, including legacy and planar START replay, refused
and timed-out START, dense ordinals for CH1/CH3, and the pre-decimation
record rate. Compiled negative controls remove early recording, complete the
retirement gate too soon, ignore the incomplete verdict, remove the pump-failure
flag, use the display rate in the record header, move START ahead of tap
subscription, or omit failed-start planar retirement. The extracted
code uses stand-ins for WPF, the RAW archive, lossless capture and the
planar retirement gate; the recorder retirement method itself is extracted
and run, but the fixture does not prove real WPF scheduling or app teardown. The three
previously failing Python structural tests were updated to target the current
STOP implementation, the specific session-packet guard, and each run method;
all 19 now pass. No Windows, network or hardware conclusion follows.
