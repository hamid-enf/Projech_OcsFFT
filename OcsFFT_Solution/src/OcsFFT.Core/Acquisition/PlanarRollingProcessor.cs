using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>A synchronized block after low-rate averaging, channel front
    /// ends and rolling acquisition modes. Arrays are borrowed: Sample may
    /// alias the input, and decimation and streaming modes may reuse output
    /// arrays on a later call. Consumers that retain data must copy it before
    /// returning control to the processor.</summary>
    public sealed class PlanarProcessedBlock
    {
        public readonly double[][] ConditionedPlanes;
        public readonly double[][] AcquiredPlanes;
        public readonly ChannelFrontEndState[] ObservedFrontEnds;
        public readonly long StartG;
        public readonly int InputCount;
        public readonly bool SeamBefore, GapAfter, Estimated;
        public readonly double FrontEndRateHz, AcquiredRateHz;

        internal PlanarProcessedBlock(double[][] conditioned, double[][] acquired,
            ChannelFrontEndState[] observed, PlanarSynchronizedBlock source,
            bool seam, double frontEndRate, double acquiredRate)
        {
            ConditionedPlanes = conditioned; AcquiredPlanes = acquired; ObservedFrontEnds = observed;
            StartG = source.StartG; InputCount = source.Count; SeamBefore = seam;
            GapAfter = source.GapAfter; Estimated = source.Estimated;
            FrontEndRateHz = frontEndRate; AcquiredRateHz = acquiredRate;
        }
    }

    /// <summary>Single-owner streaming processor for synchronized calibrated
    /// planes. A block shares one input clock, geometry and discontinuity
    /// decision; the independent state machines keep decimation and pair/EMA/
    /// envelope carry across block boundaries. No state crosses a known gap.
    /// ScopeChannel filter history remains owned by the caller and is NOT
    /// reset on a gap, matching rolling ScopeChannel.Process semantics.
    /// No caller may use the supplied channels concurrently for processing.
    /// Processing is not transactional: an exception retires this processor,
    /// and a caller must stop the affected run rather than retry the block.
    /// </summary>
    public sealed class PlanarRollingProcessor
    {
        private sealed class Decimator
        {
            private double _sum;
            private int _count;
            private double[] _scratch0, _scratch1;
            public void Reset() { _sum = 0; _count = 0; }

            // A full slice with an odd factor can alternate between two
            // exact output lengths as carry changes. Keep at most two arrays
            // per plane; an occasional small tail must not evict both normal
            // sizes. Reset changes carry, not these borrowed scratch buffers.
            private double[] Output(int length)
            {
                if (length == 0) return Array.Empty<double>();
                if (_scratch0 != null && _scratch0.Length == length) return _scratch0;
                if (_scratch1 != null && _scratch1.Length == length) return _scratch1;
                var result = new double[length];
                if (_scratch0 == null) _scratch0 = result;
                else if (_scratch1 == null) _scratch1 = result;
                else if (_scratch0.Length <= _scratch1.Length && length > _scratch0.Length) _scratch0 = result;
                else if (_scratch1.Length < _scratch0.Length && length > _scratch1.Length) _scratch1 = result;
                return result;
            }

            public double[] Process(double[] samples, int factor)
            {
                if (factor == 1 || samples.Length == 0) return samples;
                int length = (int)(((long)_count + samples.Length) / factor);
                var output = Output(length);
                int j = 0;
                for (int i = 0; i < samples.Length; i++)
                {
                    _sum += samples[i];
                    if (++_count == factor)
                    {
                        output[j++] = _sum / factor;
                        _sum = 0; _count = 0;
                    }
                }
                return output;
            }
        }

        private readonly ScopeChannel[] _channels;
        private readonly Decimator[] _decimators;
        private readonly ScopeAcquisition.StreamPairs[] _pairs;
        private ScopeAcquisition.StreamAverager[] _averagers;
        private ScopeAcquisition.StreamEnvelope[] _envelopes;
        private bool _hasGeometry, _hasEnd, _gapAfter, _failed;
        private long _nextG;
        private AcquireMode _mode;
        private int _factor, _depth;
        private double _frontEndRate;

        public PlanarRollingProcessor(ScopeChannel[] channelsByPlane)
        {
            if (channelsByPlane == null || channelsByPlane.Length == 0)
                throw new ArgumentException("At least one channel is required.", "channelsByPlane");
            _channels = (ScopeChannel[])channelsByPlane.Clone();
            _decimators = new Decimator[_channels.Length];
            _pairs = new ScopeAcquisition.StreamPairs[_channels.Length];
            for (int p = 0; p < _channels.Length; p++)
            {
                if (_channels[p] == null) throw new ArgumentException("Every plane needs a front end.", "channelsByPlane");
                _decimators[p] = new Decimator();
                _pairs[p] = new ScopeAcquisition.StreamPairs();
            }
        }

        /// <summary>Retire the rolling average/envelope history when the
        /// owner adopts a pending mode/depth edit, even if edits returned to
        /// the previous visible setting before the next processed block.</summary>
        public void ResetAveragingModes()
        {
            if (_failed) throw new InvalidOperationException("The planar rolling processor has been retired.");
            for (int p = 0; p < _channels.Length; p++)
            {
                if (_averagers != null) _averagers[p].Reset();
                if (_envelopes != null) _envelopes[p].Reset();
            }
        }

        private void ResetStreamingState()
        {
            for (int p = 0; p < _channels.Length; p++)
            {
                _decimators[p].Reset(); _pairs[p].Reset();
                if (_averagers != null) _averagers[p].Reset();
                if (_envelopes != null) _envelopes[p].Reset();
            }
        }

        /// <summary>Consume one nonempty synchronized reader block. The
        /// block's planes are writable and may be modified in place. Geometry
        /// changes and observed input gaps reset the streaming state before
        /// processing. A known post-block gap discards partial decimator groups.
        /// Observed front-end metadata is null if configuration changed while
        /// that plane was being processed. The metadata does not certify the
        /// physical ADC clock or synchronization with external consumers.</summary>
        public PlanarProcessedBlock Process(PlanarSynchronizedBlock block, AcquireMode mode,
            int decimation, int depth, double frontEndRateHz, bool observeFrontEnd = true)
        {
            if (_failed) throw new InvalidOperationException("The planar rolling processor has been retired.");
            try
            {
                if (block == null || block.Planes == null || block.Planes.Length != _channels.Length
                    || block.Planes[0] == null || block.Count <= 0 || block.StartG < 0 || block.StartG > long.MaxValue - block.Count)
                    throw new ArgumentException("A nonempty synchronized block is required.", "block");
                if (decimation < 1 || depth < 2 || depth > 512
                    || (mode != AcquireMode.Sample && mode != AcquireMode.PeakDetect && mode != AcquireMode.HighRes
                        && mode != AcquireMode.Average && mode != AcquireMode.Envelope))
                    throw new ArgumentOutOfRangeException("decimation", "Invalid rolling acquisition geometry.");
                double inputRate = frontEndRateHz * decimation;
                if (!(frontEndRateHz > 0) || double.IsInfinity(frontEndRateHz)
                    || !(inputRate > 0) || double.IsInfinity(inputRate)
                    || !(block.SampleRateHz > 0) || double.IsInfinity(block.SampleRateHz)
                    || Math.Abs(block.SampleRateHz - inputRate) > inputRate * 1e-9)
                    throw new InvalidOperationException("Planar rolling block and processing rates differ.");
                for (int p = 0; p < _channels.Length; p++)
                {
                    double[] plane = block.Planes[p];
                    if (plane == null || plane.Length != block.Count)
                        throw new ArgumentException("Plane lengths must agree.", "block");
                    for (int q = 0; q < p; q++)
                        if (object.ReferenceEquals(plane, block.Planes[q]))
                            throw new ArgumentException("Plane buffers must be distinct.", "block");
                    for (int i = 0; i < plane.Length; i++)
                        if (double.IsNaN(plane[i]) || double.IsInfinity(plane[i]))
                            throw new ArgumentException("The input block must be finite.", "block");
                }
                if (_hasEnd && block.StartG < _nextG)
                    throw new InvalidOperationException("A planar rolling block moved backwards.");

                // Depth affects the emitted representation only in the two
                // history-based modes. Treating an unrelated depth edit as a
                // geometry change in Sample/Peak/HighRes dropped a partial
                // decimator group and invented a seam, unlike the drain grid.
                int effectiveDepth = mode == AcquireMode.Average || mode == AcquireMode.Envelope ? depth : 0;
                bool geometryChanged = _hasGeometry && (_mode != mode || _factor != decimation
                    || _depth != effectiveDepth || _frontEndRate != frontEndRateHz);
                bool seam = geometryChanged || (_hasEnd && (block.StartG != _nextG || _gapAfter))
                    || block.Overflowed || block.SkippedSamples > 0 || block.SkippedGapEvents > 0;
                if (!_hasGeometry || geometryChanged)
                {
                    _averagers = new ScopeAcquisition.StreamAverager[_channels.Length];
                    _envelopes = new ScopeAcquisition.StreamEnvelope[_channels.Length];
                    for (int p = 0; p < _channels.Length; p++)
                    {
                        _averagers[p] = new ScopeAcquisition.StreamAverager(depth);
                        _envelopes[p] = new ScopeAcquisition.StreamEnvelope(depth);
                    }
                    ResetStreamingState();
                }
                else if (seam) ResetStreamingState();

                var conditioned = new double[_channels.Length][];
                var acquired = new double[_channels.Length][];
                var observed = new ChannelFrontEndState[_channels.Length];
                for (int p = 0; p < _channels.Length; p++)
                {
                    ScopeChannel channel = _channels[p];
                    channel.SetSampleRate(frontEndRateHz);
                    double[] values = _decimators[p].Process(block.Planes[p], decimation);
                    long revision = observeFrontEnd ? channel.BeginFrontEndObservation() : 1L;
                    conditioned[p] = channel.Process(values);
                    if (observeFrontEnd) channel.TryCompleteFrontEndObservation(revision, out observed[p]);
                    values = _pairs[p].Process(conditioned[p], mode);
                    if (mode == AcquireMode.Average) values = _averagers[p].Process(values);
                    else if (mode == AcquireMode.Envelope) values = _envelopes[p].Process(values);
                    acquired[p] = values;
                    if (block.GapAfter) _decimators[p].Reset();
                }
                _mode = mode; _factor = decimation; _depth = effectiveDepth; _frontEndRate = frontEndRateHz;
                _hasGeometry = true; _hasEnd = true; _gapAfter = block.GapAfter;
                _nextG = block.StartG + block.Count;
                return new PlanarProcessedBlock(conditioned, acquired, observed, block, seam,
                    frontEndRateHz, mode == AcquireMode.HighRes ? frontEndRateHz * 0.5 : frontEndRateHz);
            }
            catch { _failed = true; throw; }
        }
    }
}
