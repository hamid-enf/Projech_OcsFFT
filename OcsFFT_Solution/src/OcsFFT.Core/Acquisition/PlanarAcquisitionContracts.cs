using System;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Raw sample storage width in the hardware-independent planar acquisition engine.
    /// Value equals bytes per sample.
    /// </summary>
    public enum SampleCodeFormat
    {
        Int8 = 1,
        Int16 = 2,
        Float64 = 8
    }

    /// <summary>
    /// Exact affine calibration and front-end mapping from stored raw sample code c
    /// to engineering/conditioned value y = Slope * c + Intercept.
    /// Linear calibration commutes with min, max, sum, and sum-of-squares, allowing
    /// multi-gigasample envelope rendering and RMS/Mean/Vpp metrology directly from
    /// integer pyramid aggregates without per-sample float64 expansion.
    /// </summary>
    public struct ChannelLinearMap
    {
        public double Slope;
        public double Intercept;
        public bool IsGnd;
        public bool IsValid;
        public int ResolutionBits;
        public string Unit;

        public static ChannelLinearMap Identity(int resolutionBits)
        {
            ChannelLinearMap m = new ChannelLinearMap();
            m.Slope = 1.0;
            m.Intercept = 0.0;
            m.IsGnd = false;
            m.IsValid = true;
            m.ResolutionBits = resolutionBits;
            m.Unit = "V";
            return m;
        }

        public static ChannelLinearMap Invalid(string unit)
        {
            ChannelLinearMap m = new ChannelLinearMap();
            m.Slope = double.NaN;
            m.Intercept = double.NaN;
            m.IsGnd = false;
            m.IsValid = false;
            m.ResolutionBits = 0;
            m.Unit = string.IsNullOrEmpty(unit) ? "V" : unit;
            return m;
        }

        /// <summary>
        /// Exact affine composition matching EnfDevice.EmitFrameCore and EnfVolts.ToVoltsCode:
        ///   code16 = isInt8 ? 256.0 * raw : raw
        ///   rawVolts = (code16 + 32768.0) / 65535.0 * effVref
        ///   pinVolts = rawVolts * gainTrim + offsetTrim
        ///   dutVolts = pinVolts * probeTrim
        ///   engineering = profileSlope * dutVolts + profileOffset
        /// </summary>
        public static ChannelLinearMap FromEnfCalibration(
            bool isInt8,
            int resolutionBits,
            double effVref,
            double gainTrim,
            double offsetTrim,
            double probeTrim,
            double profileSlope,
            double profileOffset,
            string unit)
        {
            bool valid = effVref > 0.0 && !double.IsNaN(effVref) && !double.IsInfinity(effVref)
                && gainTrim > 0.0 && !double.IsNaN(gainTrim) && !double.IsInfinity(gainTrim)
                && !double.IsNaN(offsetTrim) && !double.IsInfinity(offsetTrim)
                && probeTrim > 0.0 && !double.IsNaN(probeTrim) && !double.IsInfinity(probeTrim)
                && !double.IsNaN(profileSlope) && !double.IsInfinity(profileSlope) && profileSlope != 0.0
                && !double.IsNaN(profileOffset) && !double.IsInfinity(profileOffset);
            if (!valid)
            {
                return Invalid(unit);
            }

            double codeScale = isInt8 ? 256.0 : 1.0;
            double vPerCode16 = (effVref / 65535.0) * gainTrim * probeTrim * profileSlope;
            double slope = vPerCode16 * codeScale;
            double zeroCodeVolts = (32768.0 / 65535.0) * effVref;
            double intercept = profileSlope * ((zeroCodeVolts * gainTrim + offsetTrim) * probeTrim) + profileOffset;

            ChannelLinearMap m = new ChannelLinearMap();
            m.Slope = slope;
            m.Intercept = intercept;
            m.IsGnd = false;
            m.IsValid = !double.IsNaN(slope) && !double.IsInfinity(slope)
                && !double.IsNaN(intercept) && !double.IsInfinity(intercept);
            m.ResolutionBits = resolutionBits;
            m.Unit = string.IsNullOrEmpty(unit) ? "V" : unit;
            return m;
        }

        /// <summary>
        /// Compose a ScopeChannel's vertical front-end (Scale, Offset, Probe, Coupling, Invert)
        /// onto this hardware calibration map. For AC coupling, dcBaselineEngineering is the
        /// tracked slow DC baseline in post-divider/probe volts prior to invert.
        /// </summary>
        public ChannelLinearMap ComposeScopeFrontEnd(
            double probe,
            double externalScale,
            double externalOffset,
            ChannelCoupling coupling,
            bool invert,
            double dcBaselinePreInvert)
        {
            if (!IsValid)
            {
                return this;
            }
            ChannelLinearMap m = this;
            if (coupling == ChannelCoupling.GND)
            {
                m.Slope = 0.0;
                m.Intercept = 0.0;
                m.IsGnd = true;
                return m;
            }

            double gain = probe * externalScale;
            double newSlope = Slope * gain;
            double newIntercept = Intercept * gain + externalOffset;
            if (coupling == ChannelCoupling.AC && !double.IsNaN(dcBaselinePreInvert) && !double.IsInfinity(dcBaselinePreInvert))
            {
                newIntercept -= dcBaselinePreInvert;
            }
            if (invert)
            {
                newSlope = -newSlope;
                newIntercept = -newIntercept;
            }
            m.Slope = newSlope;
            m.Intercept = newIntercept;
            m.IsGnd = false;
            return m;
        }

        public double MapValue(double rawCode)
        {
            if (!IsValid || double.IsNaN(rawCode) || double.IsInfinity(rawCode))
            {
                return double.NaN;
            }
            if (IsGnd)
            {
                return 0.0;
            }
            return Slope * rawCode + Intercept;
        }

        public void MapExtrema(double rawMin, double rawMax, out double outMin, out double outMax)
        {
            outMin = double.NaN;
            outMax = double.NaN;
            if (!IsValid || double.IsNaN(rawMin) || double.IsNaN(rawMax))
            {
                return;
            }
            if (IsGnd)
            {
                outMin = 0.0;
                outMax = 0.0;
                return;
            }
            double a = Slope * rawMin + Intercept;
            double b = Slope * rawMax + Intercept;
            if (a <= b)
            {
                outMin = a;
                outMax = b;
            }
            else
            {
                outMin = b;
                outMax = a;
            }
        }

        public void MapMoments(long count, double rawSum, double rawSumSq, out double mean, out double rms, out double acRms)
        {
            mean = 0.0;
            rms = 0.0;
            acRms = 0.0;
            if (!IsValid || count <= 0)
            {
                return;
            }
            if (IsGnd)
            {
                return;
            }
            double invN = 1.0 / count;
            double rawMean = rawSum * invN;
            mean = Slope * rawMean + Intercept;

            // Exact affine second moment:
            // E[(a*X + b)^2] = a^2 * E[X^2] + 2*a*b * E[X] + b^2
            double rawMeanSq = rawSumSq * invN;
            double rawVar = rawMeanSq - rawMean * rawMean;
            if (rawVar < 0.0)
            {
                rawVar = 0.0;
            }
            acRms = Math.Abs(Slope) * Math.Sqrt(rawVar);
            double totalMeanSq = mean * mean + (Slope * Slope) * rawVar;
            if (totalMeanSq < 0.0)
            {
                totalMeanSq = 0.0;
            }
            rms = Math.Sqrt(totalMeanSq);
        }
    }

    /// <summary>
    /// One store's coherent publication boundary for a render pass. Pages
    /// are not pinned: readers must still handle eviction during a long pass.
    /// </summary>
    public struct PlanarStoreSnapshot
    {
        internal readonly object Owner;
        internal readonly long Generation;
        public readonly bool IsSeeded;
        public readonly bool SampleIndexEstimated;
        public readonly long FirstValidG;
        public readonly long PublishedG;
        public readonly double SampleRateHz;
        public readonly SharedTimeAxisSnapshot TimeAxis;
        public readonly GapLedgerSnapshot Gaps;

        /// <summary>True only for snapshots from the same store reset epoch.
        /// This does not pin retained pages or validate concurrent ingress.</summary>
        public bool HasSameStoreGeneration(PlanarStoreSnapshot other)
        {
            return Owner != null && object.ReferenceEquals(Owner, other.Owner) && Generation == other.Generation;
        }

        internal PlanarStoreSnapshot(object owner, long generation, bool isSeeded, bool sampleIndexEstimated,
            long firstValidG, long publishedG, double sampleRateHz, SharedTimeAxisSnapshot timeAxis, GapLedgerSnapshot gaps)
        {
            Owner = owner;
            Generation = generation;
            IsSeeded = isSeeded;
            SampleIndexEstimated = sampleIndexEstimated;
            FirstValidG = firstValidG;
            PublishedG = publishedG;
            SampleRateHz = sampleRateHz;
            TimeAxis = timeAxis;
            Gaps = gaps;
        }
    }

    /// <summary>
    /// Lockstep multi-channel planar frame delivered on one shared sample clock G.
    /// Buffers are read-only for the duration of the synchronous PlanarDataAvailable callback.
    /// </summary>
    public sealed class PlanarFrameGroup
    {
        public long FirstSampleIndex;
        public int SampleCount;
        public double SampleRateHz;
        public bool SampleIndexEstimated;
        public SampleCodeFormat Format;
        /// <summary>True only when each stored value represents an unaggregated
        /// ADC conversion. Packed offset-binary RAW has already been decoded to
        /// the same signed, left-aligned code domain as I16 before delivery.</summary>
        public bool IsRawAdcCodeData;
        /// <summary>ADC resolution carried by the acquisition metadata. Required
        /// with IsRawAdcCodeData for resolution-aware I16 rail-code statistics.</summary>
        public int ResolutionBits;
        public string[] ChannelIds;
        public ChannelLinearMap[] LinearMaps;
        public sbyte[][] Int8Planes;
        public short[][] Int16Planes;
        public double[][] Float64Planes;
        public bool Int16ContainsSignedByteCodes;
    }

    public sealed class PlanarFrameEventArgs : EventArgs
    {
        public readonly PlanarFrameGroup Group;

        public PlanarFrameEventArgs(PlanarFrameGroup group)
        {
            if (group == null) throw new ArgumentNullException("group");
            Group = group;
        }
    }

    /// <summary>
    /// Hardware-independent high-speed planar acquisition interface.
    /// Implemented by Ethernet (EnfDevice), SyntheticCounterDevice, and future USB 3.x / PCIe DMA drivers.
    /// </summary>
    public interface IPlanarAcquisitionDevice : IAcquisitionDevice
    {
        bool SupportsPlanarFrames { get; }
        event EventHandler<PlanarFrameEventArgs> PlanarDataAvailable;
    }
}
