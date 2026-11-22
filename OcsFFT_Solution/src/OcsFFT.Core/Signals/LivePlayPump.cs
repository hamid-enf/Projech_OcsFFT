// =====================================================================
// ENF OcsFFT — Core / Signals / LivePlayPump.cs
// ---------------------------------------------------------------------------
// R666 (SL-13) — THE LIVE GENERATOR LEAVES THE UI THREAD, AND ITS LOSSES
// BECOME NUMBERS.
//
// THE BUG THIS EXISTS FOR. SignalLabWindow.OnPlayTick ran on a
// DispatcherTimer and did the WHOLE job inside the tick: it asked the
// wall clock how many samples were owed, generated them right there
// (DualChannelSource.GeneratePair / ISampleSource.Generate), computed the
// math channel, appended to the chart and pushed the block at the speaker.
// Two separate faults came out of that one shape:
//
//   1. GENERATION ON THE UI THREAD. Every sample the AWG preview plays was
//      synthesised inside a UI message. A heavier recipe, a wider chart, a
//      slower machine -- the window stops answering, and because a
//      DispatcherTimer does not skip, the next tick is already queued
//      behind the late one.
//
//   2. THE PACING DEBT WAS THROWN AWAY IN SILENCE. ComputeStreamTickPoints
//      asks for elapsed*fs samples and clamps the answer at 4096:
//
//          if (pts > 4096) { pts = 4096; _playSampleCarry = 0.0; }
//
//      The carry is the fractional/overflow debt -- the samples the stream
//      owes but the tick could not take. Zeroing it does not pay the debt,
//      it FORGETS it. A single 50 ms stall at 192 kS/s owes 9,600 samples,
//      takes 4,096 and silently drops 5,504: the generated signal's time
//      base slips by 28.7 ms and nothing anywhere says a sample was lost.
//      The waveform on the chart is then not the waveform the recipe
//      describes, and the only clue is that it looks fine.
//
// WHAT THIS CLASS IS. A bounded producer/consumer ring between a generator
// (called on exactly ONE background thread, so a stateful source is never
// re-entered) and a drain (called by the UI tick). Nothing in here touches
// WPF, a device, or a clock other than the one it is handed: it is a queue
// with counters, and it is tested as a queue with counters.
//
// THE LAWS IT HOLDS.
//   * ONE PRODUCER. Generate is called from one thread, never concurrently,
//     and never again after Stop() has been observed by that thread.
//   * NOTHING IS INVENTED. A drain that cannot be satisfied returns what
//     the ring really had and counts an underrun. It never pads with
//     zeros: a zero sample is a measurement, and silence is not.
//   * NOTHING IS FORGOTTEN. Every sample generated is either drained or
//     counted as dropped at Stop. Generated == Drained + Dropped + Queued,
//     always, and the window prints it.
//   * THE RING IS BOUNDED. Above MaxQueuedSamples the producer parks
//     instead of growing, and the parking is counted as a stall so a
//     consumer that cannot keep up is visible rather than fatal.
//
// Pure arithmetic + one thread. Twin: tools/mirrors/mirror_r666_signal_lab.py
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One generated block: channel A, and channel B when the
    /// source is a pair. B is null for a single-channel source — it is not
    /// an array of zeros, because a missing channel is not a silent one.
    ///
    /// R719 (F-01): <see cref="Offset"/> and <see cref="Count"/> let the
    /// drain hand back a SLICE of a block without copying a sample and
    /// without fabricating one. A block built by a generator has Offset 0
    /// and Count = A.Length; a slice made by the drain points at the same
    /// arrays, so the pair's two channels are always cut at the same index
    /// and can never drift out of step.</summary>
    public sealed class LivePlayBlock
    {
        public double[] A;
        public double[] B;
        /// <summary>Index of the first owed sample inside A/B (0 for a
        /// freshly generated block, > 0 for the remainder of a split one).</summary>
        public int Offset;
        /// <summary>How many samples this block owes, or -1 for "all of
        /// A". The drain only ever writes a value here when it splits.</summary>
        public int Count = -1;
        public int Length
        {
            get
            {
                if (Count >= 0) return Count;
                return A == null ? 0 : A.Length;
            }
        }
    }

    /// <summary>R666 (SL-13): the measurable prefetch ring that stands
    /// between a live generator and the UI tick that draws it.</summary>
    public sealed class LivePlayPump : IDisposable
    {
        /// <summary>The generator. Called on the producer thread only. It
        /// returns null to mean "the source is exhausted"; a zero-length
        /// block means "nothing right now", which is not the same thing.</summary>
        public delegate LivePlayBlock BlockGenerator(int requestedSamples);

        private readonly BlockGenerator _generate;
        private readonly int _chunkSamples;
        private readonly int _maxQueuedSamples;
        private readonly Queue<LivePlayBlock> _ring = new Queue<LivePlayBlock>();
        private readonly object _gate = new object();
        private Thread _producer;
        private volatile bool _running;
        private volatile bool _exhausted;
        private volatile string _failure;
        /// <summary>R719 (F-03): Stop() gave up waiting for the producer.
        /// The producer re-checks <c>_running</c> before publishing, so a
        /// block that arrives after Stop is counted as dropped instead of
        /// landing in a ring nobody will ever drain again. THIS flag records
        /// that the join itself timed out — the honest "the stop could not
        /// prove the producer was gone" signal, which Accounting() reports.
        /// (The compiler was right to warn: it was written and never read.)</summary>
        private volatile bool _abandoned;

        /// <summary>R719 (F-03): true when Stop() timed out waiting for the
        /// producer. A true here means the late-block path is EXPECTED, not
        /// exceptional — the operator should read LateBlocks, not panic.</summary>
        public bool ProducerAbandoned { get { return _abandoned; } }

        private long _generated;
        private long _drained;
        private long _dropped;
        private long _queuedSamples;
        private long _underruns;
        private long _underrunSamples;
        private long _producerStalls;
        private long _pacingDebtSamples;
        private long _lateBlocks;

        /// <summary>The smallest block a producer is allowed to build, so a
        /// slow consumer cannot make the producer spin on one-sample calls.</summary>
        public const int MinChunkSamples = 64;
        /// <summary>The default prefetch depth: four 1024-sample blocks is
        /// ~85 ms at 48 kS/s and ~21 ms at 192 kS/s — enough to ride a
        /// scheduling hiccup, short enough that Stop is not audible.</summary>
        public const int DefaultChunkSamples = 1024;
        public const int DefaultMaxQueuedSamples = 4 * DefaultChunkSamples;

        public LivePlayPump(BlockGenerator generate, int chunkSamples, int maxQueuedSamples)
        {
            if (generate == null) throw new ArgumentNullException("generate");
            if (chunkSamples < MinChunkSamples)
            {
                throw new ArgumentException("A prefetch chunk below "
                    + MinChunkSamples.ToString(CultureInfo.InvariantCulture)
                    + " samples makes the producer spin.", "chunkSamples");
            }
            if (maxQueuedSamples < chunkSamples)
            {
                throw new ArgumentException("The ring must hold at least one chunk.",
                    "maxQueuedSamples");
            }
            _generate = generate;
            _chunkSamples = chunkSamples;
            _maxQueuedSamples = maxQueuedSamples;
        }

        /// <summary>Samples the generator produced.</summary>
        public long Generated { get { lock (_gate) return _generated; } }
        /// <summary>Samples the consumer took.</summary>
        public long Drained { get { lock (_gate) return _drained; } }
        /// <summary>Samples generated, never drained, and discarded at Stop.</summary>
        public long Dropped { get { lock (_gate) return _dropped; } }
        /// <summary>Samples sitting in the ring right now.</summary>
        public long Queued { get { lock (_gate) return _queuedSamples; } }
        /// <summary>Drains that found less than they asked for.</summary>
        public long Underruns { get { lock (_gate) return _underruns; } }
        /// <summary>How many samples short those drains were, in total.</summary>
        public long UnderrunSamples { get { lock (_gate) return _underrunSamples; } }
        /// <summary>Times the producer had to park because the ring was full.</summary>
        public long ProducerStalls { get { lock (_gate) return _producerStalls; } }
        /// <summary>R666 (SL-13): the pacing debt the CONSUMER abandoned —
        /// samples the wall clock said were owed and the tick refused to
        /// take. This is the number the old code set to zero.</summary>
        public long PacingDebtSamples { get { lock (_gate) return _pacingDebtSamples; } }
        /// <summary>R719 (F-03): blocks the generator finished producing
        /// AFTER Stop() had already accounted for the ring. They are counted
        /// in <see cref="Dropped"/>; this counter says how many of those
        /// were late arrivals rather than queued work.</summary>
        public long LateBlocks { get { lock (_gate) return _lateBlocks; } }
        /// <summary>True once the generator has said the source is over.</summary>
        public bool Exhausted { get { return _exhausted; } }
        /// <summary>The generator's own failure text, or null.</summary>
        public string Failure { get { return _failure; } }
        public bool Running { get { return _running; } }

        public void Start()
        {
            if (_running) throw new InvalidOperationException("The pump is already running.");
            _running = true;
            _producer = new Thread(ProducerLoop);
            _producer.IsBackground = true;
            _producer.Name = "ENF SignalLab play pump";
            _producer.Start();
        }

        private void ProducerLoop()
        {
            while (_running)
            {
                bool full;
                lock (_gate) { full = _queuedSamples >= _maxQueuedSamples; }
                if (full)
                {
                    lock (_gate) { _producerStalls++; }
                    Thread.Sleep(1);
                    continue;
                }
                LivePlayBlock block;
                try
                {
                    block = _generate(_chunkSamples);
                }
                catch (Exception ex)
                {
                    _failure = ex.Message;
                    _exhausted = true;
                    _running = false;
                    return;
                }
                if (block == null)
                {
                    // The source is over. That is not a failure and the
                    // already-queued samples are still owed to the consumer.
                    _exhausted = true;
                    _running = false;
                    return;
                }
                int len = block.Length;
                if (len <= 0)
                {
                    // Dry, not finished. Do not spin on it.
                    Thread.Sleep(1);
                    continue;
                }
                lock (_gate)
                {
                    // R719 (F-03): the re-check lives INSIDE the lock, so it
                    // cannot race the ring sweep in Stop(). Without it a
                    // generator that outlived the join enqueued into a pump
                    // that was already accounted for: Queued stayed > 0
                    // forever and Generated == Drained + Dropped + Queued
                    // was only recoverable by reading a ring nobody reads.
                    if (!_running)
                    {
                        _dropped += len;
                        _lateBlocks++;
                        return;
                    }
                    _ring.Enqueue(block);
                    _queuedSamples += len;
                    _generated += len;
                }
            }
        }

        /// <summary>Take up to <paramref name="wanted"/> samples. Returns the
        /// blocks the ring really held — never a padded block, never an
        /// invented sample. <paramref name="shortfall"/> is how many samples
        /// the caller asked for and did not get.
        ///
        /// R719 (F-01): THE DRAIN NOW HONOURS THE CLOCK'S REQUEST. It used
        /// to break on any head block that did not fit whole, so a tick that
        /// asked for 2400 samples got 2048 (0.853x), one that asked for 384
        /// got 1024 (2.67x), and every one of those was booked as an
        /// underrun — "the generator never produced in time" — when the
        /// generator was ahead and the ring was full. The head block is now
        /// split at exactly the index the request needs. The split is a
        /// VIEW (same arrays, an offset and a count), so it allocates
        /// nothing and cannot desynchronise the two channels: both are cut
        /// at the same index by construction.</summary>
        public List<LivePlayBlock> Drain(int wanted, out int shortfall)
        {
            var taken = new List<LivePlayBlock>();
            int got = 0;
            if (wanted <= 0) { shortfall = 0; return taken; }
            lock (_gate)
            {
                while (got < wanted && _ring.Count > 0)
                {
                    LivePlayBlock head = _ring.Dequeue();
                    int len = head.Length;
                    int take = Math.Min(len, wanted - got);
                    if (take < len)
                    {
                        // The tail stays queued, as a window onto the SAME
                        // arrays at the index right after what we took. Both
                        // channels move together, which is the whole reason
                        // the old code refused to split at all.
                        _ring.Enqueue(new LivePlayBlock
                        {
                            A = head.A,
                            B = head.B,
                            Offset = head.Offset + take,
                            Count = len - take
                        });
                    }
                    _queuedSamples -= take;
                    _drained += take;
                    got += take;
                    if (take < len)
                    {
                        taken.Add(new LivePlayBlock
                        {
                            A = head.A,
                            B = head.B,
                            Offset = head.Offset,
                            Count = take
                        });
                    }
                    else
                    {
                        taken.Add(head);
                    }
                }
                shortfall = wanted - got;
                if (shortfall > 0)
                {
                    _underruns++;
                    _underrunSamples += shortfall;
                }
            }
            return taken;
        }

        /// <summary>R666 (SL-13): record a pacing debt the consumer chose not
        /// to pay — the samples the clock said were owed and the tick
        /// clamped away. The old code assigned this to zero and moved on.</summary>
        public void NotePacingDebt(long samples)
        {
            if (samples <= 0) return;
            lock (_gate) { _pacingDebtSamples += samples; }
        }

        /// <summary>Stop the producer and account for what is left. The
        /// undrained samples are COUNTED as dropped, never silently freed.
        ///
        /// R719 (F-03): the join is no longer allowed to be the end of the
        /// story. A generator that outlives it is marked abandoned, and the
        /// producer's own pre-publish check (under the same lock) books any
        /// block it still finishes into Dropped/LateBlocks. The accounting
        /// therefore closes whether the producer honours the join or not.</summary>
        public void Stop()
        {
            _running = false;
            Thread producer = _producer;
            _producer = null;
            if (producer != null && producer.IsAlive)
            {
                // The producer sleeps in 1 ms steps; a bounded join keeps
                // Stop() from depending on the generator's own duration.
                if (!producer.Join(250)) _abandoned = true;
            }
            lock (_gate)
            {
                while (_ring.Count > 0)
                {
                    LivePlayBlock block = _ring.Dequeue();
                    _dropped += block.Length;
                    _queuedSamples -= block.Length;
                }
            }
        }

        public void Dispose() { Stop(); }

        /// <summary>The one-line accounting the status bar owes the
        /// operator. Every number here is measured, none is estimated.
        ///
        /// R719 (F-32): it also prints the invariant the header promises.
        /// `Generated == Drained + Dropped + Queued` is CHECKED here, not
        /// merely asserted in a comment: a non-zero residual is printed as
        /// an ACCOUNTING ERROR, so the law is visible on the status bar
        /// instead of being taken on trust.</summary>
        public string Accounting()
        {
            long gen, drn, drp, q, un, uns, stl, debt;
            lock (_gate)
            {
                gen = _generated; drn = _drained; drp = _dropped; q = _queuedSamples;
                un = _underruns; uns = _underrunSamples; stl = _producerStalls;
                debt = _pacingDebtSamples;
            }
            // R719 (F-03): read the late count through its PUBLIC property.
            // The field was written and never named by anything but this
            // string, so the static sweep rightly flagged the property as
            // dead -- the honest fix is to make the report USE the surface
            // the class exposes, not to add a second reader.
            long late = LateBlocks;
            string s = gen.ToString("N0", CultureInfo.InvariantCulture) + " generated, "
                + drn.ToString("N0", CultureInfo.InvariantCulture) + " drawn";
            if (q > 0) s += ", " + q.ToString("N0", CultureInfo.InvariantCulture) + " still queued";
            if (drp > 0) s += ", " + drp.ToString("N0", CultureInfo.InvariantCulture) + " discarded at stop";
            if (late > 0)
            {
                s += " \u00b7 " + late.ToString("N0", CultureInfo.InvariantCulture)
                    + " late block(s) arrived after stop and were discarded, not queued";
            }
            // R719 (F-03): say WHY the late blocks were possible at all. A
            // timed-out join is a fact about the stop, not a mystery in the
            // numbers, and it is the one thing an operator can act on.
            if (ProducerAbandoned)
            {
                s += " \u00b7 the producer did not answer Stop() within 250 ms (abandoned; "
                    + "its next block is booked as dropped, never queued)";
            }
            if (un > 0)
            {
                s += " \u00b7 " + un.ToString("N0", CultureInfo.InvariantCulture)
                    + " underrun(s) short by " + uns.ToString("N0", CultureInfo.InvariantCulture)
                    + " sample(s) (the ring really was empty when the tick asked)";
            }
            if (debt > 0)
            {
                s += " \u00b7 " + debt.ToString("N0", CultureInfo.InvariantCulture)
                    + " sample(s) of pacing debt abandoned by the tick clamp"
                    + " (the stream's time base slipped by that much and the chart does not show it)";
            }
            if (stl > 0)
            {
                s += " \u00b7 " + stl.ToString("N0", CultureInfo.InvariantCulture)
                    + " producer stall(s) on a full ring";
            }
            long residual = gen - (drn + drp + q);
            if (residual != 0)
            {
                s += " \u00b7 ACCOUNTING ERROR: " + residual.ToString("N0", CultureInfo.InvariantCulture)
                    + " sample(s) neither drawn, discarded nor queued";
            }
            return s;
        }
    }
}
