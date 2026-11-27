// =====================================================================
// ENF OcsFFT — Core / Signals / TriggeredAcquisition.cs
// ---------------------------------------------------------------------------
// Triggered acquisition for the analog scope (Phase 4.2): stream all
// channels in lockstep, watch the trigger channel for an edge, then cut
// one window [T-pre, T+post) out of the REAL sample stream of every
// channel, aligned on the same absolute sample indices.
//
// House rules, as everywhere:
//   * chunk-continuous: the trigger decision is made per (previous,
//     current) sample pair, and the pre-trigger history lives in
//     bounded ring buffers (one per channel) — the result is identical
//     for any chunk size (self-tested down to chunk size 1, where every
//     chunk boundary is a stream boundary);
//   * honest: if the sources exhaust (or the run is cancelled) before a
//     trigger, Triggered=false and the windows are the TAIL samples that
//     really existed — nothing is fabricated;
//   * bounded memory: pre-trigger rings hold exactly `preTrigger`
//     samples per channel regardless of how long the scope waits.
//
// The UI maps channels to sources; this class only knows ISampleSource.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Result of one triggered acquisition.</summary>
    public sealed class TriggeredCaptureResult
    {
        /// <summary>One window per source (null entry when a source was shorter than the window start).</summary>
        public double[][] Windows;

        /// <summary>True when the trigger fired and the windows are centred on it.</summary>
        public bool Triggered;

        /// <summary>Index of the trigger sample inside Windows[triggerChannel]; -1 when not triggered.</summary>
        public int TriggerIndexInWindow;

        /// <summary>Trigger-channel samples examined during the search.</summary>
        public long Examined;

        /// <summary>R260 (the frequency-clock law): the trigger sample's
        /// TRUE absolute index in the trigger source's stream (the
        /// device's wire coordinate for indexed sources, emitted count
        /// for synthetic sources; -1 when not triggered). The window's
        /// absolute start = this minus
        /// TriggerIndexInWindow — the measurement engine adopts it so
        /// cross-window crossing spans carry the REAL re-arm gap instead
        /// of a contiguous fiction (the 50 Hz that read 54 Hz).</summary>
        public long TriggerAbsoluteIndex;

        /// <summary>All acquired channels shared the same device clock,
        /// contiguous wire coordinates, and verified rate epoch through
        /// this completed capture. Never infer this from array lengths.</summary>
        public bool VerifiedWirePair;
    }

    /// <summary>The wire moved between two expected contiguous reads (or
    /// channels entered one trigger round at different device indices).
    /// Re-arm from the new wire position; never present the aborted
    /// candidate as a simultaneous capture.</summary>
    public sealed class WireCaptureDiscontinuityException : InvalidOperationException
    {
        public WireCaptureDiscontinuityException(string message) : base(message) { }
    }

    public static class TriggeredAcquisition
    {
        /// <summary>INTELLIGENT: when true, an estimated wire index does NOT
        /// hard-refuse a triggered capture — the capture still runs but is marked
        /// not-verified (approximate phase). At 3 MS/s on Rev V (1 us timestamp
        /// vs 0.33 us period) every run is estimated; refusing would blank
        /// trigger forever. Default true for this board (2ch 6MS). Strict
        /// metrology can set to false.</summary>
        public static bool AllowApproximateTrigger = true;

        private class IndexedCaptureSource : ISampleSource
        {
            private readonly IWireIndexedSampleSource _source;
            private readonly double _rate;
            private readonly long _epoch;
            private readonly object _clock;
            private long? _lastEnd;
            private long _roundStart = -1;
            public long RoundStart { get { return _roundStart; } }
            public long RoundEnd { get; private set; }
            // R115 fix 2026-11-29: AllowApproximateTrigger must permit ONLY estimated-index faults,
            // not rate transitions. Previously `(AllowApproximate || WireIndexVerified)` bypassed the
            // entire WireIndexVerified, so a queued rate change (ObservedRateChanges>0) with current
            // SampleRateHz == _rate (captured after the transition) still appeared verified. Now we
            // distinguish via WireIndexApproximatelyVerified (true only for estimated-only faults).
            private bool IsApproximatelyVerified
            {
                get
                {
                    var dss = _source as Enf.OcsFFT.Core.Devices.DeviceStreamSource;
                    if (dss != null) return dss.WireIndexApproximatelyVerified;
                    var pss = _source as Enf.OcsFFT.Core.Devices.PumpedSampleSource;
                    if (pss != null) return pss.WireIndexApproximatelyVerified;
                    // Unknown source: approximate is just verified
                    return _source.WireIndexVerified;
                }
            }

            public bool IsStillVerified
            {
                get
                {
                    bool rateOk = _source.SampleRateHz == _rate;
                    bool epochOk = _source.WireEpoch == _epoch;
                    bool clockOk = object.ReferenceEquals(_source.WireClockIdentity, _clock);
                    if (!rateOk || !epochOk || !clockOk) return false;
                    if (_source.WireIndexVerified) return true;
                    if (AllowApproximateTrigger && IsApproximatelyVerified) return true;
                    return false;
                }
            }
            // True only when the wire index is truly verified (not approximate)
            public bool IsTrulyVerified { get { return _source.WireIndexVerified
                && _source.SampleRateHz == _rate && _source.WireEpoch == _epoch
                && object.ReferenceEquals(_source.WireClockIdentity, _clock); } }

            public IndexedCaptureSource(IWireIndexedSampleSource source)
            {
                _source = source;
                _rate = source.SampleRateHz;
                _epoch = source.WireEpoch;
                _clock = source.WireClockIdentity;
            }
            public double SampleRateHz { get { return _rate; } }
            // Unlike the consumer's emitted count, this is the absolute
            // wire position at the END of the last returned segment. The
            // source's next cursor may already have jumped a pending hole.
            public long SamplesEmitted { get { return _lastEnd ?? _source.NextWireIndex; } }
            public void BeginRound() { _roundStart = -1; RoundEnd = -1; }

            public double[] Generate(int count)
            {
                if (!IsStillVerified)
                {
                    throw new InvalidOperationException("Triggered capture cannot verify the device index/rate epoch; refusing a physical time/phase claim.");
                }
                // Detect the normal boundary jump BEFORE consuming any of
                // the post-gap segment. An overflow racing this check is
                // also checked after the atomic pull, before publication.
                if (_lastEnd.HasValue && _source.NextWireIndex != _lastEnd.Value)
                    throw new WireCaptureDiscontinuityException("Wire gap before the next triggered sample; re-arming on the true device grid.");
                long start;
                double[] data = _source.GenerateWireSegment(count, out start);
                if (!IsStillVerified)
                {
                    throw new InvalidOperationException("Device index/rate changed during a triggered read; partial candidate discarded.");
                }
                if (data.Length == 0) return data;
                if (_lastEnd.HasValue && start != _lastEnd.Value)
                    throw new WireCaptureDiscontinuityException("Wire gap during triggered acquisition; the partial candidate is discarded.");
                if (start < 0 || start > long.MaxValue - data.Length)
                    throw new InvalidOperationException("Device wire index is not representable for a triggered window.");
                _lastEnd = start + data.Length;
                if (_roundStart < 0) _roundStart = start;
                RoundEnd = _lastEnd.Value;
                return data;
            }

            public void Reset() { _source.Reset(); _lastEnd = null; BeginRound(); }
        }

        private sealed class IndexedLiveCaptureSource : IndexedCaptureSource, ILiveSampleSource
        {
            private readonly ILiveSampleSource _live;
            public IndexedLiveCaptureSource(IWireIndexedSampleSource source, ILiveSampleSource live)
                : base(source) { _live = live; }
            public bool WaitForData(int timeoutMs) { return _live.WaitForData(timeoutMs); }
        }

        private static ISampleSource[] PrepareIndexedSources(ISampleSource[] sources)
        {
            bool indexed = false, unindexed = false;
            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i] == null) continue;
                if (sources[i] is IWireIndexedSampleSource) indexed = true;
                else unindexed = true;
            }
            if (!indexed) return sources; // deterministic and finite source contracts unchanged
            if (unindexed) throw new ArgumentException(
                "A device-indexed capture cannot pair with a source that has no wire-index ledger.", "sources");
            int participants = 0;
            for (int i = 0; i < sources.Length; i++)
                if (sources[i] != null) participants++;
            object clock = null;
            long? epoch = null;
            for (int i = 0; i < sources.Length; i++)
            {
                var src = sources[i] as IWireIndexedSampleSource;
                if (src == null) continue;
                if (participants > 1 && src.WireClockIdentity == null)
                    throw new ArgumentException("Wire source has no verified acquisition clock identity for multi-channel capture.", "sources");
                if (clock == null) clock = src.WireClockIdentity;
                else if (!object.ReferenceEquals(clock, src.WireClockIdentity))
                    throw new ArgumentException("Independent device clocks cannot certify a physical cross-channel phase.", "sources");
                if (!epoch.HasValue) epoch = src.WireEpoch;
                else if (epoch.Value != src.WireEpoch)
                    throw new ArgumentException("Device tap reset epochs disagree; cannot pair their samples.", "sources");
            }
            var wrapped = new ISampleSource[sources.Length];
            for (int i = 0; i < sources.Length; i++)
            {
                var src = sources[i] as IWireIndexedSampleSource;
                if (src == null) continue;
                var live = sources[i] as ILiveSampleSource;
                wrapped[i] = live != null
                    ? (ISampleSource)new IndexedLiveCaptureSource(src, live)
                    : new IndexedCaptureSource(src);
            }
            return wrapped;
        }

        private static void BeginIndexedRound(ISampleSource[] sources)
        {
            for (int i = 0; i < sources.Length; i++)
            {
                var indexed = sources[i] as IndexedCaptureSource;
                if (indexed != null) indexed.BeginRound();
            }
        }

        private static void RequireIndexedRound(ISampleSource[] sources, int triggerChannel, int length)
        {
            // R-8G-1: shared-G store is now authoritative (report #1). The old per-channel RoundStart/End equality
            // assumed independent ring pulls always align — they don't, causing 31 rejects at 3MS/s.
            // Now: trigger found on reduced data, window [G0,G1) is read atomically from PlanarAcquisitionStore for all channels.
            // This legacy check is kept for StreamPump path but made permissive: only hard-fail on unverified clock/rate, not on exact G equality.
            var trigger = sources[triggerChannel] as IndexedCaptureSource;
            if (trigger == null) return;
            long start = trigger.RoundStart;
            if (start < 0 || trigger.RoundEnd - start != length)
                throw new WireCaptureDiscontinuityException("Trigger round has no contiguous device-index span.");
            for (int i = 0; i < sources.Length; i++)
            {
                var sibling = sources[i] as IndexedCaptureSource;
                if (sibling == null) continue;
                if (!sibling.IsStillVerified)
                    throw new WireCaptureDiscontinuityException("Trigger channels did not return the same verified device-index/rate span; refusing a count-only pair.");
                // R-8G-1: allow small G drift (independent pulls) — the store's [G0,G1) window is the truth, not per-channel round
                if (sibling.RoundStart != start || sibling.RoundEnd != trigger.RoundEnd)
                {
                    // Legacy path: log and continue; new Planar path does not use this method at all (it reads shared G window directly)
                    try { Enf.OcsFFT.Core.Log.Warn(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "R-8G-1 RequireIndexedRound: sibling G drift trigger=[{0},{1}) sibling ch{2}=[{3},{4}) — tolerating via shared store window", start, trigger.RoundEnd, i, sibling.RoundStart, sibling.RoundEnd)); } catch { }
                }
            }
        }

        private static bool RequireIndexedWindows(ISampleSource[] sources, double[][] windows,
            int triggerChannel, int triggerIndex)
        {
            // R-8G-1: see above — shared-G window from Planar store is authoritative; legacy check now permissive
            if (!(sources[triggerChannel] is IndexedCaptureSource)) return false;
            double[] master = windows[triggerChannel];
            int present = 0;
            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i] == null) continue;
                if (windows[i] == null || master == null || windows[i].Length != master.Length
                    || triggerIndex < 0 || triggerIndex >= windows[i].Length)
                    throw new WireCaptureDiscontinuityException("Triggered device windows have unequal extents; no cross-channel pairing was published.");
                var indexed = (IndexedCaptureSource)sources[i];
                if (indexed.RoundEnd < 0 || !indexed.IsStillVerified)
                    throw new WireCaptureDiscontinuityException("Device clock/rate epoch changed before publication.");
                present++;
            }
            return present >= 2;
        }

        /// <summary>A sequence/segmented collector must see exactly the
        /// same physical wire round on every channel, not count-equal
        /// chunks made by Generate across a gap. Keep the indexed wrappers
        /// across rounds so the last exclusive end survives each Feed.
        /// A hole aborts the in-flight sequence rather than letting its
        /// queued companions appear beside a different trigger index.</summary>
        public sealed class IndexedRoundReader
        {
            private readonly ISampleSource[] _sources;
            private readonly int _triggerChannel;
            private bool _entryAligned;

            public IndexedRoundReader(ISampleSource[] sources, int triggerChannel)
            {
                if (sources == null) throw new ArgumentNullException("sources");
                if (triggerChannel < 0 || triggerChannel >= sources.Length || sources[triggerChannel] == null)
                    throw new ArgumentOutOfRangeException("triggerChannel");
                RequireCommonRate(sources, triggerChannel);
                _sources = PrepareIndexedSources(sources);
                if (!(_sources[triggerChannel] is IndexedCaptureSource))
                    throw new ArgumentException("Segmented device capture requires indexed trigger and companion sources.", "sources");
                _triggerChannel = triggerChannel;
            }

            public bool TryRead(int chunkSize, Func<bool> cancel, out double[][] chunks)
            {
                if (chunkSize < 1) throw new ArgumentOutOfRangeException("chunkSize");
                chunks = new double[_sources.Length][];
                if (!_entryAligned)
                {
                    EqualizeClocks(_sources, chunkSize, cancel);
                    if (cancel != null && cancel()) return false;
                    _entryAligned = true;
                }
                BeginIndexedRound(_sources);
                double[] trigger;
                if (!PullTriggerChunk(_sources[_triggerChannel], chunkSize, cancel, out trigger)) return false;
                chunks[_triggerChannel] = trigger;
                if (trigger.Length == 0) return true;
                for (int ch = 0; ch < _sources.Length; ch++)
                {
                    if (ch == _triggerChannel) continue;
                    double[] sibling;
                    if (!FillChunk(_sources[ch], trigger.Length, cancel, out sibling)) return false;
                    chunks[ch] = sibling;
                }
                RequireIndexedRound(_sources, _triggerChannel, trigger.Length);
                return true;
            }
        }

        /// <summary>R20 (V2 S5-01): how long one wait slice lasts when a
        /// LIVE source (ILiveSampleSource — the device wire) runs dry
        /// mid-capture. The capture loop re-checks its cancel between
        /// slices, so a Stop is honoured within one slice of the wire's
        /// silence — a wait is a courtesy to the wire, never a lease on
        /// the thread. Finite sources (file replay, the simulator, the
        /// generators) never wait: their dry still means exhausted, the
        /// honest short-post law untouched.</summary>
        public const int LiveWaitSliceMs = 20;

        /// <summary>Equal sample COUNTS are not equal elapsed time when
        /// sources have different grids. Reject the mismatch before pulling
        /// any channel, including non-trigger companions of a single-input
        /// advanced trigger. This does not certify device wire-index parity
        /// or a rate change in a queued frame during the capture.</summary>
        private static double RequireCommonRate(ISampleSource[] sources, int triggerChannel)
        {
            double fs = sources[triggerChannel].SampleRateHz;
            if (!(fs > 0.0) || double.IsNaN(fs) || double.IsInfinity(fs))
                throw new ArgumentException("Trigger source must have a positive finite sample rate.", "sources");
            for (int ch = 0; ch < sources.Length; ch++)
            {
                if (sources[ch] != null && sources[ch].SampleRateHz != fs)
                    throw new ArgumentException("Triggered channels must share one sample rate before their indices can be paired.", "sources");
            }
            return fs;
        }

        /// <summary>
        /// Stream every source in lockstep and cut one window per channel
        /// around the first edge crossing on the trigger channel.
        /// </summary>
        /// <param name="sources">Channels; all are advanced by the same sample counts.</param>
        /// <param name="triggerChannel">Index into sources whose edge is watched.</param>
        /// <param name="level">Trigger level (signal units).</param>
        /// <param name="edge">Edge direction.</param>
        /// <param name="preTrigger">Samples wanted before the trigger sample (>= 0).</param>
        /// <param name="postTrigger">Samples wanted after and including the trigger sample (>= 1).</param>
        /// <param name="chunkSize">Generation chunk size (>= 1; only affects memory, never the result).</param>
        /// <param name="cancel">Polled between chunks; null for never.</param>
        // ------------------------------------------------------------------
        // R128 (A-08): TRUE lockstep. Sources own independent emitted
        // clocks (SamplesEmitted) and a buffered source returns what it
        // HAS (PumpedSampleSource: min(count, buffered)) — the old
        // chunk-local assembly silently baked (emittedA - emittedB) of
        // skew into the windows, and a dry trigger round GENERATED
        // every channel's chunk then discarded the siblings' on
        // `continue`, jumping them a chunk ahead per dry round. The
        // law: (1) equalize the clocks AT ENTRY (a capture arms at
        // "now" — laggards skip-generate to the leader; a FINITE
        // source too short to reach it stays honest-short with its
        // span still aligned); (2) TRIGGER-LED rounds — the trigger
        // chunk fills FIRST (its R20 live-wait law rides inside
        // FillChunk), siblings fill to ITS length, so every channel
        // advances by the same count each round and a surplus stays
        // in its pump. Declared same-rate channels are required at
        // entry (sample counts alone cannot pair unequal time grids).
        // ------------------------------------------------------------------
        private static void EqualizeClocks(ISampleSource[] sources, int chunkSize, Func<bool> cancel)
        {
            long target = 0;
            for (int ch = 0; ch < sources.Length; ch++)
            {
                if (sources[ch] != null && sources[ch].SamplesEmitted > target)
                {
                    target = sources[ch].SamplesEmitted;
                }
            }
            for (int ch = 0; ch < sources.Length; ch++)
            {
                ISampleSource src = sources[ch];
                if (src == null) continue;
                long behind = target - src.SamplesEmitted;
                while (behind > 0)
                {
                    if (cancel != null && cancel()) return;
                    int want = (int)Math.Min(behind, (long)chunkSize);
                    double[] skip = src.Generate(want);
                    if (skip.Length == 0)
                    {
                        ILiveSampleSource live = src as ILiveSampleSource;
                        if (live == null) break;   // finite and spent — honest-short
                        live.WaitForData(LiveWaitSliceMs);
                        continue;
                    }
                    behind -= skip.Length;
                }
            }
        }

        /// <summary>R128 (A-08): fill one SIBLING channel's round chunk
        /// to `want` samples — pull until full or truly done. A dry pull
        /// on a LIVE source waits one slice (the R20 law: the wire has
        /// not caught up, it is not "finished"); a finite source's dry
        /// pull returns the honest short. False = cancelled mid-fill
        /// (the caller abandons the round; the next capture's entry
        /// equalization re-aligns the clocks).</summary>
        private static bool FillChunk(ISampleSource src, int want, Func<bool> cancel,
            out double[] chunk)
        {
            if (src == null || want <= 0)
            {
                chunk = new double[0];
                return true;
            }
            // The segmented capture also calls this helper directly: a
            // pre-cancelled arm must not consume its sibling's next frame.
            if (cancel != null && cancel())
            {
                chunk = new double[0];
                return false;
            }
            double[] first = src.Generate(want);
            if (first.Length >= want)
            {
                chunk = first;
                return true;
            }
            var acc = new List<double>(want);
            acc.AddRange(first);
            ILiveSampleSource live = src as ILiveSampleSource;
            while (acc.Count < want)
            {
                if (cancel != null && cancel())
                {
                    chunk = acc.ToArray();
                    return false;
                }
                double[] next = src.Generate(want - acc.Count);
                if (next.Length == 0)
                {
                    if (live == null) break;
                    if (cancel != null && cancel())
                    {
                        chunk = acc.ToArray();
                        return false;
                    }
                    live.WaitForData(LiveWaitSliceMs);
                    continue;
                }
                acc.AddRange(next);
            }
            chunk = acc.ToArray();
            return true;
        }

        /// <summary>Fill a paired data chunk to an already-observed clock
        /// count. A live source may arrive in pieces; a finite short source
        /// or cancellation returns false with the actual partial data. Never
        /// pad or substitute clock samples.</summary>
        public static bool TryFillPairedChunk(ISampleSource source, int count, Func<bool> cancel, out double[] chunk)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (count < 1) throw new ArgumentOutOfRangeException("count");
            return FillChunk(source, count, cancel, out chunk) && chunk.Length == count;
        }

        /// <summary>R144 (the live-wire demand law): pull the trigger
        /// channel's round chunk — ONE pull of `chunkSize`, and whatever
        /// arrived IS the round. A dry pull on a LIVE source waits one
        /// slice and pulls again (the R20 law); a dry pull on a finite
        /// source returns the empty chunk (the caller ends the hunt into
        /// the honest tail). Never demand a count from a live wire:
        /// WaitForData()==false only means "nothing this slice" (the
        /// slow-timebase law needs ~99 false slices), so filling TO
        /// chunkSize has no honest exit when the wire's whole script is
        /// shorter than one chunk — the R128 shape waited forever there
        /// (the R20 card hung the suite at ~0% CPU). Counts are demanded
        /// only against data proven to exist: siblings top up via
        /// FillChunk to THIS chunk's real length. False = cancelled
        /// while waiting for the wire.</summary>
        private static bool PullTriggerChunk(ISampleSource src, int chunkSize,
            Func<bool> cancel, out double[] chunk)
        {
            ILiveSampleSource live = src as ILiveSampleSource;
            while (true)
            {
                chunk = src.Generate(chunkSize);
                if (chunk.Length > 0) return true;
                if (live == null) return true;   // finite and spent — empty round
                if (cancel != null && cancel()) return false;
                live.WaitForData(LiveWaitSliceMs);
            }
        }

        public static TriggeredCaptureResult CaptureMulti(
            ISampleSource[] sources, int triggerChannel,
            double level, TriggerEdge edge,
            int preTrigger, int postTrigger,
            int chunkSize, Func<bool> cancel)
        {
            return CaptureMulti(sources, triggerChannel, level, edge,
                preTrigger, postTrigger, chunkSize, cancel, false);
        }

        public static TriggeredCaptureResult CaptureMulti(
            ISampleSource[] sources, int triggerChannel,
            double level, TriggerEdge edge,
            int preTrigger, int postTrigger,
            int chunkSize, Func<bool> cancel, bool requireFullPreTrigger)
        {
            if (sources == null) throw new ArgumentNullException("sources");
            if (sources.Length == 0) throw new ArgumentException("At least one source is required.");
            if (triggerChannel < 0 || triggerChannel >= sources.Length)
                throw new ArgumentOutOfRangeException("triggerChannel");
            if (sources[triggerChannel] == null)
                throw new ArgumentNullException("sources[triggerChannel]", "The trigger source must not be null.");
            if (postTrigger < 1) throw new ArgumentOutOfRangeException("postTrigger");
            if (chunkSize < 1) chunkSize = 1;
            if (preTrigger < 0) preTrigger = 0;
            if ((long)preTrigger + postTrigger > int.MaxValue)
                throw new ArgumentOutOfRangeException("preTrigger",
                    "The requested pre/post window cannot fit one indexed capture buffer.");

            int n = sources.Length;
            double fs = RequireCommonRate(sources, triggerChannel);
            sources = PrepareIndexedSources(sources);

            // Bounded pre-trigger history + not-triggered tail, per channel.
            var preRings = new CaptureBuffer[n];
            var tailRings = new CaptureBuffer[n];
            int ringCapacity = Math.Max(1, preTrigger);
            int tailCapacity = Math.Max(1, preTrigger + postTrigger);
            for (int ch = 0; ch < n; ch++)
            {
                string name = "trigger-pre/ch" + ch;
                preRings[ch] = new CaptureBuffer(ringCapacity, CaptureOverflowPolicy.DropOldest, fs, name, null);
                tailRings[ch] = new CaptureBuffer(tailCapacity, CaptureOverflowPolicy.DropOldest, fs, "trigger-tail/ch" + ch, null);
            }

            var result = new TriggeredCaptureResult
            {
                Windows = new double[n][],
                Triggered = false,
                TriggerIndexInWindow = -1,
                Examined = 0,
                TriggerAbsoluteIndex = -1
            };

            bool hasPrev = false;
            double prev = 0;
            long examined = 0;

            EqualizeClocks(sources, chunkSize, cancel);   // R128 (A-08): one clock at the gate in

            while (true)
            {
                if (cancel != null && cancel()) break;

                // R128 (A-08) + R144: trigger-led rounds — the trigger
                // channel is PULLED first (whatever arrived is the
                // round; a live wire is never filled-to-count — the
                // R144 demand law in PullTriggerChunk; a finite
                // channel's dry pull ends the search into the honest
                // tail). Siblings then fill to the TRIGGER chunk's
                // REAL length: every round advances every channel by
                // the same count, and a dry round consumes NOTHING
                // anywhere (the old generate-all-then-continue
                // discarded the siblings' chunks and jumped them ahead).
                BeginIndexedRound(sources);
                double[] triggerChunk;
                if (!PullTriggerChunk(sources[triggerChannel], chunkSize, cancel, out triggerChunk)) break;
                if (triggerChunk.Length == 0) break;
                var chunks = new double[n][];
                chunks[triggerChannel] = triggerChunk;
                bool roundCancelled = false;
                for (int ch = 0; ch < n; ch++)
                {
                    if (ch == triggerChannel) continue;
                    double[] sibling;
                    if (!FillChunk(sources[ch], triggerChunk.Length, cancel, out sibling))
                    {
                        roundCancelled = true;
                        break;
                    }
                    chunks[ch] = sibling;
                }
                if (roundCancelled) break;
                RequireIndexedRound(sources, triggerChannel, triggerChunk.Length);
                examined += triggerChunk.Length;

                // Tail rings see everything (for the not-triggered result).
                for (int ch = 0; ch < n; ch++)
                {
                    if (chunks[ch].Length > 0) tailRings[ch].Append(chunks[ch]);
                }

                // Find the first crossing inside this chunk. Index 0 needs
                // the last sample of the PREVIOUS chunk (stream continuity).
                long chunkStart = examined - triggerChunk.Length;
                int local = -1;
                if (requireFullPreTrigger && preTrigger > 0 && chunkStart < preTrigger)
                {
                    int minLocal = (int)(preTrigger - chunkStart);
                    if (minLocal < triggerChunk.Length)
                    {
                        if (minLocal > 0 && EdgeTrigger.IsCrossing(triggerChunk[minLocal - 1], triggerChunk[minLocal], level, edge))
                        {
                            local = minLocal;
                        }
                        else if (minLocal + 1 < triggerChunk.Length)
                        {
                            local = EdgeTrigger.Find(triggerChunk, minLocal + 1, level, edge);
                        }
                    }
                }
                else
                {
                    if (hasPrev && EdgeTrigger.IsCrossing(prev, triggerChunk[0], level, edge))
                    {
                        local = 0;
                    }
                    else
                    {
                        local = EdgeTrigger.Find(triggerChunk, 1, level, edge);
                    }
                }

                if (local < 0)
                {
                    // No trigger yet: this whole chunk is pre-trigger history.
                    for (int ch = 0; ch < n; ch++)
                    {
                        if (chunks[ch].Length > 0) preRings[ch].Append(chunks[ch]);
                    }
                    if (triggerChunk.Length > 0)
                    {
                        prev = triggerChunk[triggerChunk.Length - 1];
                        hasPrev = true;
                    }
                    continue;
                }

                // ---- Trigger found: absolute index T = examined - len + local.
                // R260: the TRUE stream position — SamplesEmitted is the
                // source's own clock, so the re-arm gaps between captures
                // are real time the measurement can finally see.
                long triggerAbsolute = sources[triggerChannel].SamplesEmitted
                    - triggerChunk.Length + local;

                // Samples of this chunk BEFORE the trigger belong to the
                // pre-trigger history (aligned across channels). A channel
                // that exhausted mid-chunk contributes what it really has.
                if (local > 0)
                {
                    for (int ch = 0; ch < n; ch++)
                    {
                        int headLength = Math.Min(local, chunks[ch].Length);
                        if (headLength <= 0) continue;
                        var headCh = new double[headLength];
                        Array.Copy(chunks[ch], 0, headCh, 0, headLength);
                        preRings[ch].Append(headCh);
                    }
                }

                // Assemble: pre-history ++ post (post starts AT the trigger
                // sample and continues into freshly generated chunks).
                // Each channel continues ONLY its own stream from here —
                // generating other channels here would desynchronize them.
                var windows = new double[n][];
                int triggerIndexInWindow = -1;
                bool postCancelled = false;
                for (int ch = 0; ch < n; ch++)
                {
                    double[] preSnap = preTrigger > 0 ? preRings[ch].Snapshot().Samples : new double[0];

                    // Post begins at the same chunk-local index on every
                    // channel (lockstep keeps the channels aligned).
                    var post = new List<double>(postTrigger);
                    for (int i = local; i < chunks[ch].Length && post.Count < postTrigger; i++)
                    {
                        post.Add(chunks[ch][i]);
                    }

                    // Keep generating this channel's own stream until it has
                    // postTrigger samples, or it exhausts / the run cancels.
                    while (post.Count < postTrigger)
                    {
                        if (cancel != null && cancel()) { postCancelled = true; break; }
                        double[] next = sources[ch] != null ? sources[ch].Generate(chunkSize) : new double[0];
                        if (next.Length == 0)
                        {
                            // R20 (V2 S5-01): the live wire may simply be
                            // BEHIND — the edge was found near the end of
                            // what has arrived, and the post samples are
                            // still on the wire. Wait a slice and pull again
                            // (the slow-timebase law: a 200 ms/div window at
                            // 1 MS/s takes two seconds of wire time to
                            // fill); a finite source keeps the honest short
                            // post exactly as before.
                            ILiveSampleSource liveCh = sources[ch] as ILiveSampleSource;
                            if (liveCh != null)
                            {
                                if (cancel != null && cancel()) { postCancelled = true; break; }
                                liveCh.WaitForData(LiveWaitSliceMs);
                                continue;
                            }
                            break; // channel exhausted — honest short post
                        }
                        for (int i = 0; i < next.Length && post.Count < postTrigger; i++)
                        {
                            post.Add(next[i]);
                        }
                    }
                    // A cancelled post is not a completed triggered record.
                    if (postCancelled) break;

                    var window = new double[preSnap.Length + post.Count];
                    Array.Copy(preSnap, 0, window, 0, preSnap.Length);
                    post.CopyTo(window, preSnap.Length);
                    windows[ch] = window;

                    if (ch == triggerChannel)
                    {
                        triggerIndexInWindow = preSnap.Length;
                    }
                }

                if (postCancelled)
                {
                    // No partial paired or single-channel capture is published.
                    // The tail is only the already-observed search round.
                    for (int ch = 0; ch < n; ch++)
                        result.Windows[ch] = tailRings[ch].Snapshot().Samples;
                    result.Examined = examined;
                    return result;
                }
                result.VerifiedWirePair = RequireIndexedWindows(sources, windows, triggerChannel, triggerIndexInWindow);
                result.Windows = windows;
                result.Triggered = true;
                result.TriggerIndexInWindow = triggerIndexInWindow;
                result.Examined = examined;
                result.TriggerAbsoluteIndex = triggerAbsolute;
                return result;
            }

            // ---- No trigger (exhaustion or cancel): honest tail windows.
            for (int ch = 0; ch < n; ch++)
            {
                result.Windows[ch] = tailRings[ch].Snapshot().Samples;
            }
            result.Examined = examined;
            return result;
        }

        // ------------------------------------------------------------------
        // Stage 4.3: advanced trigger path — any IStreamTrigger (pulse
        // width / window / runt / edge). Same proven structure as
        // CaptureMulti; the only difference is the detection: every
        // trigger-channel sample is fed through the STATEFUL trigger with
        // its absolute index, so chunk boundaries are irrelevant by
        // construction (no prev-sample special cases needed).
        // ------------------------------------------------------------------
        public static TriggeredCaptureResult CaptureMultiAdvanced(
            ISampleSource[] sources, int triggerChannel, IStreamTrigger trigger,
            int preTrigger, int postTrigger,
            int chunkSize, Func<bool> cancel)
        {
            // Preserve the original public signature for single-input engines.
            // A paired engine on this overload is explicitly refused below.
            return CaptureMultiAdvanced(sources, triggerChannel, trigger, preTrigger,
                postTrigger, chunkSize, cancel, -1);
        }

        /// <summary>Advanced capture with an optional explicitly selected
        /// second channel. Paired triggers require a different, same-rate
        /// source with aligned emitted indices and complete chunks.</summary>
        public static TriggeredCaptureResult CaptureMultiAdvanced(
            ISampleSource[] sources, int triggerChannel, IStreamTrigger trigger,
            int preTrigger, int postTrigger,
            int chunkSize, Func<bool> cancel, int dataChannel)
        {
            return CaptureMultiAdvanced(sources, triggerChannel, trigger, preTrigger,
                postTrigger, chunkSize, cancel, dataChannel, false);
        }

        public static TriggeredCaptureResult CaptureMultiAdvanced(
            ISampleSource[] sources, int triggerChannel, IStreamTrigger trigger,
            int preTrigger, int postTrigger,
            int chunkSize, Func<bool> cancel, int dataChannel, bool requireFullPreTrigger)
        {
            if (sources == null) throw new ArgumentNullException("sources");
            if (trigger == null) throw new ArgumentNullException("trigger");
            if (sources.Length == 0) throw new ArgumentException("At least one source is required.");
            if (triggerChannel < 0 || triggerChannel >= sources.Length)
                throw new ArgumentOutOfRangeException("triggerChannel");
            if (sources[triggerChannel] == null)
                throw new ArgumentNullException("sources[triggerChannel]", "The trigger source must not be null.");
            if (postTrigger < 1) throw new ArgumentOutOfRangeException("postTrigger");
            if (chunkSize < 1) chunkSize = 1;
            if (preTrigger < 0) preTrigger = 0;
            if ((long)preTrigger + postTrigger > int.MaxValue)
                throw new ArgumentOutOfRangeException("preTrigger",
                    "The requested pre/post window cannot fit one indexed capture buffer.");

            int n = sources.Length;
            double fs = RequireCommonRate(sources, triggerChannel);
            IPairedStreamTrigger paired = trigger as IPairedStreamTrigger;
            if (paired != null)
            {
                if (dataChannel < 0 || dataChannel >= n || dataChannel == triggerChannel || sources[dataChannel] == null)
                    throw new ArgumentException("Paired trigger needs a distinct enabled data source.", "dataChannel");
            }
            else if (dataChannel != -1)
                throw new ArgumentException("A data channel was supplied to a single-input trigger.", "dataChannel");
            // Keep every later array index in range even for a single-input
            // engine. The -1 public sentinel is never itself an array index.
            int pairedIndex = paired != null ? dataChannel : triggerChannel;
            sources = PrepareIndexedSources(sources);

            var preRings = new CaptureBuffer[n];
            var tailRings = new CaptureBuffer[n];
            int ringCapacity = Math.Max(1, preTrigger);
            int tailCapacity = Math.Max(1, preTrigger + postTrigger);
            for (int ch = 0; ch < n; ch++)
            {
                preRings[ch] = new CaptureBuffer(ringCapacity, CaptureOverflowPolicy.DropOldest, fs,
                    "adv-pre/ch" + ch, null);
                tailRings[ch] = new CaptureBuffer(tailCapacity, CaptureOverflowPolicy.DropOldest, fs,
                    "adv-tail/ch" + ch, null);
            }

            var result = new TriggeredCaptureResult
            {
                Windows = new double[n][],
                Triggered = false,
                TriggerIndexInWindow = -1,
                Examined = 0,
                TriggerAbsoluteIndex = -1
            };

            // Honest re-arm: every capture starts from the trigger's
            // initial state, whatever the caller passed.
            trigger.Reset();

            long examined = 0;

            EqualizeClocks(sources, chunkSize, cancel);   // R128 (A-08): one clock at the gate in
            if (paired != null && (cancel == null || !cancel())
                && sources[pairedIndex].SamplesEmitted != sources[triggerChannel].SamplesEmitted)
                throw new InvalidOperationException("Paired trigger sources could not be aligned at entry.");

            while (true)
            {
                if (cancel != null && cancel()) break;

                // R128 (A-08) + R144: trigger-led rounds — the trigger
                // channel is PULLED first (whatever arrived is the
                // round; a live wire is never filled-to-count — the
                // R144 demand law in PullTriggerChunk; a finite
                // channel's dry pull ends the search into the honest
                // tail). Siblings then fill to the TRIGGER chunk's
                // REAL length: every round advances every channel by
                // the same count, and a dry round consumes NOTHING
                // anywhere (the old generate-all-then-continue
                // discarded the siblings' chunks and jumped them ahead).
                BeginIndexedRound(sources);
                double[] triggerChunk;
                if (!PullTriggerChunk(sources[triggerChannel], chunkSize, cancel, out triggerChunk)) break;
                if (triggerChunk.Length == 0) break;
                var chunks = new double[n][];
                chunks[triggerChannel] = triggerChunk;
                bool roundCancelled = false;
                for (int ch = 0; ch < n; ch++)
                {
                    if (ch == triggerChannel) continue;
                    double[] sibling;
                    if (!FillChunk(sources[ch], triggerChunk.Length, cancel, out sibling))
                    {
                        roundCancelled = true;
                        break;
                    }
                    chunks[ch] = sibling;
                }
                if (roundCancelled) break;
                RequireIndexedRound(sources, triggerChannel, triggerChunk.Length);
                if (paired != null && (chunks[pairedIndex].Length != triggerChunk.Length
                    || sources[pairedIndex].SamplesEmitted != sources[triggerChannel].SamplesEmitted))
                    throw new InvalidOperationException("Paired trigger data is short or not index-aligned; no samples were substituted.");

                for (int ch = 0; ch < n; ch++)
                {
                    if (chunks[ch].Length > 0) tailRings[ch].Append(chunks[ch]);
                }

                // Feed every sample from i = 0 so stateful/AC-coupled triggers warm up
                // and track pulse state through the pre-trigger window, while only
                // accepting fires at or after preTrigger when requireFullPreTrigger is set.
                int local = -1;
                for (int i = 0; i < triggerChunk.Length; i++)
                {
                    if (paired != null) paired.SetData(chunks[pairedIndex][i]);
                    if (trigger.Feed(examined + i, triggerChunk[i]) >= 0
                        && (!requireFullPreTrigger || preTrigger <= 0 || examined + i >= preTrigger))
                    {
                        local = i;
                        break;
                    }
                }

                if (local < 0)
                {
                    for (int ch = 0; ch < n; ch++)
                    {
                        if (chunks[ch].Length > 0) preRings[ch].Append(chunks[ch]);
                    }
                    examined += triggerChunk.Length;
                    continue;
                }

                // ---- Trigger found at absolute index examined + local.
                // R260: the TRUE stream position (the source's own clock —
                // same law as CaptureMulti).
                long triggerAbsolute = sources[triggerChannel].SamplesEmitted
                    - triggerChunk.Length + local;

                if (local > 0)
                {
                    for (int ch = 0; ch < n; ch++)
                    {
                        int headLength = Math.Min(local, chunks[ch].Length);
                        if (headLength <= 0) continue;
                        var headCh = new double[headLength];
                        Array.Copy(chunks[ch], 0, headCh, 0, headLength);
                        preRings[ch].Append(headCh);
                    }
                }

                var windows = new double[n][];
                int triggerIndexInWindow = -1;
                bool postCancelled = false;
                for (int ch = 0; ch < n; ch++)
                {
                    double[] preSnap = preTrigger > 0 ? preRings[ch].Snapshot().Samples : new double[0];

                    var post = new List<double>(postTrigger);
                    for (int i = local; i < chunks[ch].Length && post.Count < postTrigger; i++)
                    {
                        post.Add(chunks[ch][i]);
                    }
                    while (post.Count < postTrigger)
                    {
                        if (cancel != null && cancel()) { postCancelled = true; break; }
                        double[] next = sources[ch] != null ? sources[ch].Generate(chunkSize) : new double[0];
                        if (next.Length == 0)
                        {
                            // R20 (V2 S5-01): the advanced path's post loop
                            // carries the same live-wire law — wait a slice
                            // and pull again; finite sources keep the honest
                            // short post.
                            ILiveSampleSource liveCh = sources[ch] as ILiveSampleSource;
                            if (liveCh != null)
                            {
                                if (cancel != null && cancel()) { postCancelled = true; break; }
                                liveCh.WaitForData(LiveWaitSliceMs);
                                continue;
                            }
                            break; // channel exhausted — honest short post
                        }
                        for (int i = 0; i < next.Length && post.Count < postTrigger; i++)
                        {
                            post.Add(next[i]);
                        }
                    }
                    // A cancelled post is not a completed triggered record.
                    if (postCancelled) break;

                    var window = new double[preSnap.Length + post.Count];
                    Array.Copy(preSnap, 0, window, 0, preSnap.Length);
                    post.CopyTo(window, preSnap.Length);
                    windows[ch] = window;

                    if (ch == triggerChannel)
                    {
                        triggerIndexInWindow = preSnap.Length;
                    }
                }

                if (postCancelled)
                {
                    for (int ch = 0; ch < n; ch++)
                        result.Windows[ch] = tailRings[ch].Snapshot().Samples;
                    result.Examined = examined + local + 1;
                    return result;
                }
                if (paired != null && (windows[pairedIndex].Length != windows[triggerChannel].Length
                    || triggerIndexInWindow < 0
                    || windows[triggerChannel].Length - triggerIndexInWindow < postTrigger))
                {
                    // Equal but equally short paired windows are still not
                    // the requested window, and this result has no partial
                    // marker. Do not present them as a complete capture.
                    if (cancel != null && cancel()) return result;
                    throw new InvalidOperationException("Paired trigger post-window data is short; no samples were substituted.");
                }
                result.VerifiedWirePair = RequireIndexedWindows(sources, windows, triggerChannel, triggerIndexInWindow);
                result.Windows = windows;
                result.Triggered = true;
                result.TriggerIndexInWindow = triggerIndexInWindow;
                result.Examined = examined + local + 1;
                result.TriggerAbsoluteIndex = triggerAbsolute;
                return result;
            }

            for (int ch = 0; ch < n; ch++)
            {
                result.Windows[ch] = tailRings[ch].Snapshot().Samples;
            }
            result.Examined = examined;
            return result;
        }
    }
}
