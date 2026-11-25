# Capture startup and transport decisions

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

The current Scope's `TryBuildSources` installs tap subscribers before
`board.Start`, but `StartRolling` opens the deep recorder and `AttachPump`
attaches its sinks only after `TryBuildSources` returns. A tap can already have
evicted data by then. The core test `CheckRecordingStartBoundary` models a
synchronous START burst for both legacy and planar taps with a real ENFDEEP2
writer. Attaching before the burst preserves it despite display-ring eviction;
attaching afterward cannot reconstruct the evicted prefix and reports it. A
mutation that moved early attachment after the burst failed this test. This is
a synthetic ownership/ordering test, not an integration fix or a hardware,
WPF, failed-START or throughput test.

A production fix needs to create and attach all run-owned record sinks after
configuration and before START can publish data. It must preserve actual
channel ordinals and effective record rate, ENFDEEP2 uncertainty, replay and
counting, and the STOP/EOS teardown ordering. Handle unavailable disk without
silently claiming a recording; handle partial attachment, START refusal or
ambiguous START, observer callbacks still in flight, pump attach failure,
file ownership, asynchronous close and restart races. Avoid overwriting an
existing record when a run is attempted more than once in the same second.
Tests need real START replay and failure injection with both legacy and planar
paths, as well as the existing synthetic fixture, before changing the WPF
lifecycle. Until then `pre_record_ring_overflow` remains a real limitation;
this document and test do not fix it.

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

**Status: not yet integrated in Scope.** The application still attaches the
recorder after START, so the reported startup overflow remains possible. The
new helper and collision guard are preparation, not a production fix. Before
wiring them in, test actual Scope ownership transfer and failure/timeout paths,
including in-flight callbacks, pump failure and restart/close races. A partial
file from an unsuccessful START must never be presented as a complete run.
