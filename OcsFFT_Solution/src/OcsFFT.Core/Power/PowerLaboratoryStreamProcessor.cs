using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Motor;

namespace Enf.OcsFFT.Core.Power
{
    public enum PowerLaboratoryStreamKind
    {
        AcPower,
        PolyphaseEfficiency,
        Motor
    }

    public enum PowerPolyphaseTopology
    {
        ThreePhaseFourWirePhaseNeutral = 0,
        ThreePhaseThreeWireLineLine = 1
    }

    public enum PowerLaboratoryStreamStatus
    {
        Data,
        NoData,
        ChannelNotInRun,
        InvalidHardwareMap,
        InvalidSample,
        NumericRangeExceeded,
        AnalysisRejected
    }

    /// <summary>Explicit mapping and bounded window rules for a laboratory stream analyzer.</summary>
    public sealed class PowerLaboratoryStreamConfiguration
    {
        public readonly PowerLaboratoryStreamKind Kind;
        public readonly int WindowSamples;
        public readonly int MaxOrder;
        public readonly int MinAnalysisIntervalMilliseconds;
        public readonly double TachLowLevel;
        public readonly double TachHighLevel;
        public readonly int PulsesPerRevolution;
        public readonly int WaterfallBlockSamples;
        public readonly int WaterfallHopSamples;
        public readonly PowerPolyphaseTopology PolyphaseTopology;
        private readonly int[] _scopeChannels;
        private readonly double[] _engineeringScales;
        private readonly int[] _orders;

        private PowerLaboratoryStreamConfiguration(PowerLaboratoryStreamKind kind,
            int[] scopeChannels, double[] engineeringScales, int windowSamples,
            int maxOrder, double tachLowLevel, double tachHighLevel,
            int pulsesPerRevolution, int[] orders, int waterfallBlockSamples,
            int waterfallHopSamples,
            PowerPolyphaseTopology polyphaseTopology = PowerPolyphaseTopology.ThreePhaseFourWirePhaseNeutral)
        {
            if (scopeChannels == null || engineeringScales == null
                || scopeChannels.Length == 0 || scopeChannels.Length != engineeringScales.Length)
                throw new ArgumentException("Every live signal needs one Scope channel and one scale.");
            if (windowSamples < 256 || windowSamples > PlanarLiveWindowMaximum
                || !FftEngine.IsPowerOfTwo(windowSamples))
                throw new ArgumentOutOfRangeException("windowSamples",
                    "The live analysis window must be a power of two from 256 through 65,536 samples.");
            if (maxOrder < 1 || maxOrder > 1000)
                throw new ArgumentOutOfRangeException("maxOrder");

            var seen = new HashSet<int>();
            for (int i = 0; i < scopeChannels.Length; i++)
            {
                if (scopeChannels[i] < 0 || scopeChannels[i] > 15 || !seen.Add(scopeChannels[i]))
                    throw new ArgumentException("Live Scope channels must be distinct mapped channels in the range CH1..CH16.");
                if (!FiniteNonZero(engineeringScales[i]))
                    throw new ArgumentException("Every live engineering scale must be finite and nonzero.", "engineeringScales");
            }

            if (kind == PowerLaboratoryStreamKind.AcPower && scopeChannels.Length != 2)
                throw new ArgumentException("AC live analysis requires one voltage and one current channel.");
            if (kind == PowerLaboratoryStreamKind.PolyphaseEfficiency && scopeChannels.Length != 8)
                throw new ArgumentException("Live three-phase efficiency requires input V/I and output three voltage/current channels.");
            if (kind == PowerLaboratoryStreamKind.PolyphaseEfficiency
                && polyphaseTopology != PowerPolyphaseTopology.ThreePhaseFourWirePhaseNeutral
                && polyphaseTopology != PowerPolyphaseTopology.ThreePhaseThreeWireLineLine)
                throw new ArgumentOutOfRangeException("polyphaseTopology");
            if (kind == PowerLaboratoryStreamKind.Motor && scopeChannels.Length != 5)
                throw new ArgumentException("Live motor analysis requires voltage, current, tach, torque and vibration channels.");

            if (kind == PowerLaboratoryStreamKind.Motor)
            {
                if (!Finite(tachLowLevel) || !Finite(tachHighLevel) || !(tachLowLevel < tachHighLevel))
                    throw new ArgumentException("Motor tach levels must be finite and low < high.");
                if (pulsesPerRevolution < 1)
                    throw new ArgumentOutOfRangeException("pulsesPerRevolution");
                if (orders == null || orders.Length == 0)
                    throw new ArgumentException("Specify at least one motor order.", "orders");
                var orderSet = new HashSet<int>();
                for (int i = 0; i < orders.Length; i++)
                    if (orders[i] < 1 || !orderSet.Add(orders[i]))
                        throw new ArgumentException("Motor orders must be unique positive integers.", "orders");
                if (waterfallBlockSamples < 32 || waterfallBlockSamples > windowSamples
                    || waterfallHopSamples < 1 || waterfallHopSamples > waterfallBlockSamples)
                    throw new ArgumentOutOfRangeException("waterfallBlockSamples",
                        "Waterfall block and hop must fit inside the live window.");
            }

            Kind = kind;
            _scopeChannels = (int[])scopeChannels.Clone();
            _engineeringScales = (double[])engineeringScales.Clone();
            WindowSamples = windowSamples;
            MaxOrder = maxOrder;
            MinAnalysisIntervalMilliseconds = 100;
            TachLowLevel = tachLowLevel;
            TachHighLevel = tachHighLevel;
            PulsesPerRevolution = pulsesPerRevolution;
            _orders = orders == null ? new int[0] : (int[])orders.Clone();
            WaterfallBlockSamples = waterfallBlockSamples;
            WaterfallHopSamples = waterfallHopSamples;
            PolyphaseTopology = polyphaseTopology;
        }

        private const int PlanarLiveWindowMaximum = 65536;

        public int SignalCount { get { return _scopeChannels.Length; } }
        public int[] ScopeChannels { get { return (int[])_scopeChannels.Clone(); } }
        public double[] EngineeringScales { get { return (double[])_engineeringScales.Clone(); } }
        public int[] Orders { get { return (int[])_orders.Clone(); } }

        public static PowerLaboratoryStreamConfiguration ForAcPower(int voltageScopeChannel,
            int currentScopeChannel, double voltsPerUnit, double ampsPerUnit,
            int windowSamples, int maxOrder)
        {
            return new PowerLaboratoryStreamConfiguration(PowerLaboratoryStreamKind.AcPower,
                new[] { voltageScopeChannel, currentScopeChannel },
                new[] { voltsPerUnit, ampsPerUnit }, windowSamples, maxOrder,
                0.0, 0.0, 0, null, 0, 0);
        }

        /// <summary>
        /// 3V3I live mapping order: input V/I followed by output V1/V2/V3 and I1/I2/I3.
        /// For 3P4W the voltage inputs are phase-neutral. For 3P3W they are Vab/Vbc/Vca;
        /// the processor derives zero-sum virtual phase voltages before sequence/power analysis.
        /// </summary>
        public static PowerLaboratoryStreamConfiguration ForPolyphaseEfficiency(
            int inputVoltageScopeChannel, int inputCurrentScopeChannel,
            int phaseAVoltageScopeChannel, int phaseBVoltageScopeChannel,
            int phaseCVoltageScopeChannel, int phaseACurrentScopeChannel,
            int phaseBCurrentScopeChannel, int phaseCCurrentScopeChannel,
            double inputVoltsPerUnit, double inputAmpsPerUnit,
            double outputVoltsPerUnit, double outputAmpsPerUnit,
            int windowSamples, int maxOrder)
        {
            return ForPolyphaseEfficiency(inputVoltageScopeChannel, inputCurrentScopeChannel,
                phaseAVoltageScopeChannel, phaseBVoltageScopeChannel,
                phaseCVoltageScopeChannel, phaseACurrentScopeChannel,
                phaseBCurrentScopeChannel, phaseCCurrentScopeChannel,
                PowerPolyphaseTopology.ThreePhaseFourWirePhaseNeutral,
                inputVoltsPerUnit, inputAmpsPerUnit, outputVoltsPerUnit,
                outputAmpsPerUnit, windowSamples, maxOrder);
        }

        public static PowerLaboratoryStreamConfiguration ForPolyphaseEfficiency(
            int inputVoltageScopeChannel, int inputCurrentScopeChannel,
            int phaseAVoltageScopeChannel, int phaseBVoltageScopeChannel,
            int phaseCVoltageScopeChannel, int phaseACurrentScopeChannel,
            int phaseBCurrentScopeChannel, int phaseCCurrentScopeChannel,
            PowerPolyphaseTopology topology,
            double inputVoltsPerUnit, double inputAmpsPerUnit,
            double outputVoltsPerUnit, double outputAmpsPerUnit,
            int windowSamples, int maxOrder)
        {
            return new PowerLaboratoryStreamConfiguration(PowerLaboratoryStreamKind.PolyphaseEfficiency,
                new[] { inputVoltageScopeChannel, inputCurrentScopeChannel,
                    phaseAVoltageScopeChannel, phaseBVoltageScopeChannel, phaseCVoltageScopeChannel,
                    phaseACurrentScopeChannel, phaseBCurrentScopeChannel, phaseCCurrentScopeChannel },
                new[] { inputVoltsPerUnit, inputAmpsPerUnit,
                    outputVoltsPerUnit, outputVoltsPerUnit, outputVoltsPerUnit,
                    outputAmpsPerUnit, outputAmpsPerUnit, outputAmpsPerUnit },
                windowSamples, maxOrder, 0.0, 0.0, 0, null, 0, 0,
                topology);
        }

        /// <summary>Motor live mapping order: V, I, tach, torque, vibration.</summary>
        public static PowerLaboratoryStreamConfiguration ForMotor(int voltageScopeChannel,
            int currentScopeChannel, int tachScopeChannel, int torqueScopeChannel,
            int vibrationScopeChannel, double voltsPerUnit, double ampsPerUnit,
            double tachUnitsToLevel, double torqueNewtonMetresPerUnit,
            double vibrationUnitsScale, double tachLowLevel, double tachHighLevel,
            int pulsesPerRevolution, int[] orders, int windowSamples,
            int waterfallBlockSamples, int waterfallHopSamples, int maxOrder)
        {
            return new PowerLaboratoryStreamConfiguration(PowerLaboratoryStreamKind.Motor,
                new[] { voltageScopeChannel, currentScopeChannel, tachScopeChannel,
                    torqueScopeChannel, vibrationScopeChannel },
                new[] { voltsPerUnit, ampsPerUnit, tachUnitsToLevel,
                    torqueNewtonMetresPerUnit, vibrationUnitsScale },
                windowSamples, maxOrder, tachLowLevel, tachHighLevel,
                pulsesPerRevolution, orders, waterfallBlockSamples,
                waterfallHopSamples);
        }

        private static bool Finite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool FiniteNonZero(double value)
        {
            return value != 0.0 && Finite(value);
        }
    }

    /// <summary>One completed live window; display signals are a capped copy of its tail and never feed the metrics.</summary>
    public sealed class PowerLaboratoryStreamSnapshot
    {
        public readonly PowerLaboratoryStreamStatus Status;
        public readonly PowerLaboratoryStreamKind Kind;
        public readonly long RunId;
        public readonly long StoreGeneration;
        public readonly long CalibrationTransitions;
        public readonly long AcceptedRateTransitions;
        public readonly long WindowStartSampleIndex;
        public readonly long WindowEndSampleIndex;
        public readonly long PublishedSampleIndex;
        public readonly long WindowSequence;
        public readonly long SkippedAnalysisWindows;
        public readonly int WindowSampleCount;
        public readonly int BufferedSampleCount;
        public readonly double SampleRateHz;
        public readonly bool SegmentBoundary;
        public readonly bool GapDetected;
        public readonly bool Overflowed;
        public readonly bool GapAfter;
        public readonly bool SampleIndexEstimated;
        public readonly long RejectedIngressFrames;
        public readonly long ClockDomainRejectedFrames;
        public readonly long IngressFaultCount;
        public readonly string Message;
        public readonly PowerMetrics AcMetrics;
        public readonly PowerMetrics MotorElectricalMetrics;
        public readonly PolyPhaseMetrics PolyphaseMetrics;
        public readonly EfficiencyResult Efficiency;
        public readonly RpmProfile MotorRpm;
        public readonly OrderRow[] MotorOrders;
        public readonly OrderWaterfallResult MotorWaterfall;
        public readonly double MeanTorqueNm;
        public readonly double MechanicalPowerW;
        public readonly bool HasMotorEfficiency;
        public readonly double MotorEfficiencyPercent;
        public readonly long DisplayStartSampleIndex;
        public readonly int DisplaySampleCount;
        private readonly double[][] _displaySignals;

        internal PowerLaboratoryStreamSnapshot(PowerLaboratoryStreamStatus status,
            PowerLaboratoryStreamKind kind, PlanarLiveReadBlock block,
            long windowStartSampleIndex, long windowEndSampleIndex,
            long windowSequence, long skippedAnalysisWindows,
            int windowSampleCount, int bufferedSampleCount,
            bool segmentBoundary, bool gapDetected, string message,
            PowerMetrics acMetrics, PowerMetrics motorElectricalMetrics,
            PolyPhaseMetrics polyphaseMetrics, EfficiencyResult efficiency,
            RpmProfile motorRpm, OrderRow[] motorOrders,
            OrderWaterfallResult motorWaterfall, double meanTorqueNm,
            double mechanicalPowerW, bool hasMotorEfficiency,
            double motorEfficiencyPercent, double[][] displaySignals,
            int displaySampleCount, long displayStartSampleIndex)
        {
            Status = status;
            Kind = kind;
            RunId = block.RunId;
            StoreGeneration = block.StoreGeneration;
            CalibrationTransitions = block.CalibrationTransitions;
            AcceptedRateTransitions = block.AcceptedRateTransitions;
            WindowStartSampleIndex = windowStartSampleIndex;
            WindowEndSampleIndex = windowEndSampleIndex;
            PublishedSampleIndex = block.PublishedSampleIndex;
            WindowSequence = windowSequence;
            SkippedAnalysisWindows = skippedAnalysisWindows;
            WindowSampleCount = windowSampleCount;
            BufferedSampleCount = bufferedSampleCount;
            SampleRateHz = block.SampleRateHz;
            SegmentBoundary = segmentBoundary;
            GapDetected = gapDetected;
            Overflowed = block.Overflowed;
            GapAfter = block.GapAfter;
            SampleIndexEstimated = block.SampleIndexEstimated;
            RejectedIngressFrames = block.RejectedIngressFrames;
            ClockDomainRejectedFrames = block.ClockDomainRejectedFrames;
            IngressFaultCount = block.IngressFaultCount;
            Message = message ?? string.Empty;
            AcMetrics = acMetrics;
            MotorElectricalMetrics = motorElectricalMetrics;
            PolyphaseMetrics = polyphaseMetrics;
            Efficiency = efficiency;
            MotorRpm = motorRpm;
            MotorOrders = motorOrders == null ? new OrderRow[0] : (OrderRow[])motorOrders.Clone();
            MotorWaterfall = motorWaterfall;
            MeanTorqueNm = meanTorqueNm;
            MechanicalPowerW = mechanicalPowerW;
            HasMotorEfficiency = hasMotorEfficiency;
            MotorEfficiencyPercent = motorEfficiencyPercent;
            _displaySignals = displaySignals ?? new double[0][];
            DisplaySampleCount = displaySampleCount;
            DisplayStartSampleIndex = displayStartSampleIndex;
        }

        public bool HasData { get { return Status == PowerLaboratoryStreamStatus.Data; } }
        public int DisplaySignalCount { get { return _displaySignals.Length; } }

        /// <summary>Return a caller-owned copy of one bounded preview trace from the analyzed window.</summary>
        public double[] CopyDisplaySignal(int signal)
        {
            if (signal < 0 || signal >= _displaySignals.Length)
                throw new ArgumentOutOfRangeException("signal");
            return (double[])_displaySignals[signal].Clone();
        }
    }

    /// <summary>
    /// Bounded-memory, windowed live path for AC, polyphase/efficiency and motor
    /// analysis. It never joins samples across a run, store/calibration/rate epoch,
    /// known gap, overflow or sample-index discontinuity. A result covers one
    /// complete, exact-size window; incomplete tails are held until complete or discarded.
    /// </summary>
    public sealed class PowerLaboratoryStreamProcessor
    {
        private readonly PowerLaboratoryStreamConfiguration _configuration;
        private readonly double[][] _window;
        private readonly int[] _scopeChannels;
        private readonly double[] _engineeringScales;
        private readonly int[] _orders;
        private readonly int[] _channels;
        private readonly double[][] _lineVoltagePhaseScratch;
        private bool _hasEpoch;
        private long _runId;
        private long _storeGeneration;
        private long _calibrationTransitions;
        private long _acceptedRateTransitions;
        private long _expectedSampleIndex = -1L;
        private double _sampleRateHz;
        private int _filled;
        private long _segmentSampleCount;
        private long _windowSequence;
        private long _skippedAnalysisWindows;
        private long _lastAnalysisEndSampleIndex = -1L;
        private long _windowStartSampleIndex = -1L;
        private bool _nextWindowBoundary = true;
        private bool _nextWindowGap;

        public PowerLaboratoryStreamProcessor(PowerLaboratoryStreamConfiguration configuration)
        {
            if (configuration == null) throw new ArgumentNullException("configuration");
            _configuration = configuration;
            _scopeChannels = configuration.ScopeChannels;
            _engineeringScales = configuration.EngineeringScales;
            _orders = configuration.Orders;
            _window = new double[_scopeChannels.Length][];
            for (int i = 0; i < _window.Length; i++)
                _window[i] = new double[configuration.WindowSamples];
            _channels = new int[_scopeChannels.Length];
            _lineVoltagePhaseScratch = configuration.Kind == PowerLaboratoryStreamKind.PolyphaseEfficiency
                && configuration.PolyphaseTopology == PowerPolyphaseTopology.ThreePhaseThreeWireLineLine
                ? new[] { new double[configuration.WindowSamples],
                    new double[configuration.WindowSamples], new double[configuration.WindowSamples] }
                : null;
        }

        public void Reset()
        {
            ClearSegment();
            _hasEpoch = false;
            _runId = _storeGeneration = _calibrationTransitions = _acceptedRateTransitions = 0L;
            _sampleRateHz = 0.0;
            _windowSequence = 0L;
            _skippedAnalysisWindows = 0L;
            _lastAnalysisEndSampleIndex = -1L;
            _nextWindowBoundary = true;
            _nextWindowGap = false;
        }

        /// <summary>Consume one synchronized planar block; arrays are never retained.</summary>
        public PowerLaboratoryStreamSnapshot Process(PlanarLiveReadBlock block)
        {
            if (block == null) throw new ArgumentNullException("block");
            bool epochChanged = !_hasEpoch || block.RunId != _runId
                || block.StoreGeneration != _storeGeneration
                || block.CalibrationTransitions != _calibrationTransitions;
            bool rateChanged = _hasEpoch && (block.AcceptedRateTransitions != _acceptedRateTransitions
                || (block.SampleCount > 0 && block.SampleRateHz != _sampleRateHz));
            bool gapBefore = block.SkippedSamples > 0 || block.SkippedGapEvents > 0 || block.Overflowed;
            bool indexDiscontinuity = _hasEpoch && block.SampleCount > 0
                && _expectedSampleIndex >= 0 && block.StartSampleIndex != _expectedSampleIndex;
            bool boundary = epochChanged || rateChanged || gapBefore || indexDiscontinuity;
            bool gapDetected = gapBefore || indexDiscontinuity || _nextWindowGap;

            if (boundary)
            {
                ClearSegment();
                _nextWindowBoundary = true;
                _nextWindowGap = gapBefore || indexDiscontinuity;
            }
            if (epochChanged)
            {
                _runId = block.RunId;
                _storeGeneration = block.StoreGeneration;
                _calibrationTransitions = block.CalibrationTransitions;
                _hasEpoch = true;
            }
            _acceptedRateTransitions = block.AcceptedRateTransitions;
            bool segmentBoundaryForBlock = boundary || _nextWindowBoundary;

            if (block.SampleCount == 0)
            {
                if (boundary || block.GapAfter || gapBefore)
                {
                    ClearSegment();
                    _nextWindowBoundary = true;
                    _nextWindowGap |= gapDetected || block.GapAfter;
                }
                return Empty(block, PowerLaboratoryStreamStatus.NoData,
                    boundary, gapDetected || block.GapAfter, string.Empty);
            }
            if (block.StartSampleIndex < 0 || block.StartSampleIndex > long.MaxValue - block.SampleCount
                || !(block.SampleRateHz > 0.0) || !Finite(block.SampleRateHz))
            {
                ClearSegment();
                _nextWindowBoundary = true;
                return Empty(block, PowerLaboratoryStreamStatus.InvalidSample,
                    true, true, "The live block has an invalid sample index or sample rate.");
            }

            for (int signal = 0; signal < _scopeChannels.Length; signal++)
            {
                _channels[signal] = FindPlane(block, _scopeChannels[signal]);
                if (_channels[signal] < 0)
                {
                    ClearSegment();
                    _nextWindowBoundary = true;
                    return Empty(block, PowerLaboratoryStreamStatus.ChannelNotInRun,
                        true, gapDetected, "A selected Scope channel is not present in the active planar run.");
                }
                ChannelLinearMap map = block.GetHardwareMapForPlane(_channels[signal]);
                if (!ValidHardwareMap(map))
                {
                    ClearSegment();
                    _nextWindowBoundary = true;
                    return Empty(block, PowerLaboratoryStreamStatus.InvalidHardwareMap,
                        true, gapDetected, "A selected Scope channel has an invalid hardware map.");
                }
            }

            PowerLaboratoryStreamSnapshot latest = null;
            for (int sample = 0; sample < block.SampleCount; sample++)
            {
                if (_filled == 0) _windowStartSampleIndex = block.StartSampleIndex + sample;
                for (int signal = 0; signal < _window.Length; signal++)
                {
                    double raw = block.GetSample(_channels[signal], sample);
                    double value = raw * _engineeringScales[signal];
                    if (!Finite(value) || (raw != 0.0
                        && _engineeringScales[signal] != 0.0 && value == 0.0))
                    {
                        ClearSegment();
                        _nextWindowBoundary = true;
                        return Empty(block, PowerLaboratoryStreamStatus.InvalidSample,
                            true, gapDetected, "A selected live signal contains a non-finite scaled sample.");
                    }
                    _window[signal][_filled] = value;
                }
                _filled++;
                if (_segmentSampleCount == long.MaxValue)
                {
                    ClearSegment();
                    _nextWindowBoundary = true;
                    return Empty(block, PowerLaboratoryStreamStatus.NumericRangeExceeded,
                        true, gapDetected, "The contiguous live sample counter exceeded its supported range.");
                }
                _segmentSampleCount++;
                if (_filled == _configuration.WindowSamples)
                {
                    long windowEnd = _windowStartSampleIndex + _configuration.WindowSamples;
                    if (ShouldAnalyzeWindow(windowEnd, block.SampleRateHz))
                    {
                        try
                        {
                            latest = AnalyzeWindow(block, gapDetected || block.GapAfter,
                                segmentBoundaryForBlock);
                            _lastAnalysisEndSampleIndex = windowEnd;
                        }
                        catch (ArgumentException ex)
                        {
                            ClearSegment();
                            _nextWindowBoundary = true;
                            return Empty(block, PowerLaboratoryStreamStatus.AnalysisRejected,
                                true, gapDetected, ex.Message);
                        }
                    }
                    else if (_skippedAnalysisWindows < long.MaxValue)
                    {
                        _skippedAnalysisWindows++;
                    }
                    _filled = 0;
                    _windowStartSampleIndex = -1L;
                }
            }

            _expectedSampleIndex = block.StartSampleIndex + block.SampleCount;
            _sampleRateHz = block.SampleRateHz;
            if (block.GapAfter)
            {
                ClearSegment();
                _nextWindowBoundary = true;
                _nextWindowGap = true;
            }
            else if (latest != null)
            {
                _nextWindowBoundary = false;
                _nextWindowGap = false;
            }
            if (latest != null) return latest;
            return Empty(block, PowerLaboratoryStreamStatus.NoData,
                boundary, gapDetected || block.GapAfter, string.Empty);
        }

        private PolyPhaseMetrics AnalyzePolyphaseWindow(double sampleRateHz)
        {
            if (_configuration.PolyphaseTopology == PowerPolyphaseTopology.ThreePhaseFourWirePhaseNeutral)
                return PolyPhaseAnalysis.Analyze(_window[2], _window[3], _window[4],
                    _window[5], _window[6], _window[7], sampleRateHz,
                    _configuration.MaxOrder);

            int count = _configuration.WindowSamples;
            double[] va = _lineVoltagePhaseScratch[0];
            double[] vb = _lineVoltagePhaseScratch[1];
            double[] vc = _lineVoltagePhaseScratch[2];
            double voltageResidualSquaredSum = 0.0;
            double lineVoltageSquaredSum = 0.0;
            double currentResidualSquaredSum = 0.0;
            double lineCurrentSquaredSum = 0.0;
            for (int i = 0; i < count; i++)
            {
                double vab = _window[2][i], vbc = _window[3][i], vca = _window[4][i];
                double voltageResidual = CheckedSum(CheckedSum(vab, vbc), vca);
                va[i] = CheckedSum(vab, -vca) / 3.0;
                vb[i] = CheckedSum(vbc, -vab) / 3.0;
                vc[i] = CheckedSum(vca, -vbc) / 3.0;
                if (!Finite(va[i]) || !Finite(vb[i]) || !Finite(vc[i]))
                    throw new ArgumentException("Line-to-line voltage conversion exceeded the finite numeric range.");
                voltageResidualSquaredSum = CheckedSum(voltageResidualSquaredSum,
                    CheckedProduct(voltageResidual, voltageResidual));
                lineVoltageSquaredSum = CheckedSum(lineVoltageSquaredSum,
                    CheckedSum(CheckedSum(CheckedProduct(vab, vab), CheckedProduct(vbc, vbc)),
                        CheckedProduct(vca, vca)));

                double ia = _window[5][i], ib = _window[6][i], ic = _window[7][i];
                double currentResidual = CheckedSum(CheckedSum(ia, ib), ic);
                currentResidualSquaredSum = CheckedSum(currentResidualSquaredSum,
                    CheckedProduct(currentResidual, currentResidual));
                lineCurrentSquaredSum = CheckedSum(lineCurrentSquaredSum,
                    CheckedSum(CheckedSum(CheckedProduct(ia, ia), CheckedProduct(ib, ib)),
                        CheckedProduct(ic, ic)));
            }
            double voltageResidualRms = Math.Sqrt(voltageResidualSquaredSum / count);
            double lineVoltageRms = Math.Sqrt(lineVoltageSquaredSum / (3.0 * count));
            double currentResidualRms = Math.Sqrt(currentResidualSquaredSum / count);
            double lineCurrentRms = Math.Sqrt(lineCurrentSquaredSum / (3.0 * count));
            if (!Finite(voltageResidualRms) || !Finite(lineVoltageRms)
                || !Finite(currentResidualRms) || !Finite(lineCurrentRms))
                throw new ArgumentException("3P3W voltage/current closure is outside the finite numeric range.");
            if (lineVoltageRms > 0.0 && voltageResidualRms / lineVoltageRms > 0.05)
                throw new ArgumentException("3P3W line-to-line voltages fail the 5% RMS closure precheck (Vab + Vbc + Vca); verify phase order, polarity, topology and channel scales.");
            if (lineCurrentRms > 0.0 && currentResidualRms / lineCurrentRms > 0.05)
                throw new ArgumentException("3P3W line currents fail the 5% RMS closure precheck (Ia + Ib + Ic); verify channel mapping, polarity, topology and current scales.");
            return PolyPhaseAnalysis.Analyze(va, vb, vc, _window[5], _window[6],
                _window[7], sampleRateHz, _configuration.MaxOrder);
        }

        private bool ShouldAnalyzeWindow(long windowEndSampleIndex, double sampleRateHz)
        {
            if (_lastAnalysisEndSampleIndex < 0) return true;
            double required = sampleRateHz
                * (_configuration.MinAnalysisIntervalMilliseconds / 1000.0);
            if (!Finite(required) || required >= 9223372036854775808.0) return false;
            long minimumSamples = Math.Max(_configuration.WindowSamples,
                (long)Math.Ceiling(required));
            return windowEndSampleIndex >= _lastAnalysisEndSampleIndex
                && windowEndSampleIndex - _lastAnalysisEndSampleIndex >= minimumSamples;
        }

        private PowerLaboratoryStreamSnapshot AnalyzeWindow(PlanarLiveReadBlock block,
            bool gapDetected, bool segmentBoundary)
        {
            PowerMetrics ac = null, motorElectrical = null;
            PolyPhaseMetrics polyphase = null;
            EfficiencyResult efficiency = null;
            RpmProfile rpm = null;
            OrderRow[] motorOrders = null;
            OrderWaterfallResult waterfall = null;
            double meanTorque = double.NaN, mechanicalPower = double.NaN;
            bool hasMotorEfficiency = false;
            double motorEfficiency = double.NaN;
            string message = string.Empty;

            switch (_configuration.Kind)
            {
                case PowerLaboratoryStreamKind.AcPower:
                    ac = PowerAnalysis.Analyze(_window[0], _window[1],
                        block.SampleRateHz, _configuration.MaxOrder);
                    break;
                case PowerLaboratoryStreamKind.PolyphaseEfficiency:
                    PowerMetrics input = PowerAnalysis.Analyze(_window[0], _window[1],
                        block.SampleRateHz, _configuration.MaxOrder);
                    polyphase = AnalyzePolyphaseWindow(block.SampleRateHz);
                    efficiency = EfficiencyAnalysis.Measure3V3I(input, polyphase);
                    break;
                case PowerLaboratoryStreamKind.Motor:
                    motorElectrical = PowerAnalysis.Analyze(_window[0], _window[1],
                        block.SampleRateHz, _configuration.MaxOrder);
                    try
                    {
                        int[] edges = RpmAnalysis.DetectRisingEdges(_window[2],
                            _configuration.TachLowLevel, _configuration.TachHighLevel);
                        rpm = RpmAnalysis.FromEdges(edges, block.SampleRateHz,
                            _configuration.PulsesPerRevolution);
                        double rotationHz = rpm.MeanRpm / 60.0;
                        motorOrders = OrderAnalysis.AmplitudesAtOrders(_window[4],
                            block.SampleRateHz, rotationHz, _orders);
                        waterfall = OrderWaterfall.Analyze(_window[4], block.SampleRateHz,
                            edges, _configuration.PulsesPerRevolution,
                            _orders, _configuration.WaterfallBlockSamples,
                            _configuration.WaterfallHopSamples);
                        double torqueSum = 0.0;
                        for (int i = 0; i < _window[3].Length; i++)
                            torqueSum = CheckedSum(torqueSum, _window[3][i]);
                        meanTorque = torqueSum / _window[3].Length;
                        mechanicalPower = CheckedProduct(meanTorque,
                            CheckedProduct(rotationHz, 2.0 * Math.PI));
                        if (motorElectrical.ActiveW > 0.0 && Finite(mechanicalPower))
                        {
                            double candidateEfficiency = 100.0 * mechanicalPower / motorElectrical.ActiveW;
                            if (Finite(candidateEfficiency))
                            {
                                motorEfficiency = candidateEfficiency;
                                hasMotorEfficiency = true;
                            }
                        }
                    }
                    catch (ArgumentException ex)
                    {
                        message = "Electrical power is available; tach/torque/order result unavailable: " + ex.Message;
                    }
                    break;
                default:
                    throw new ArgumentException("Unsupported live analysis kind.");
            }

            _windowSequence++;
            int displaySampleCount = Math.Min(2048, _configuration.WindowSamples);
            long displayStartSampleIndex = _windowStartSampleIndex
                + _configuration.WindowSamples - displaySampleCount;
            double[][] displaySignals = CaptureDisplaySignals(displaySampleCount);
            return new PowerLaboratoryStreamSnapshot(PowerLaboratoryStreamStatus.Data,
                _configuration.Kind, block, _windowStartSampleIndex,
                _windowStartSampleIndex + _configuration.WindowSamples,
                _windowSequence, _skippedAnalysisWindows,
                _configuration.WindowSamples, 0, segmentBoundary,
                gapDetected, message, ac,
                motorElectrical, polyphase, efficiency, rpm, motorOrders,
                waterfall, meanTorque, mechanicalPower, hasMotorEfficiency,
                motorEfficiency, displaySignals, displaySampleCount,
                displayStartSampleIndex);
        }

        private double[][] CaptureDisplaySignals(int displaySampleCount)
        {
            var signals = new double[_window.Length][];
            int sourceOffset = _configuration.WindowSamples - displaySampleCount;
            for (int signal = 0; signal < _window.Length; signal++)
            {
                signals[signal] = new double[displaySampleCount];
                Array.Copy(_window[signal], sourceOffset, signals[signal], 0,
                    displaySampleCount);
            }
            return signals;
        }

        private PowerLaboratoryStreamSnapshot Empty(PlanarLiveReadBlock block,
            PowerLaboratoryStreamStatus status, bool boundary, bool gap, string message)
        {
            return new PowerLaboratoryStreamSnapshot(status, _configuration.Kind,
                block, _windowStartSampleIndex, _windowStartSampleIndex < 0 ? -1L
                    : _windowStartSampleIndex + _filled,
                _windowSequence, _skippedAnalysisWindows,
                _configuration.WindowSamples, _filled, boundary, gap, message,
                null, null, null, null, null,
                null, null, double.NaN, double.NaN, false, double.NaN,
                null, 0, -1L);
        }

        private void ClearSegment()
        {
            _filled = 0;
            _segmentSampleCount = 0L;
            _expectedSampleIndex = -1L;
            _windowStartSampleIndex = -1L;
            _lastAnalysisEndSampleIndex = -1L;
            _skippedAnalysisWindows = 0L;
        }

        private static int FindPlane(PlanarLiveReadBlock block, int scopeChannel)
        {
            for (int plane = 0; plane < block.PlaneCount; plane++)
                if (block.GetScopeChannelForPlane(plane) == scopeChannel) return plane;
            return -1;
        }

        private static bool ValidHardwareMap(ChannelLinearMap map)
        {
            return map.IsValid && Finite(map.Slope) && Finite(map.Intercept);
        }

        private static bool Finite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static double CheckedSum(double left, double right)
        {
            double value = left + right;
            if (!Finite(value)) throw new ArgumentException("A live derived-value sum exceeded the finite numeric range.");
            return value;
        }

        private static double CheckedProduct(double left, double right)
        {
            double value = left * right;
            if (!Finite(value) || (left != 0.0 && right != 0.0 && value == 0.0))
                throw new ArgumentException("A live derived value exceeded the supported numeric range.");
            return value;
        }
    }
}
