using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Acquisition;

namespace Enf.OcsFFT.Core.Power
{
    /// <summary>
    /// Explicit mapping and engineering scales for a live planar consumer.
    /// Scales are supplied by the operator; this type does not claim that they
    /// are calibrated or traceable.
    /// </summary>
    public sealed class PowerStreamConfiguration
    {
        public readonly int VoltageScopeChannel;
        public readonly int CurrentScopeChannel;
        public readonly double VoltageVoltsPerUnit;
        public readonly double CurrentAmpsPerUnit;
        public readonly double ProfileSupplyVoltageV;
        internal readonly PowerBand[] ProfileBands;

        public PowerStreamConfiguration(int voltageScopeChannel, int currentScopeChannel,
            double voltageVoltsPerUnit, double currentAmpsPerUnit)
            : this(voltageScopeChannel, currentScopeChannel, voltageVoltsPerUnit,
                currentAmpsPerUnit, 0.0, null)
        {
        }

        public PowerStreamConfiguration(int voltageScopeChannel, int currentScopeChannel,
            double voltageVoltsPerUnit, double currentAmpsPerUnit,
            double profileSupplyVoltageV, IList<PowerBand> profileBands)
        {
            if (voltageScopeChannel < -1 || voltageScopeChannel > 15)
                throw new ArgumentOutOfRangeException("voltageScopeChannel");
            if (currentScopeChannel < 0 || currentScopeChannel > 15)
                throw new ArgumentOutOfRangeException("currentScopeChannel");
            if (voltageScopeChannel >= 0 && voltageScopeChannel == currentScopeChannel)
                throw new ArgumentException("Voltage and current must use different Scope channels.");
            if (voltageScopeChannel >= 0 && !FiniteNonZero(voltageVoltsPerUnit))
                throw new ArgumentOutOfRangeException("voltageVoltsPerUnit");
            if (!FiniteNonZero(currentAmpsPerUnit))
                throw new ArgumentOutOfRangeException("currentAmpsPerUnit");
            if (profileSupplyVoltageV < 0.0 || double.IsNaN(profileSupplyVoltageV)
                || double.IsInfinity(profileSupplyVoltageV))
                throw new ArgumentOutOfRangeException("profileSupplyVoltageV");

            VoltageScopeChannel = voltageScopeChannel;
            CurrentScopeChannel = currentScopeChannel;
            VoltageVoltsPerUnit = voltageVoltsPerUnit;
            CurrentAmpsPerUnit = currentAmpsPerUnit;
            ProfileSupplyVoltageV = profileSupplyVoltageV;
            ProfileBands = profileBands == null ? new PowerBand[0]
                : PowerProfiler.SnapshotBandsForStream(profileBands);
        }

        public bool HasVoltage { get { return VoltageScopeChannel >= 0; } }
        public bool HasProfileBands { get { return ProfileBands.Length > 0; } }

        private static bool FiniteNonZero(double value)
        {
            return value != 0.0 && !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }

    public enum PowerStreamBlockStatus
    {
        Data,
        NoData,
        ChannelNotInRun,
        InvalidHardwareMap,
        InvalidSample,
        NumericRangeExceeded
    }

    /// <summary>
    /// Immutable, bounded-memory summary of a contiguous live segment. Charge
    /// and energy cover only SegmentSampleCount samples; a known gap, rate
    /// change, run change, or calibration epoch starts a new segment.
    /// </summary>
    public sealed class PowerStreamSnapshot
    {
        public readonly PowerStreamBlockStatus Status;
        public readonly long RunId;
        public readonly long StoreGeneration;
        public readonly long CalibrationTransitions;
        public readonly long AcceptedRateTransitions;
        public readonly long StartSampleIndex;
        public readonly long PublishedSampleIndex;
        public readonly long SkippedSamples;
        public readonly int SkippedGapEvents;
        public readonly int BlockSampleCount;
        public readonly long SegmentSampleCount;
        public readonly double SampleRateHz;
        public readonly double MeanVoltageV;
        public readonly double VoltageRmsV;
        public readonly double MeanCurrentA;
        public readonly double CurrentRmsA;
        public readonly double ActivePowerW;
        public readonly double ApparentPowerVA;
        public readonly double TruePowerFactor;
        public readonly double ChargeCoulombs;
        public readonly double EnergyJoules;
        public readonly bool HasEnergy;
        public readonly bool EnergyEstimatedFromConfiguredSupply;
        public readonly PowerProfileStreamSummary ProfileSummary;
        public readonly bool HasVoltage;
        public readonly int VoltageScopeChannel;
        public readonly int CurrentScopeChannel;
        public readonly double VoltageVoltsPerUnit;
        public readonly double CurrentAmpsPerUnit;
        public readonly ChannelLinearMap VoltageHardwareMap;
        public readonly ChannelLinearMap CurrentHardwareMap;
        public readonly long RejectedIngressFrames;
        public readonly long ClockDomainRejectedFrames;
        public readonly long IngressFaultCount;
        public readonly bool SegmentBoundary;
        public readonly bool GapDetected;
        public readonly bool Overflowed;
        public readonly bool GapAfter;
        public readonly bool SampleIndexEstimated;

        internal PowerStreamSnapshot(PowerStreamBlockStatus status, long runId,
            long storeGeneration, long calibrationTransitions, long acceptedRateTransitions,
            long startSampleIndex, long publishedSampleIndex, long skippedSamples,
            int skippedGapEvents, int blockSampleCount, long segmentSampleCount,
            double sampleRateHz, double meanVoltageV, double voltageRmsV,
            double meanCurrentA, double currentRmsA, double activePowerW,
            double apparentPowerVA, double truePowerFactor, double chargeCoulombs,
            double energyJoules, bool hasEnergy, bool energyEstimatedFromConfiguredSupply,
            PowerProfileStreamSummary profileSummary, bool hasVoltage,
            int voltageScopeChannel, int currentScopeChannel,
            double voltageVoltsPerUnit, double currentAmpsPerUnit,
            ChannelLinearMap voltageHardwareMap, ChannelLinearMap currentHardwareMap,
            long rejectedIngressFrames, long clockDomainRejectedFrames, long ingressFaultCount,
            bool segmentBoundary, bool gapDetected, bool overflowed, bool gapAfter,
            bool sampleIndexEstimated)
        {
            Status = status;
            RunId = runId;
            StoreGeneration = storeGeneration;
            CalibrationTransitions = calibrationTransitions;
            AcceptedRateTransitions = acceptedRateTransitions;
            StartSampleIndex = startSampleIndex;
            PublishedSampleIndex = publishedSampleIndex;
            SkippedSamples = skippedSamples;
            SkippedGapEvents = skippedGapEvents;
            BlockSampleCount = blockSampleCount;
            SegmentSampleCount = segmentSampleCount;
            SampleRateHz = sampleRateHz;
            MeanVoltageV = meanVoltageV;
            VoltageRmsV = voltageRmsV;
            MeanCurrentA = meanCurrentA;
            CurrentRmsA = currentRmsA;
            ActivePowerW = activePowerW;
            ApparentPowerVA = apparentPowerVA;
            TruePowerFactor = truePowerFactor;
            ChargeCoulombs = chargeCoulombs;
            EnergyJoules = energyJoules;
            HasEnergy = hasEnergy;
            EnergyEstimatedFromConfiguredSupply = energyEstimatedFromConfiguredSupply;
            ProfileSummary = profileSummary;
            HasVoltage = hasVoltage;
            VoltageScopeChannel = voltageScopeChannel;
            CurrentScopeChannel = currentScopeChannel;
            VoltageVoltsPerUnit = voltageVoltsPerUnit;
            CurrentAmpsPerUnit = currentAmpsPerUnit;
            VoltageHardwareMap = voltageHardwareMap;
            CurrentHardwareMap = currentHardwareMap;
            RejectedIngressFrames = rejectedIngressFrames;
            ClockDomainRejectedFrames = clockDomainRejectedFrames;
            IngressFaultCount = ingressFaultCount;
            SegmentBoundary = segmentBoundary;
            GapDetected = gapDetected;
            Overflowed = overflowed;
            GapAfter = gapAfter;
            SampleIndexEstimated = sampleIndexEstimated;
        }

        public bool HasData { get { return Status == PowerStreamBlockStatus.Data; } }
    }

    /// <summary>
    /// Incremental time-domain power/profile front end for the Aetherion live
    /// MVP. It consumes only caller-owned planar blocks, stores no waveform,
    /// and resets its aggregate at every run/config/rate/index discontinuity.
    /// It deliberately does not calculate frequency, phase, harmonics, THD,
    /// or claim Scope front-end/calibration/metrology validity.
    /// </summary>
    public sealed class PowerStreamProcessor
    {
        private readonly PowerStreamConfiguration _configuration;
        private readonly PowerProfileStreamAccumulator _profileAccumulator;
        private bool _hasEpoch;
        private long _runId;
        private long _storeGeneration;
        private long _calibrationTransitions;
        private long _acceptedRateTransitions;
        private long _expectedSampleIndex = -1L;
        private double _sampleRateHz;
        private long _segmentSampleCount;
        private double _sumVoltage;
        private double _sumVoltageSquared;
        private double _sumCurrent;
        private double _sumCurrentSquared;
        private double _sumInstantaneousPower;
        private bool _pendingBoundary;
        private bool _pendingGap;

        public PowerStreamProcessor(PowerStreamConfiguration configuration)
        {
            if (configuration == null) throw new ArgumentNullException("configuration");
            _configuration = configuration;
            _profileAccumulator = new PowerProfileStreamAccumulator(configuration.ProfileBands,
                configuration.ProfileSupplyVoltageV);
        }

        public void Reset()
        {
            ResetSegment();
            _hasEpoch = false;
            _runId = 0L;
            _storeGeneration = 0L;
            _calibrationTransitions = 0L;
            _acceptedRateTransitions = 0L;
            _sampleRateHz = 0.0;
            _pendingBoundary = true;
            _pendingGap = false;
        }

        /// <summary>Process one exact, synchronized block without retaining its arrays.</summary>
        public PowerStreamSnapshot Process(PlanarLiveReadBlock block)
        {
            if (block == null) throw new ArgumentNullException("block");

            bool epochChanged = !_hasEpoch
                || block.RunId != _runId
                || block.StoreGeneration != _storeGeneration
                || block.CalibrationTransitions != _calibrationTransitions;
            bool rateChanged = _hasEpoch
                && (block.AcceptedRateTransitions != _acceptedRateTransitions
                    || (block.SampleCount > 0 && block.SampleRateHz != _sampleRateHz));
            bool gapBefore = block.SkippedSamples > 0 || block.SkippedGapEvents > 0 || block.Overflowed;
            bool indexDiscontinuity = _hasEpoch && block.SampleCount > 0
                && _expectedSampleIndex >= 0 && block.StartSampleIndex != _expectedSampleIndex;
            bool boundary = epochChanged || rateChanged || gapBefore || indexDiscontinuity || _pendingBoundary;
            bool gapDetected = gapBefore || indexDiscontinuity || block.GapAfter || _pendingGap;

            if (boundary) ResetSegment();
            if (epochChanged)
            {
                _runId = block.RunId;
                _storeGeneration = block.StoreGeneration;
                _calibrationTransitions = block.CalibrationTransitions;
                _hasEpoch = true;
            }
            _acceptedRateTransitions = block.AcceptedRateTransitions;
            _pendingBoundary = false;

            if (block.SampleCount == 0)
            {
                if (boundary || gapDetected)
                {
                    ResetSegment();
                    _pendingBoundary = true;
                }
                if (gapDetected) _pendingGap = true;
                return EmptySnapshot(block, boundary, gapDetected);
            }
            if (block.StartSampleIndex < 0 || block.StartSampleIndex > long.MaxValue - block.SampleCount
                || !(block.SampleRateHz > 0.0)
                || double.IsNaN(block.SampleRateHz) || double.IsInfinity(block.SampleRateHz))
            {
                ResetSegment();
                return EmptySnapshot(block, true, true, PowerStreamBlockStatus.InvalidSample);
            }

            int currentPlane = FindPlane(block, _configuration.CurrentScopeChannel);
            int voltagePlane = _configuration.HasVoltage
                ? FindPlane(block, _configuration.VoltageScopeChannel) : -1;
            if (currentPlane < 0 || (_configuration.HasVoltage && voltagePlane < 0))
            {
                ResetSegment();
                return EmptySnapshot(block, true, gapDetected, PowerStreamBlockStatus.ChannelNotInRun);
            }
            ChannelLinearMap currentHardwareMap = block.GetHardwareMapForPlane(currentPlane);
            ChannelLinearMap voltageHardwareMap = _configuration.HasVoltage
                ? block.GetHardwareMapForPlane(voltagePlane) : default(ChannelLinearMap);
            if (!ValidHardwareMap(currentHardwareMap)
                || (_configuration.HasVoltage && !ValidHardwareMap(voltageHardwareMap)))
            {
                ResetSegment();
                return EmptySnapshot(block, true, gapDetected, PowerStreamBlockStatus.InvalidHardwareMap);
            }

            double blockVoltage = 0.0, blockVoltageSquared = 0.0;
            double blockCurrent = 0.0, blockCurrentSquared = 0.0, blockPower = 0.0;
            for (int sample = 0; sample < block.SampleCount; sample++)
            {
                double current = block.GetSample(currentPlane, sample) * _configuration.CurrentAmpsPerUnit;
                double voltage = _configuration.HasVoltage
                    ? block.GetSample(voltagePlane, sample) * _configuration.VoltageVoltsPerUnit : 0.0;
                if (!Finite(current) || (_configuration.HasVoltage && !Finite(voltage)))
                {
                    ResetSegment();
                    return EmptySnapshot(block, true, gapDetected, PowerStreamBlockStatus.InvalidSample);
                }

                blockCurrent += current;
                blockCurrentSquared += current * current;
                if (_configuration.HasVoltage)
                {
                    blockVoltage += voltage;
                    blockVoltageSquared += voltage * voltage;
                    blockPower += voltage * current;
                }
                try
                {
                    _profileAccumulator.Add(current, voltage, _configuration.HasVoltage,
                        block.SampleRateHz);
                }
                catch (ArgumentException)
                {
                    ResetSegment();
                    return EmptySnapshot(block, true, gapDetected,
                        PowerStreamBlockStatus.NumericRangeExceeded);
                }
            }

            if (!Finite(blockCurrent) || !Finite(blockCurrentSquared)
                || !Finite(blockVoltage) || !Finite(blockVoltageSquared) || !Finite(blockPower)
                || _segmentSampleCount > long.MaxValue - block.SampleCount)
            {
                ResetSegment();
                return EmptySnapshot(block, true, gapDetected, PowerStreamBlockStatus.NumericRangeExceeded);
            }

            _sumCurrent += blockCurrent;
            _sumCurrentSquared += blockCurrentSquared;
            _sumVoltage += blockVoltage;
            _sumVoltageSquared += blockVoltageSquared;
            _sumInstantaneousPower += blockPower;
            _segmentSampleCount += block.SampleCount;
            _sampleRateHz = block.SampleRateHz;
            _expectedSampleIndex = block.StartSampleIndex + block.SampleCount;

            if (!Finite(_sumCurrent) || !Finite(_sumCurrentSquared)
                || !Finite(_sumVoltage) || !Finite(_sumVoltageSquared) || !Finite(_sumInstantaneousPower))
            {
                ResetSegment();
                return EmptySnapshot(block, true, gapDetected, PowerStreamBlockStatus.NumericRangeExceeded);
            }

            double meanCurrent = _sumCurrent / _segmentSampleCount;
            double currentRms = Math.Sqrt(_sumCurrentSquared / _segmentSampleCount);
            double charge = _sumCurrent / _sampleRateHz;
            double meanVoltage = double.NaN, voltageRms = double.NaN;
            double activePower = double.NaN, apparentPower = double.NaN, powerFactor = double.NaN;
            double energy = double.NaN;
            bool hasEnergy = _configuration.HasVoltage || _configuration.ProfileSupplyVoltageV > 0.0;
            bool energyEstimatedFromConfiguredSupply = !_configuration.HasVoltage && hasEnergy;
            if (_configuration.HasVoltage)
            {
                meanVoltage = _sumVoltage / _segmentSampleCount;
                voltageRms = Math.Sqrt(_sumVoltageSquared / _segmentSampleCount);
                activePower = _sumInstantaneousPower / _segmentSampleCount;
                apparentPower = voltageRms * currentRms;
                powerFactor = apparentPower > 0.0 ? activePower / apparentPower : double.NaN;
                energy = _sumInstantaneousPower / _sampleRateHz;
            }
            else if (energyEstimatedFromConfiguredSupply)
            {
                try
                {
                    energy = PowerProfiler.CheckedProduct(charge,
                        _configuration.ProfileSupplyVoltageV, "live profile supply-voltage energy");
                }
                catch (ArgumentException)
                {
                    ResetSegment();
                    return EmptySnapshot(block, true, gapDetected,
                        PowerStreamBlockStatus.NumericRangeExceeded);
                }
            }

            if (!Finite(meanCurrent) || !Finite(currentRms) || !Finite(charge)
                || (hasEnergy && !Finite(energy))
                || (_configuration.HasVoltage && (!Finite(meanVoltage) || !Finite(voltageRms)
                    || !Finite(activePower) || !Finite(apparentPower)
                    || (!double.IsNaN(powerFactor) && !Finite(powerFactor)))))
            {
                ResetSegment();
                return EmptySnapshot(block, true, gapDetected, PowerStreamBlockStatus.NumericRangeExceeded);
            }

            PowerProfileStreamSummary profileSummary = null;
            try
            {
                profileSummary = _profileAccumulator.Snapshot(_sampleRateHz,
                    _configuration.HasVoltage);
            }
            catch (ArgumentException)
            {
                ResetSegment();
                return EmptySnapshot(block, true, gapDetected,
                    PowerStreamBlockStatus.NumericRangeExceeded);
            }
            var snapshot = new PowerStreamSnapshot(PowerStreamBlockStatus.Data,
                block.RunId, block.StoreGeneration, block.CalibrationTransitions,
                block.AcceptedRateTransitions, block.StartSampleIndex,
                block.PublishedSampleIndex, block.SkippedSamples, block.SkippedGapEvents,
                block.SampleCount, _segmentSampleCount, block.SampleRateHz,
                meanVoltage, voltageRms, meanCurrent, currentRms, activePower,
                apparentPower, powerFactor, charge, energy, hasEnergy,
                energyEstimatedFromConfiguredSupply, profileSummary, _configuration.HasVoltage,
                _configuration.VoltageScopeChannel, _configuration.CurrentScopeChannel,
                _configuration.VoltageVoltsPerUnit, _configuration.CurrentAmpsPerUnit,
                voltageHardwareMap, currentHardwareMap, block.RejectedIngressFrames,
                block.ClockDomainRejectedFrames, block.IngressFaultCount, boundary,
                gapDetected, block.Overflowed, block.GapAfter, block.SampleIndexEstimated);

            _pendingGap = block.GapAfter;
            if (block.GapAfter)
            {
                ResetSegment();
                _pendingBoundary = true;
            }
            return snapshot;
        }

        private PowerStreamSnapshot EmptySnapshot(PlanarLiveReadBlock block,
            bool boundary, bool gapDetected, PowerStreamBlockStatus status = PowerStreamBlockStatus.NoData)
        {
            if (status != PowerStreamBlockStatus.NoData) _pendingBoundary = true;
            return new PowerStreamSnapshot(status, block.RunId, block.StoreGeneration,
                block.CalibrationTransitions, block.AcceptedRateTransitions,
                block.StartSampleIndex, block.PublishedSampleIndex, block.SkippedSamples,
                block.SkippedGapEvents, block.SampleCount, _segmentSampleCount,
                block.SampleRateHz, double.NaN, double.NaN, double.NaN, double.NaN,
                double.NaN, double.NaN, double.NaN, double.NaN, double.NaN,
                false, false, null, _configuration.HasVoltage,
                _configuration.VoltageScopeChannel,
                _configuration.CurrentScopeChannel, _configuration.VoltageVoltsPerUnit,
                _configuration.CurrentAmpsPerUnit, default(ChannelLinearMap),
                default(ChannelLinearMap), block.RejectedIngressFrames,
                block.ClockDomainRejectedFrames, block.IngressFaultCount, boundary,
                gapDetected, block.Overflowed, block.GapAfter, block.SampleIndexEstimated);
        }

        private void ResetSegment()
        {
            _expectedSampleIndex = -1L;
            _segmentSampleCount = 0L;
            _sumVoltage = 0.0;
            _sumVoltageSquared = 0.0;
            _sumCurrent = 0.0;
            _sumCurrentSquared = 0.0;
            _sumInstantaneousPower = 0.0;
            _profileAccumulator.Reset();
        }

        private static int FindPlane(PlanarLiveReadBlock block, int scopeChannel)
        {
            for (int plane = 0; plane < block.PlaneCount; plane++)
                if (block.GetScopeChannelForPlane(plane) == scopeChannel) return plane;
            return -1;
        }

        private static bool ValidHardwareMap(ChannelLinearMap map)
        {
            return map.IsValid && !double.IsNaN(map.Slope) && !double.IsInfinity(map.Slope)
                && !double.IsNaN(map.Intercept) && !double.IsInfinity(map.Intercept);
        }

        private static bool Finite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
