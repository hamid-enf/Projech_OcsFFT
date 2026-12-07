// ENF Instrument Studio — R681 (B06): the incremental background decoder and its
// low-lock snapshot.
// ---------------------------------------------------------------------------
// THE TWO FAILURES THIS REPLACES.
//
// (1) RE-DECODING FROM ZERO. A decoder that reruns the whole capture every
//     time a block arrives does O(n^2) work over a session, and the cost
//     lands exactly when the capture is longest and the user is least
//     willing to wait. The fix is not a faster decoder, it is a decoder
//     that REMEMBERS: this one keeps its position and extends.
//
// (2) THE READER THAT WAITS FOR THE WRITER. The usual shape — a lock around
//     a List<Frame> that the UI enumerates and the worker appends to — makes
//     the render thread's latency a function of the decoder's. The fix here
//     is the one the rest of this repo already uses for view state: the
//     worker builds a complete, IMMUTABLE snapshot off to one side and
//     publishes it with a single reference swap. A reader takes no lock at
//     all; it reads one volatile reference and then owns a frozen object
//     that cannot change underneath it.
//
// WHAT "COVERAGE OF THE WHOLE STREAM" MEANS HERE, precisely: DecodedThrough
// is the sample index up to which this session has actually looked, and it
// only ever moves forward by the amount that was genuinely consumed. It is
// NOT "the end of the last block we were handed" — that number is a lie the
// moment a decoder stops early, and a coverage figure that overstates is
// worse than none, because it is what a UI uses to decide the stream is
// fully analysed. Gaps are recorded, not papered over.
using System;
using System.Collections.Generic;
using System.Threading;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>R681 (B06) — one decoded item, as published.
    /// R682a: named DecodedLogicFrame, not DecodedFrame. The short name
    /// was already taken by Enf.OcsFFT.Core.Streams.DecodedFrame (the
    /// 8.1 wire frame: type/sequence/payload), and SelfTestCases.cs
    /// imports BOTH namespaces -- so R681 shipping this name turned
    /// every bare DecodedFrame in that file into CS0104 and the whole
    /// solution stopped compiling. The static battery could not see it:
    /// each file is legal alone, and the collision only exists in the
    /// third file that imports both. This one is the slot/sample-range
    /// item a decode session publishes; that one is a wire frame. Two
    /// different things, two different names.</summary>
    public struct DecodedLogicFrame
    {
        public long StartSample;
        public long EndSample;
        public int Slot;
        public uint Value;
        /// <summary>False when the engine flagged this frame (framing
        /// error, bad parity, truncated). Published anyway: hiding a bad
        /// frame is how a decode looks healthier than the signal.</summary>
        public bool Ok;
    }

    /// <summary>R681 (B06) — an immutable published view. Once handed out
    /// it never changes, so a reader needs no lock and no copy.</summary>
    public sealed class DecodeSnapshot
    {
        private static readonly DecodedLogicFrame[] NoFrames = new DecodedLogicFrame[0];
        private static readonly long[] NoGaps = new long[0];

        /// <summary>Monotonic. A reader that kept a number can tell
        /// whether anything has happened without comparing contents.</summary>
        public readonly long Generation;
        /// <summary>Sample index this session has genuinely looked
        /// through. Never ahead of the work actually done.</summary>
        public readonly long DecodedThrough;
        /// <summary>Samples appended to the stream so far, decoded or
        /// not. DecodedThrough &lt;= StreamSamples always.</summary>
        public readonly long StreamSamples;
        private readonly DecodedLogicFrame[] _frames;
        private readonly long[] _gapStarts;
        private readonly long[] _gapEnds;

        internal DecodeSnapshot(long generation, long decodedThrough, long streamSamples,
            DecodedLogicFrame[] frames, long[] gapStarts, long[] gapEnds)
        {
            Generation = generation;
            DecodedThrough = decodedThrough;
            StreamSamples = streamSamples;
            _frames = frames ?? NoFrames;
            _gapStarts = gapStarts ?? NoGaps;
            _gapEnds = gapEnds ?? NoGaps;
        }

        public static readonly DecodeSnapshot Empty =
            new DecodeSnapshot(0, 0, 0, NoFrames, NoGaps, NoGaps);

        public int FrameCount { get { return _frames.Length; } }
        public DecodedLogicFrame Frame(int index) { return _frames[index]; }

        /// <summary>Spans the decoder could not cover (a seam, a refused
        /// block, a slot that stopped). Reported so coverage is a
        /// measurement and not a claim.</summary>
        public int GapCount { get { return _gapStarts.Length; } }
        public long GapStart(int index) { return _gapStarts[index]; }
        public long GapEnd(int index) { return _gapEnds[index]; }

        /// <summary>Samples inside a gap.</summary>
        public long GapSamples
        {
            get
            {
                long total = 0;
                for (int i = 0; i < _gapStarts.Length; i++)
                {
                    total += _gapEnds[i] - _gapStarts[i];
                }
                return total;
            }
        }

        /// <summary>Fraction of the stream genuinely decoded, gaps
        /// subtracted. NaN for an empty stream, because 100% of nothing
        /// is not a true statement about coverage.</summary>
        public double Coverage
        {
            get
            {
                if (StreamSamples <= 0) return double.NaN;
                long covered = DecodedThrough - GapSamples;
                if (covered < 0) covered = 0;
                return covered / (double)StreamSamples;
            }
        }

        /// <summary>True when every sample appended so far has been looked
        /// at and nothing was skipped.</summary>
        public bool Complete
        {
            get { return StreamSamples > 0 && DecodedThrough >= StreamSamples && GapSamples == 0; }
        }
    }

    /// <summary>R681 (B06) — the incremental decode session. One writer
    /// (the background worker), any number of lock-free readers.</summary>
    public sealed class IncrementalDecodeSession
    {
        private readonly object _writeGate = new object();
        private DecodeSnapshot _published = DecodeSnapshot.Empty;

        // Writer-only state. Never touched by a reader, so it needs no
        // synchronisation of its own beyond the single-writer rule.
        private readonly List<DecodedLogicFrame> _frames = new List<DecodedLogicFrame>();
        private readonly List<long> _gapStarts = new List<long>();
        private readonly List<long> _gapEnds = new List<long>();
        private long _decodedThrough;
        private long _streamSamples;
        private long _generation;
        private long _publishes;
        private long _resumes;

        /// <summary>Read the current view. NO LOCK: one volatile read of
        /// a reference to an object that is already frozen. This is the
        /// whole point of the design, and the reason it is written as a
        /// property with nothing in it.</summary>
        public DecodeSnapshot Snapshot
        {
            get { return Volatile.Read(ref _published); }
        }

        /// <summary>Snapshots published. A reader that sees this grow
        /// knows work happened without diffing frames.</summary>
        public long Publishes { get { return Interlocked.Read(ref _publishes); } }

        /// <summary>Times the decoder picked up where it left off instead
        /// of restarting. The number that proves "incremental" — a session
        /// whose resumes stay at zero while frames keep arriving is
        /// re-decoding, whatever the comment says.</summary>
        public long Resumes { get { return Interlocked.Read(ref _resumes); } }

        /// <summary>Tell the session how long the stream is now. Called by
        /// acquisition; does not itself decode anything.</summary>
        public void NoteStreamSamples(long samples)
        {
            if (samples < 0) throw new ArgumentOutOfRangeException("samples");
            lock (_writeGate)
            {
                if (samples > _streamSamples)
                {
                    _streamSamples = samples;
                    // F-37: republish so the snapshot readers hold (and its
                    // Complete/Coverage) reflect the growth. A snapshot frozen
                    // at 100/100 said "Complete" for a 200-sample stream
                    // until the next Extend happened to run.
                    Publish();
                }
            }
        }

        /// <summary>Extend the decode. <paramref name="decode"/> is handed
        /// the sample the session stopped at and returns what it managed
        /// to do from there.
        ///
        /// <para>The contract that makes coverage honest: the callback
        /// reports <see cref="DecodeStep.ConsumedThrough"/> — how far it
        /// ACTUALLY got — and that is what advances the cursor. A callback
        /// that stops early leaves the rest undecoded and the next call
        /// resumes there, rather than the session assuming the block was
        /// finished because it was offered.</para></summary>
        public DecodeSnapshot Extend(Func<long, DecodeStep> decode)
        {
            if (decode == null) throw new ArgumentNullException("decode");
            lock (_writeGate)
            {
                long resumeAt = _decodedThrough;
                DecodeStep step = decode(resumeAt);
                if (step == null) return Snapshot;

                if (step.ConsumedThrough < resumeAt)
                {
                    throw new InvalidOperationException(
                        "A decode step may not move the cursor backwards: resumed at "
                        + resumeAt + ", reported " + step.ConsumedThrough + ".");
                }
                if (resumeAt > 0) Interlocked.Increment(ref _resumes);

                if (step.Frames != null)
                {
                    for (int i = 0; i < step.Frames.Count; i++) _frames.Add(step.Frames[i]);
                }
                if (step.GapStart < step.GapEnd)
                {
                    _gapStarts.Add(step.GapStart);
                    _gapEnds.Add(step.GapEnd);
                }
                _decodedThrough = step.ConsumedThrough;
                if (_decodedThrough > _streamSamples) _streamSamples = _decodedThrough;

                return Publish();
            }
        }

        /// <summary>A retry explicitly covered a previously missing interval.
        /// Subtract it from recorded gaps, preserving uncovered portions.
        /// This is separate from Extend: the forward cursor must never move
        /// backwards just to let an old hole be decoded.</summary>
        public DecodeSnapshot CoverGap(long start, long end)
        {
            lock (_writeGate)
            {
                if (start < 0 || end < start || end > _decodedThrough)
                    throw new ArgumentOutOfRangeException("end");
                if (start == end) return Snapshot;
                for (int i = _gapStarts.Count - 1; i >= 0; i--)
                {
                    long lo = _gapStarts[i], hi = _gapEnds[i];
                    if (end <= lo || start >= hi) continue;
                    if (start <= lo && end >= hi)
                    {
                        _gapStarts.RemoveAt(i);
                        _gapEnds.RemoveAt(i);
                    }
                    else if (start <= lo) _gapStarts[i] = end;
                    else if (end >= hi) _gapEnds[i] = start;
                    else
                    {
                        _gapEnds[i] = start;
                        _gapStarts.Insert(i + 1, end);
                        _gapEnds.Insert(i + 1, hi);
                    }
                }
                return Publish();
            }
        }

        /// <summary>Build the frozen view and swap it in. The ONLY place a
        /// reader-visible object is created, and it is created complete:
        /// no reader can ever observe a half-filled snapshot because no
        /// snapshot is ever published before it is finished.</summary>
        private DecodeSnapshot Publish()
        {
            _generation++;
            var snapshot = new DecodeSnapshot(_generation, _decodedThrough,
                _streamSamples, _frames.ToArray(), _gapStarts.ToArray(),
                _gapEnds.ToArray());
            Volatile.Write(ref _published, snapshot);
            Interlocked.Increment(ref _publishes);
            return snapshot;
        }

        /// <summary>Start over — a new capture, not a new view of the old
        /// one. Publishes the empty snapshot so readers see the reset
        /// through the same mechanism as every other change.</summary>
        public void Reset()
        {
            lock (_writeGate)
            {
                _frames.Clear();
                _gapStarts.Clear();
                _gapEnds.Clear();
                _decodedThrough = 0;
                _streamSamples = 0;
                Publish();
            }
        }
    }

    /// <summary>R681 (B06) — what one incremental step achieved.</summary>
    public sealed class DecodeStep
    {
        /// <summary>The sample this step genuinely looked through. The
        /// session's cursor becomes exactly this — so a step that stopped
        /// early is resumed, not skipped.</summary>
        public long ConsumedThrough;
        /// <summary>Frames produced by this step, in time order.</summary>
        public List<DecodedLogicFrame> Frames;
        /// <summary>A span this step could not decode (seam, refusal).
        /// Leave Start == End for none.</summary>
        public long GapStart;
        public long GapEnd;
    }
}
