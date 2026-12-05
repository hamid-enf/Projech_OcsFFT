using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Power
{
    /// <summary>Immutable per-state live totals for one contiguous run segment.</summary>
    public sealed class PowerProfileStreamState
    {
        public readonly string Name;
        public readonly long SampleCount;
        public readonly long SegmentCount;
        public readonly double DurationSeconds;
        public readonly double MeanAmps;
        public readonly double ChargeCoulombs;
        public readonly bool HasEnergy;
        public readonly double EnergyJoules;
        public readonly double MinAmps;
        public readonly double MaxAmps;

        internal PowerProfileStreamState(string name, long sampleCount, long segmentCount,
            double durationSeconds, double meanAmps, double chargeCoulombs,
            bool hasEnergy, double energyJoules, double minAmps, double maxAmps)
        {
            Name = name;
            SampleCount = sampleCount;
            SegmentCount = segmentCount;
            DurationSeconds = durationSeconds;
            MeanAmps = meanAmps;
            ChargeCoulombs = chargeCoulombs;
            HasEnergy = hasEnergy;
            EnergyJoules = energyJoules;
            MinAmps = minAmps;
            MaxAmps = maxAmps;
        }
    }

    /// <summary>Bounded-memory state-classification summary for one contiguous segment.</summary>
    public sealed class PowerProfileStreamSummary
    {
        private readonly PowerProfileStreamState[] _states;
        public readonly string CurrentState;
        public readonly long CurrentStateSampleCount;
        public readonly double CurrentStateDurationSeconds;
        public readonly double CurrentStateMeanAmps;
        public readonly long TotalSampleCount;
        public readonly long TotalSegmentCount;
        public readonly long UnclassifiedSampleCount;
        public readonly double UnclassifiedChargeCoulombs;
        public readonly bool HasEnergy;
        public readonly double UnclassifiedEnergyJoules;

        internal PowerProfileStreamSummary(PowerProfileStreamState[] states,
            string currentState, long currentStateSampleCount,
            double currentStateDurationSeconds, double currentStateMeanAmps,
            long totalSampleCount, long totalSegmentCount,
            long unclassifiedSampleCount, double unclassifiedChargeCoulombs,
            bool hasEnergy, double unclassifiedEnergyJoules)
        {
            _states = states == null ? new PowerProfileStreamState[0]
                : (PowerProfileStreamState[])states.Clone();
            CurrentState = currentState;
            CurrentStateSampleCount = currentStateSampleCount;
            CurrentStateDurationSeconds = currentStateDurationSeconds;
            CurrentStateMeanAmps = currentStateMeanAmps;
            TotalSampleCount = totalSampleCount;
            TotalSegmentCount = totalSegmentCount;
            UnclassifiedSampleCount = unclassifiedSampleCount;
            UnclassifiedChargeCoulombs = unclassifiedChargeCoulombs;
            HasEnergy = hasEnergy;
            UnclassifiedEnergyJoules = unclassifiedEnergyJoules;
        }

        public int StateCount { get { return _states.Length; } }
        public PowerProfileStreamState GetState(int index)
        {
            if (index < 0 || index >= _states.Length) throw new ArgumentOutOfRangeException("index");
            return _states[index];
        }
    }

    /// <summary>
    /// Incremental current-band classifier. Storage is bounded by the configured
    /// band count; it retains no waveform and resets at every live segment boundary.
    /// </summary>
    internal sealed class PowerProfileStreamAccumulator
    {
        private sealed class Totals
        {
            public long Samples;
            public long Segments;
            public double SumAmps;
            public double Charge;
            public double Energy;
        }

        private readonly PowerBand[] _bands;
        private readonly Dictionary<string, Totals> _totals;
        private readonly double _supplyVoltageV;
        private string _currentState;
        private long _currentStateSamples;
        private double _currentStateSumAmps;
        private double _currentStateCharge;
        private long _totalSamples;
        private long _totalSegments;
        private long _unclassifiedSamples;
        private long _unclassifiedSegments;
        private double _unclassifiedSumAmps;
        private double _unclassifiedCharge;
        private double _unclassifiedEnergy;

        public PowerProfileStreamAccumulator(PowerBand[] bands, double supplyVoltageV)
        {
            _bands = bands == null ? new PowerBand[0] : new PowerBand[bands.Length];
            _supplyVoltageV = supplyVoltageV;
            _totals = new Dictionary<string, Totals>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _bands.Length; i++)
            {
                PowerBand source = bands[i];
                _bands[i] = new PowerBand(source.Name, source.MinAmps, source.MaxAmps);
                _totals.Add(_bands[i].Name, new Totals());
            }
        }

        public void Reset()
        {
            _currentState = null;
            _currentStateSamples = 0L;
            _currentStateSumAmps = 0.0;
            _currentStateCharge = 0.0;
            _totalSamples = 0L;
            _totalSegments = 0L;
            _unclassifiedSamples = 0L;
            _unclassifiedSegments = 0L;
            _unclassifiedSumAmps = 0.0;
            _unclassifiedCharge = 0.0;
            _unclassifiedEnergy = 0.0;
            foreach (Totals totals in _totals.Values)
            {
                totals.Samples = 0L;
                totals.Segments = 0L;
                totals.SumAmps = 0.0;
                totals.Charge = 0.0;
                totals.Energy = 0.0;
            }
        }

        public void Add(double currentA, double voltageV, bool hasMeasuredVoltage, double sampleRateHz)
        {
            if (_bands.Length == 0) return;
            if (_totalSamples == long.MaxValue)
                throw new ArgumentException("The live profile sample count exceeds the supported range.");

            double dt = PowerProfiler.CheckedQuotient(1.0, sampleRateHz, "live profile sample interval");
            double charge = PowerProfiler.CheckedProduct(currentA, dt, "live profile sample charge");
            bool hasEnergy = hasMeasuredVoltage || _supplyVoltageV > 0.0;
            double energy = 0.0;
            if (hasMeasuredVoltage)
            {
                double instantaneousPower = PowerProfiler.CheckedProduct(voltageV, currentA,
                    "live profile instantaneous power");
                energy = PowerProfiler.CheckedProduct(instantaneousPower, dt,
                    "live profile sample energy");
            }
            else if (_supplyVoltageV > 0.0)
            {
                energy = PowerProfiler.CheckedProduct(charge, _supplyVoltageV,
                    "live profile sample energy");
            }

            string state = Classify(currentA);
            string label = state ?? "unclassified";
            if (!string.Equals(_currentState, label, StringComparison.OrdinalIgnoreCase))
            {
                _currentState = label;
                _currentStateSamples = 0L;
                _currentStateSumAmps = 0.0;
                _currentStateCharge = 0.0;
                _totalSegments++;
                if (state == null) _unclassifiedSegments++;
                else _totals[state].Segments++;
            }

            _totalSamples++;
            _currentStateSamples++;
            _currentStateSumAmps = PowerProfiler.CheckedSum(_currentStateSumAmps,
                currentA, "live profile state current sum");
            _currentStateCharge = PowerProfiler.CheckedSum(_currentStateCharge,
                charge, "live profile current-state charge");

            if (state == null)
            {
                _unclassifiedSamples++;
                _unclassifiedSumAmps = PowerProfiler.CheckedSum(_unclassifiedSumAmps,
                    currentA, "live profile unclassified current sum");
                _unclassifiedCharge = PowerProfiler.CheckedSum(_unclassifiedCharge,
                    charge, "live profile unclassified charge");
                if (hasEnergy)
                    _unclassifiedEnergy = PowerProfiler.CheckedSum(_unclassifiedEnergy,
                        energy, "live profile unclassified energy");
            }
            else
            {
                Totals totals = _totals[state];
                if (totals.Samples == long.MaxValue)
                    throw new ArgumentException("The live profile state sample count exceeds the supported range.");
                totals.Samples++;
                totals.SumAmps = PowerProfiler.CheckedSum(totals.SumAmps,
                    currentA, "live profile state current sum");
                totals.Charge = PowerProfiler.CheckedSum(totals.Charge,
                    charge, "live profile state charge");
                if (hasEnergy)
                    totals.Energy = PowerProfiler.CheckedSum(totals.Energy,
                        energy, "live profile state energy");
            }
        }

        public PowerProfileStreamSummary Snapshot(double sampleRateHz, bool hasMeasuredVoltage)
        {
            if (_bands.Length == 0) return null;
            bool hasEnergy = hasMeasuredVoltage || _supplyVoltageV > 0.0;
            var states = new PowerProfileStreamState[_bands.Length + 1];
            for (int i = 0; i < _bands.Length; i++)
            {
                PowerBand band = _bands[i];
                Totals totals = _totals[band.Name];
                states[i] = new PowerProfileStreamState(band.Name, totals.Samples,
                    totals.Segments, totals.Samples / sampleRateHz,
                    totals.Samples > 0 ? totals.SumAmps / totals.Samples : double.NaN,
                    totals.Charge, hasEnergy, hasEnergy ? totals.Energy : double.NaN,
                    band.MinAmps, band.MaxAmps);
            }
            states[_bands.Length] = new PowerProfileStreamState("unclassified",
                _unclassifiedSamples, _unclassifiedSegments,
                _unclassifiedSamples / sampleRateHz,
                _unclassifiedSamples > 0 ? _unclassifiedSumAmps / _unclassifiedSamples : double.NaN,
                _unclassifiedCharge, hasEnergy, hasEnergy ? _unclassifiedEnergy : double.NaN,
                double.NaN, double.NaN);
            double currentMean = _currentStateSamples > 0
                ? _currentStateSumAmps / _currentStateSamples : double.NaN;
            return new PowerProfileStreamSummary(states, _currentState,
                _currentStateSamples, _currentStateSamples / sampleRateHz, currentMean,
                _totalSamples, _totalSegments, _unclassifiedSamples,
                _unclassifiedCharge, hasEnergy, hasEnergy ? _unclassifiedEnergy : double.NaN);
        }

        private string Classify(double currentA)
        {
            for (int i = 0; i < _bands.Length; i++)
            {
                PowerBand band = _bands[i];
                if (currentA >= band.MinAmps && currentA <= band.MaxAmps) return band.Name;
            }
            return null;
        }
    }
}
