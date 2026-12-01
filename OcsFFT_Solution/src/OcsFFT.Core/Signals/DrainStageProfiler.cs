// Sampled, worker-owned wall-time profiler for the Scope rolling drain.
// It does not measure CPU time or prove the source of a stall.
using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class DrainStageProfiler
    {
        public const int StageCount = 7;
        private static readonly string[] Names = { "setup", "frontend", "acquire_and_taps", "transform", "mirror", "measurements", "deep_and_tick" };
        private readonly long[] _chunks, _sampled, _samples, _measurementWait, _measurementHeld;
        private readonly long[,] _ticks;
        private readonly int _period;
        private readonly Func<long> _clock;
        private readonly long _frequency;
        private int _currentChannel = -1;
        private long _last;
        private long _planarBlocksUnprofiled, _planarSamplesPerPlaneUnprofiled;

        public DrainStageProfiler(int channels, int period, Func<long> clock, long frequency)
        {
            if (channels < 1) throw new ArgumentOutOfRangeException("channels");
            if (period < 1) throw new ArgumentOutOfRangeException("period");
            if (clock == null) throw new ArgumentNullException("clock");
            if (frequency < 1) throw new ArgumentOutOfRangeException("frequency");
            _period = period; _clock = clock; _frequency = frequency;
            _chunks = new long[channels]; _sampled = new long[channels]; _samples = new long[channels];
            _ticks = new long[channels, StageCount];
            _measurementWait = new long[channels]; _measurementHeld = new long[channels];
        }

        public DrainStageProfiler(int channels) : this(channels, 16, Stopwatch.GetTimestamp, Stopwatch.Frequency) { }

        // Called serially by the owning drain worker. Selecting separately per
        // channel avoids accidentally sampling only one of alternating channels.
        public bool Begin(int channel, int samples)
        {
            if (channel < 0 || channel >= _chunks.Length) throw new ArgumentOutOfRangeException("channel");
            if (samples < 0) throw new ArgumentOutOfRangeException("samples");
            long chunk = _chunks[channel]++;
            _currentChannel = -1;
            if (chunk % _period != 0) return false;
            _sampled[channel]++; _samples[channel] += samples;
            _currentChannel = channel; _last = _clock();
            return true;
        }

        public void Mark(int stage)
        {
            if (_currentChannel < 0) return;
            if (stage < 0 || stage >= StageCount) throw new ArgumentOutOfRangeException("stage");
            long now = _clock();
            if (now >= _last) _ticks[_currentChannel, stage] += now - _last;
            _last = now;
        }

        // Uses Stopwatch ticks (the production profiler clock). Kept separate
        // from stage totals so waiting is not mistaken for processing CPU.
        public void MeasurementLock(long waitTicks, long heldTicks)
        {
            if (_currentChannel < 0) return;
            if (waitTicks < 0 || heldTicks < 0) throw new ArgumentOutOfRangeException("waitTicks");
            _measurementWait[_currentChannel] += waitTicks;
            _measurementHeld[_currentChannel] += heldTicks;
        }

        /// <summary>Record synchronized blocks whose batch processing cannot
        /// be attributed to the legacy per-channel stage clock. Never report
        /// omitted batch work as zero-cost sampled processing.</summary>
        public void NotePlanarBlockUnprofiled(int inputSamplesPerPlane)
        {
            if (inputSamplesPerPlane < 0) throw new ArgumentOutOfRangeException("inputSamplesPerPlane");
            _planarBlocksUnprofiled++;
            _planarSamplesPerPlaneUnprofiled += inputSamplesPerPlane;
        }

        public string Report()
        {
            var sb = new StringBuilder("Planar drain sampled wall-time (every ");
            sb.Append(_period).Append("th chunk/channel; includes waits and descheduling, not CPU time): ");
            if (_planarBlocksUnprofiled > 0)
                sb.Append("synchronized blocks not stage-profiled=").Append(_planarBlocksUnprofiled)
                    .Append(" input_samples_per_plane=").Append(_planarSamplesPerPlaneUnprofiled).Append("; ");
            for (int ch = 0; ch < _chunks.Length; ch++)
            {
                if (_chunks[ch] == 0) continue;
                sb.Append("CH").Append(ch + 1).Append(" chunks=").Append(_chunks[ch])
                    .Append(" sampled=").Append(_sampled[ch]).Append(" sampled_samples=").Append(_samples[ch]);
                for (int i = 0; i < StageCount; i++)
                    sb.Append(' ').Append(Names[i]).Append("_ms=")
                        .Append((1000.0 * _ticks[ch, i] / _frequency).ToString("F2", CultureInfo.InvariantCulture));
                sb.Append(" measurement_lock_wait_ms=")
                    .Append((1000.0 * _measurementWait[ch] / System.Diagnostics.Stopwatch.Frequency).ToString("F2", CultureInfo.InvariantCulture))
                    .Append(" measurement_lock_held_ms=")
                    .Append((1000.0 * _measurementHeld[ch] / System.Diagnostics.Stopwatch.Frequency).ToString("F2", CultureInfo.InvariantCulture));
                sb.Append("; ");
            }
            return sb.ToString();
        }
    }
}
