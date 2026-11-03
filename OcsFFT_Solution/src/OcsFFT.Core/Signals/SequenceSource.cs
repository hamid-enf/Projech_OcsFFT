// =====================================================================
// ENF OcsFFT — Core / Signals / SequenceSource.cs
// ---------------------------------------------------------------------------
// R159 (E4.7): SEQUENCE + BURST (G2+G3) — "the segment playlist
// (repeats/waits/jumps) + N-cycle/gated output — ONE ENGINE, both
// features."
//
// THE ENGINE: a sample-driven state machine over steps —
//   WAVEFORM(source, samples, repeats): play the source for `samples`
//     per repeat, `repeats` times. The source is chunk-continuous
//     WITHIN the step (seamless repeats — 3 repeats of a tone are ONE
//     continuous tone) and RESET at every (re)ENTRY of the step. A
//     sub-source's SHORT return (a non-looping arbitrary table spent)
//     ends the STEP early — documented, never padded.
//   WAIT(samples, idle): the idle level, exact.
//   JUMP(target, times): redirect to `target`; fires `times` times
//     (>= 0 — 0 = never, an immediate no-op fall-through; Burst with
//     count 1 builds exactly that), then falls through. Consumes zero
//     samples.
// End of sequence → loop to step 0 (the playlist loops forever,
// documented). GUARD: a full pass that emits ZERO samples (a graph of
// exhausted jumps with no wave/wait reachable) throws
// InvalidOperationException — never a silent infinite loop.
//
// BURST = THE SAME ENGINE, configured: [WAVE(burst), optional WAIT(period −
// burst, idle), JUMP(0, count − 1), WAIT(long.MaxValue, idle)] — the
// N-cycle gated output. The count pin: 1..1,000,000 (the AFG31000 scan
// anchor, "burst 1..10⁶"). The terminal wait rests at the idle level —
// for practical streams forever (long.MaxValue samples ≈ 29 years at
// 10 GS/s; documented, not hidden).
//
// Determinism + chunk continuity follow the house rules (see
// SignalGenerator.cs header). All goldens are the Python mirror's
// output (mirror_r159.py, computed BEFORE this file).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One playlist step: a waveform segment, a wait, or a
    /// jump.</summary>
    public sealed class SequenceStep
    {
        /// <summary>The step kinds.</summary>
        public enum StepKind
        {
            Waveform,
            Wait,
            Jump
        }

        /// <summary>What this step is.</summary>
        public StepKind Kind;
        /// <summary>Waveform: the source to play.</summary>
        public ISampleSource Source;
        /// <summary>Waveform/Wait: samples per repeat.</summary>
        public long Samples;
        /// <summary>Waveform/Wait: how many repeats (>= 1).</summary>
        public int Repeats = 1;
        /// <summary>Wait: the idle level.</summary>
        public double IdleLevel;
        /// <summary>Jump: the target step index.</summary>
        public int TargetIndex = -1;
        /// <summary>R222 (SL-5, the Keysight canon): the per-step output
        /// flags — exposed live while the step plays (routing them onto the
        /// 16 output lines is the transport epoch's job).</summary>
        public bool SyncFlag;
        public bool MarkerFlag;
        /// <summary>Jump: how many times this jump fires before it
        /// falls through (>= 0; zero falls through immediately).</summary>
        public int JumpTimes = 1;

        /// <summary>A waveform segment: the source played for
        /// `samples` per repeat, `repeats` times.</summary>
        public static SequenceStep Waveform(ISampleSource source, long samples, int repeats)
        {
            return new SequenceStep { Kind = StepKind.Waveform, Source = source, Samples = samples, Repeats = repeats };
        }

        /// <summary>An idle segment at an exact level.</summary>
        public static SequenceStep Wait(long samples, double idleLevel)
        {
            return new SequenceStep { Kind = StepKind.Wait, Samples = samples, IdleLevel = idleLevel, Repeats = 1 };
        }

        /// <summary>A jump to a target step; fires `times` times
        /// (>= 0 — 0 = an immediate no-op fall-through), then falls
        /// through.</summary>
        public static SequenceStep Jump(int targetIndex, int times)
        {
            return new SequenceStep { Kind = StepKind.Jump, TargetIndex = targetIndex, JumpTimes = times };
        }
    }

    /// <summary>The segment playlist: waveform/wait/jump steps, looping
    /// — and (via Burst) the N-cycle gated output. ONE engine, both
    /// features. Step definitions are copied when constructed; later edits
    /// need a new sequence. The child sources themselves remain shared and
    /// must not be operated on concurrently by another owner.</summary>
    public sealed class SequenceSource : ISampleSource
    {
        /// <summary>The burst count pin (the AFG31000 scan anchor).</summary>
        public const long MaxBurstCount = 1000000;

        private readonly SequenceStep[] _steps;
        private readonly int[] _jumpFired;
        private int _index;
        private long _sampleInRepeat;
        private int _repeatIndex;
        private bool _passEmitted = true;
        private bool _faulted;             // a failed call may have consumed a partial source chunk
        // R222 (SL-5): the trigger-advance machinery + the live step state.
        private SequenceAdvanceMode _advanceMode;
        private bool _holding;
        private bool _advanceArmed;
        private double _holdLevel;

        /// <summary>R222 (SL-5): the software trigger — in Trigger advance
        /// mode, each call releases ONE step boundary.</summary>
        public void SoftwareTrigger()
        {
            _advanceArmed = true;
        }

        /// <summary>R222 (SL-5): true while the sequence is parked at a step
        /// boundary, holding the last sample, waiting for the trigger.</summary>
        public bool WaitingForTrigger
        {
            get { return _holding; }
        }

        /// <summary>R222 (SL-5): the live step state (the lab's readout).</summary>
        public int CurrentStepIndex
        {
            get { return _index; }
        }

        public bool CurrentSync
        {
            get { return _steps[_index].SyncFlag; }
        }

        public bool CurrentMarker
        {
            get { return _steps[_index].MarkerFlag; }
        }

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        public SequenceSource(double sampleRateHz, IList<SequenceStep> steps)
            : this(sampleRateHz, steps, SequenceAdvanceMode.Auto)
        {
        }

        /// <summary>R222 (SL-5): the advance law — Auto (free-run loop, the
        /// classic) or Trigger (each step boundary WAITS for the software
        /// trigger; while waiting the output HOLDS the last sample).</summary>
        public SequenceSource(double sampleRateHz, IList<SequenceStep> steps,
                              SequenceAdvanceMode advanceMode)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (advanceMode != SequenceAdvanceMode.Auto && advanceMode != SequenceAdvanceMode.Trigger)
                throw new ArgumentOutOfRangeException("advanceMode", "The sequence advance mode must be Auto or Trigger.");
            if (steps == null) throw new ArgumentNullException("steps");
            int count = steps.Count;
            if (count == 0)
                throw new ArgumentException("The sequence needs at least one step.");
            // Snapshot each definition once BEFORE validation. Otherwise a
            // caller can change a validated step, or an IList can return a
            // different object between validation and the later copy. The
            // child source is deliberately not cloned. Callers must still
            // serialize construction against edits to individual fields.
            var captured = new SequenceStep[count];
            // R159b: no eager all-jump rejection here - the RUNTIME
            // no-progress guard owns the zero-emission case (the mirror
            // contract: an all-jump playlist throws InvalidOperationException
            // from Generate, never ArgumentException from the ctor). And a
            // zero-times jump is LEGITIMATE (an immediate no-op fall-through
            // - Burst with count 1 builds exactly that).
            for (int i = 0; i < count; i++)
            {
                SequenceStep original = steps[i];
                if (original == null)
                    throw new ArgumentException("Step " + i + " is empty.");
                var step = new SequenceStep
                {
                    Kind = original.Kind, Source = original.Source, Samples = original.Samples,
                    Repeats = original.Repeats, IdleLevel = original.IdleLevel,
                    TargetIndex = original.TargetIndex, JumpTimes = original.JumpTimes,
                    SyncFlag = original.SyncFlag, MarkerFlag = original.MarkerFlag
                };
                if (step.Kind == SequenceStep.StepKind.Waveform)
                {
                    if (step.Source == null)
                        throw new ArgumentException("Step " + i + " (waveform) needs a source.");
                    if (step.Source.SampleRateHz != sampleRateHz)
                        throw new ArgumentException("Step " + i + "'s source sample rate must match the sequence sample rate.");
                    if (step.Samples <= 0)
                        throw new ArgumentOutOfRangeException("steps", "Step " + i + " (waveform) needs a positive sample budget.");
                    if (step.Repeats < 1)
                        throw new ArgumentOutOfRangeException("steps", "Step " + i + " needs repeats >= 1.");
                }
                else if (step.Kind == SequenceStep.StepKind.Wait)
                {
                    if (step.Samples <= 0)
                        throw new ArgumentOutOfRangeException("steps", "Step " + i + " (wait) needs a positive duration.");
                    if (step.Repeats < 1)
                        throw new ArgumentOutOfRangeException("steps", "Step " + i + " needs repeats >= 1.");
                    if (double.IsNaN(step.IdleLevel) || double.IsInfinity(step.IdleLevel))
                        throw new ArgumentOutOfRangeException("steps", "Step " + i + " (wait) needs a finite idle level.");
                }
                else if (step.Kind == SequenceStep.StepKind.Jump)
                {
                    if (step.TargetIndex < 0 || step.TargetIndex >= count)
                        throw new ArgumentOutOfRangeException("steps", "Step " + i + " (jump) targets step "
                            + step.TargetIndex + " - outside 0.." + (count - 1) + ".");
                    if (step.JumpTimes < 0)
                        throw new ArgumentOutOfRangeException("steps", "Step " + i + " (jump) needs times >= 0 (0 = an immediate no-op fall-through).");
                }
                else
                    throw new ArgumentOutOfRangeException("steps", "Step " + i + " has an unknown kind.");
                captured[i] = step;
            }

            SampleRateHz = sampleRateHz;
            _advanceMode = advanceMode;
            _steps = captured;
            _jumpFired = new int[_steps.Length];
            Reset();
        }

        /// <summary>The N-cycle gated output — THE SAME ENGINE,
        /// configured: [WAVE(burst), optional WAIT(period − burst, idle),
        /// JUMP(0, count − 1), WAIT(~forever, idle)]. Equal period and burst
        /// length means adjacent bursts without a zero-length wait. Count pin:
        /// 1..1,000,000 (the AFG31000 scan anchor).</summary>
        public static SequenceSource Burst(ISampleSource source, long burstSamples,
            long periodSamples, long burstCount, double idleLevel)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (burstSamples <= 0)
                throw new ArgumentOutOfRangeException("burstSamples", "The burst length must be positive.");
            if (periodSamples < burstSamples)
                throw new ArgumentOutOfRangeException("periodSamples",
                    "The burst period must be at least the burst length (" + burstSamples + " samples).");
            if (burstCount < 1 || burstCount > MaxBurstCount)
                throw new ArgumentOutOfRangeException("burstCount",
                    "The burst count must be 1.." + MaxBurstCount + " (the instrument anchor).");
            var steps = new List<SequenceStep>();
            steps.Add(SequenceStep.Waveform(source, burstSamples, 1));
            if (periodSamples > burstSamples)
                steps.Add(SequenceStep.Wait(periodSamples - burstSamples, idleLevel));
            steps.Add(SequenceStep.Jump(0, (int)(burstCount - 1)));
            steps.Add(SequenceStep.Wait(long.MaxValue, idleLevel));
            return new SequenceSource(source.SampleRateHz, steps);
        }

        public void Reset()
        {
            // A child reset may throw. Never silently re-enable this sequence
            // until the complete reset/first step entry has succeeded.
            _faulted = true;
            _advanceArmed = false;
            _holdLevel = 0.0;
            _index = 0;
            _sampleInRepeat = 0;
            _repeatIndex = 0;
            for (int i = 0; i < _jumpFired.Length; i++) _jumpFired[i] = 0;
            _passEmitted = true;
            EnterStep(0);
            SamplesEmitted = 0;
            _faulted = false;
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            if (count == 0) return new double[0];
            if (_faulted)
                throw new InvalidOperationException("The sequence is faulted; reset before generating again. A failed call did not return its partial output.");
            if (SamplesEmitted > long.MaxValue - count)
                throw new InvalidOperationException("The sequence sample counter is exhausted.");
            try { return GenerateCore(count); }
            catch
            {
                // A source may already have advanced, including after a
                // partial chunk. Its unseen tail is not safe to synthesize.
                _faulted = true;
                throw;
            }
        }

        private double[] GenerateCore(int count)
        {
            var chunk = new double[count];
            int filled = 0;
            while (filled < count)
            {
                // R222 (SL-5): parked at a boundary — hold the last sample
                // until the software trigger releases the sequence.
                if (_holding)
                {
                    if (_advanceArmed)
                    {
                        _advanceArmed = false;
                        _holding = false;
                        AdvanceForced();
                        continue;
                    }
                    for (int i = filled; i < count; i++) chunk[i] = _holdLevel;
                    SamplesEmitted += count; // held values were emitted too
                    return chunk;
                }
                SequenceStep step = _steps[_index];
                if (step.Kind == SequenceStep.StepKind.Jump)
                {
                    if (_jumpFired[_index] < step.JumpTimes)
                    {
                        _jumpFired[_index]++;
                        _index = step.TargetIndex;
                        EnterStep(_index);
                        continue;
                    }
                    Advance();
                    continue;
                }
                long need = step.Samples - _sampleInRepeat;
                if (need <= 0)
                {
                    _repeatIndex++;
                    if (_repeatIndex >= step.Repeats)
                    {
                        Advance();
                    }
                    else
                    {
                        _sampleInRepeat = 0;
                    }
                    continue;
                }
                int take = (int)Math.Min(need, count - filled);
                int got;
                if (step.Kind == SequenceStep.StepKind.Wait)
                {
                    for (int i = 0; i < take; i++) chunk[filled + i] = step.IdleLevel;
                    got = take;
                }
                else
                {
                    double[] sub = step.Source.Generate(take);
                    if (sub == null || sub.Length > take)
                        throw new InvalidOperationException("The sequence source returned a null or oversized block; reset before retrying.");
                    for (int i = 0; i < sub.Length; i++) chunk[filled + i] = sub[i];
                    got = sub.Length;
                }
                if (got > 0)
                {
                    _holdLevel = chunk[filled + got - 1];   // R222: the hold level
                    _passEmitted = true; // a dry source is not progress
                }
                _sampleInRepeat += got;
                filled += got;
                if (got < take)
                {
                    // a short return ends the STEP early — documented
                    Advance();
                }
                else if (_sampleInRepeat >= step.Samples)
                {
                    _repeatIndex++;
                    if (_repeatIndex >= step.Repeats)
                    {
                        Advance();
                    }
                    else
                    {
                        _sampleInRepeat = 0;
                    }
                }
            }
            SamplesEmitted += count;
            return chunk;
        }

        private void EnterStep(int index)
        {
            _sampleInRepeat = 0;
            _repeatIndex = 0;
            _holding = false;   // R222: a new step always plays
            if (_steps[index].Kind == SequenceStep.StepKind.Waveform
                && _steps[index].Source != null)
            {
                _steps[index].Source.Reset();
            }
        }

        private void Advance()
        {
            // R222 (SL-5): the Keysight "advance on trigger" law — at a step
            // boundary in Trigger mode the output HOLDS the last emitted
            // sample until SoftwareTrigger() fires. The first boundary after
            // construction also waits (the AFG "wait for trigger" start).
            if (_advanceMode == SequenceAdvanceMode.Trigger && _passEmitted)
            {
                _holding = true;
                _advanceArmed = false;
                return;
            }
            AdvanceForced();
        }

        /// <summary>The ungated advance (the trigger release path).</summary>
        private void AdvanceForced()
        {
            int previousIndex = _index;
            _index++;
            if (_index >= _steps.Length)
            {
                if (!_passEmitted)
                {
                    // Leave the last visited step addressable for diagnostics
                    // while the fault waits for Reset.
                    _index = previousIndex;
                    throw new InvalidOperationException(
                        "The sequence cannot advance - a full pass emitted no samples (exhausted jumps or dry sources).");
                }
                _passEmitted = false;
                _index = 0;
                for (int i = 0; i < _jumpFired.Length; i++) _jumpFired[i] = 0;
            }
            EnterStep(_index);
        }
    }
}
