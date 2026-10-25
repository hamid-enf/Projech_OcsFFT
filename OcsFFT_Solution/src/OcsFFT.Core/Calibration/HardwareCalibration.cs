using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Calibration
{
    /// <summary>
    /// R184 (Phase 2 Step 2.1): Metrology provenance of an active <see cref="CalTable"/>.
    /// Every live scope channel, ScopeTapHub broadcast, and saved .enfcap capture records
    /// whether voltages come from nominal 3.300 V or traceable calibration.
    /// </summary>
    public enum CalibrationSourceKind
    {
        NominalUncalibrated = 0,
        SiliconVrefInt = 1,
        BenchTwoPoint = 2,
        LoadedCertificate = 3
    }

    /// <summary>
    /// Per-channel ADC front-end calibration model:
    ///   V_pin = V_raw_vref * GainTrim + OffsetVolts
    ///   V_dut = V_pin * ProbeTrim
    /// Nominal uncalibrated values are GainTrim = 1.0, OffsetVolts = 0.0, ProbeTrim = 1.0.
    /// </summary>
    public sealed class AdcChannelCal
    {
        public string ChannelId { get; set; } = "CH1";
        public double GainTrim { get; set; } = 1.0;
        public double OffsetVolts { get; set; } = 0.0;
        public double ProbeTrim { get; set; } = 1.0;

        public AdcChannelCal Clone()
        {
            return new AdcChannelCal { ChannelId = ChannelId, GainTrim = GainTrim, OffsetVolts = OffsetVolts, ProbeTrim = ProbeTrim };
        }

        public bool IsIdentity
        {
            get { return Math.Abs(GainTrim - 1.0) <= 1e-9 && Math.Abs(OffsetVolts) <= 1e-9 && Math.Abs(ProbeTrim - 1.0) <= 1e-9; }
        }

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(ChannelId)) throw new ArgumentException("ADC calibration ChannelId is required.");
            if (double.IsNaN(GainTrim) || double.IsInfinity(GainTrim) || GainTrim < 0.25 || GainTrim > 4.0)
                throw new ArgumentOutOfRangeException(nameof(GainTrim), "ADC GainTrim must lie within [0.25 .. 4.00].");
            if (double.IsNaN(OffsetVolts) || double.IsInfinity(OffsetVolts) || OffsetVolts < -2.5 || OffsetVolts > 2.5)
                throw new ArgumentOutOfRangeException(nameof(OffsetVolts), "ADC OffsetVolts must lie within [-2.50 .. +2.50] V.");
            if (double.IsNaN(ProbeTrim) || double.IsInfinity(ProbeTrim) || ProbeTrim < 0.05 || ProbeTrim > 1000.0)
                throw new ArgumentOutOfRangeException(nameof(ProbeTrim), "ADC ProbeTrim must lie within [0.05 .. 1000.0].");
        }

        public double ApplyPinVolts(double vRawAtEffectiveVref)
        {
            return (vRawAtEffectiveVref * GainTrim + OffsetVolts) * ProbeTrim;
        }

        /// <summary>
        /// Exact 2-point linear calibration solver from two measured raw-Vref readings
        /// (<paramref name="measuredLowV"/>, <paramref name="measuredHighV"/>) and two external
        /// reference DMM voltages (<paramref name="dmmLowV"/>, <paramref name="dmmHighV"/>).
        /// </summary>
        public static AdcChannelCal SolveTwoPoint(string channelId, double measuredLowV, double dmmLowV, double measuredHighV, double dmmHighV, double probeTrim)
        {
            double spanMeas = measuredHighV - measuredLowV;
            if (double.IsNaN(spanMeas) || double.IsInfinity(spanMeas) || Math.Abs(spanMeas) < 0.02)
                throw new ArgumentException("Two-point calibration requires at least 20 mV separation between Low and High measured points.");
            if (probeTrim <= 0.0 || double.IsNaN(probeTrim) || double.IsInfinity(probeTrim))
                probeTrim = 1.0;

            double pinLow = dmmLowV / probeTrim;
            double pinHigh = dmmHighV / probeTrim;
            double gain = (pinHigh - pinLow) / spanMeas;
            double offset = pinLow - gain * measuredLowV;
            var solved = new AdcChannelCal
            {
                ChannelId = string.IsNullOrWhiteSpace(channelId) ? "CH1" : channelId.Trim(),
                GainTrim = gain,
                OffsetVolts = offset,
                ProbeTrim = probeTrim
            };
            solved.Validate();
            return solved;
        }

        /// <summary>
        /// Multi-point Ordinary Least Squares (OLS) linear calibration solver returning worst-case residual in millivolts.
        /// </summary>
        public static AdcChannelCal SolveLeastSquares(string channelId, double[] measuredVolts, double[] dmmVolts, double probeTrim, out double maxResidualMv)
        {
            if (measuredVolts == null || dmmVolts == null || measuredVolts.Length != dmmVolts.Length || measuredVolts.Length < 2)
                throw new ArgumentException("Least-squares calibration requires matching measuredVolts and dmmVolts arrays of length >= 2.");
            if (probeTrim <= 0.0 || double.IsNaN(probeTrim) || double.IsInfinity(probeTrim))
                probeTrim = 1.0;

            int n = measuredVolts.Length;
            double meanX = 0.0;
            double meanY = 0.0;
            for (int i = 0; i < n; i++)
            {
                meanX += measuredVolts[i];
                meanY += dmmVolts[i] / probeTrim;
            }
            meanX /= n;
            meanY /= n;

            double sxx = 0.0;
            double sxy = 0.0;
            for (int i = 0; i < n; i++)
            {
                double dx = measuredVolts[i] - meanX;
                double dy = (dmmVolts[i] / probeTrim) - meanY;
                sxx += dx * dx;
                sxy += dx * dy;
            }
            if (sxx < 1e-6)
                throw new ArgumentException("Least-squares calibration points are collinear/degenerate in X (insufficient voltage span).");

            double gain = sxy / sxx;
            double offset = meanY - gain * meanX;
            var solved = new AdcChannelCal
            {
                ChannelId = string.IsNullOrWhiteSpace(channelId) ? "CH1" : channelId.Trim(),
                GainTrim = gain,
                OffsetVolts = offset,
                ProbeTrim = probeTrim
            };
            solved.Validate();

            double worstMv = 0.0;
            for (int i = 0; i < n; i++)
            {
                double pred = solved.ApplyPinVolts(measuredVolts[i]);
                double errMv = Math.Abs(pred - dmmVolts[i]) * 1000.0;
                if (errMv > worstMv) worstMv = errMv;
            }
            maxResidualMv = worstMv;
            return solved;
        }
    }

    /// <summary>
    /// Per-channel DAC output calibration model:
    ///   Physical pin behaviour: V_pin = V_cmd * GainTrim + OffsetVolts
    ///   Inverse pre-compensation before DAC quantization: V_cmd = (V_target - OffsetVolts) / GainTrim.
    /// </summary>
    public sealed class DacChannelCal
    {
        public int ChannelIndex { get; set; }
        public string PinName { get; set; } = "PA4";
        public double GainTrim { get; set; } = 1.0;
        public double OffsetVolts { get; set; } = 0.0;

        public DacChannelCal Clone()
        {
            return new DacChannelCal { ChannelIndex = ChannelIndex, PinName = PinName, GainTrim = GainTrim, OffsetVolts = OffsetVolts };
        }

        public bool IsIdentity
        {
            get { return Math.Abs(GainTrim - 1.0) <= 1e-9 && Math.Abs(OffsetVolts) <= 1e-9; }
        }

        public void Validate()
        {
            if (ChannelIndex < 0 || ChannelIndex > 7)
                throw new ArgumentOutOfRangeException(nameof(ChannelIndex), "DAC ChannelIndex must lie in 0..7.");
            if (double.IsNaN(GainTrim) || double.IsInfinity(GainTrim) || GainTrim < 0.5 || GainTrim > 2.0)
                throw new ArgumentOutOfRangeException(nameof(GainTrim), "DAC GainTrim must lie within [0.50 .. 2.00].");
            if (double.IsNaN(OffsetVolts) || double.IsInfinity(OffsetVolts) || OffsetVolts < -1.0 || OffsetVolts > 1.0)
                throw new ArgumentOutOfRangeException(nameof(OffsetVolts), "DAC OffsetVolts must lie within [-1.00 .. +1.00] V.");
        }

        public double PrecompensateVolts(double targetPinVolts)
        {
            return (targetPinVolts - OffsetVolts) / GainTrim;
        }

        public static DacChannelCal SolveTwoPoint(int channelIndex, string pinName, double cmdLowV, double dmmLowV, double cmdHighV, double dmmHighV)
        {
            double spanCmd = cmdHighV - cmdLowV;
            if (double.IsNaN(spanCmd) || double.IsInfinity(spanCmd) || Math.Abs(spanCmd) < 0.05)
                throw new ArgumentException("DAC two-point calibration requires at least 50 mV separation between Low and High command points.");
            double gain = (dmmHighV - dmmLowV) / spanCmd;
            double offset = dmmLowV - gain * cmdLowV;
            var solved = new DacChannelCal
            {
                ChannelIndex = channelIndex,
                PinName = string.IsNullOrWhiteSpace(pinName) ? (channelIndex == 1 ? "PA5" : "PA4") : pinName.Trim(),
                GainTrim = gain,
                OffsetVolts = offset
            };
            solved.Validate();
            return solved;
        }
    }

    /// <summary>
    /// End-to-end hardware metrology calibration table for STM32H743 / ENF instruments.
    /// Carries VREF+ rail calibration (nominal vs silicon VREFINT vs external DMM),
    /// per-channel ADC gain/offset/probe trims (CH1..CH4), and per-channel DAC output
    /// pre-compensation trims (PA4/PA5).
    /// </summary>
    public sealed class CalTable
    {
        public const double DefaultNominalVrefVolts = 3.3;

        public string Schema { get; set; } = "enf.cal/v1";
        public string BoardModel { get; set; } = "STM32H743IIT6 / EWB-NANO-FULL V6";
        public string FirmwareVersion { get; set; } = "";
        public string CalibratedUtc { get; set; } = "";
        public CalibrationSourceKind SourceKind { get; set; } = CalibrationSourceKind.NominalUncalibrated;
        public double NominalVrefVolts { get; set; } = DefaultNominalVrefVolts;
        public double MeasuredVrefVolts { get; set; } = 0.0;
        public bool UseMeasuredVref { get; set; } = false;
        public string Notes { get; set; } = "";
        public List<AdcChannelCal> AdcChannels { get; set; } = new List<AdcChannelCal>();
        public List<DacChannelCal> DacChannels { get; set; } = new List<DacChannelCal>();

        public static CalTable CreateNominal(double nominalVrefVolts = DefaultNominalVrefVolts)
        {
            double vref = (nominalVrefVolts > 0.5 && nominalVrefVolts <= 10.0) ? nominalVrefVolts : DefaultNominalVrefVolts;
            var table = new CalTable
            {
                NominalVrefVolts = vref,
                MeasuredVrefVolts = 0.0,
                UseMeasuredVref = false,
                SourceKind = CalibrationSourceKind.NominalUncalibrated
            };
            table.EnsureDefaultChannels();
            return table;
        }

        public static CalTable CreateFromSiliconVref(double measuredVrefVolts, string boardModel, string firmwareVersion)
        {
            var table = CreateNominal(DefaultNominalVrefVolts);
            if (!string.IsNullOrWhiteSpace(boardModel)) table.BoardModel = boardModel.Trim();
            if (!string.IsNullOrWhiteSpace(firmwareVersion)) table.FirmwareVersion = firmwareVersion.Trim();
            if (measuredVrefVolts >= 1.6 && measuredVrefVolts <= 3.8)
            {
                table.MeasuredVrefVolts = measuredVrefVolts;
                table.UseMeasuredVref = true;
                table.SourceKind = CalibrationSourceKind.SiliconVrefInt;
                table.CalibratedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            }
            return table;
        }

        public void EnsureDefaultChannels()
        {
            if (AdcChannels == null) AdcChannels = new List<AdcChannelCal>();
            string[] ids = new[] { "CH1", "CH2", "CH3", "CH4" };
            for (int i = 0; i < ids.Length; i++)
            {
                if (FindAdc(ids[i]) == null)
                    AdcChannels.Add(new AdcChannelCal { ChannelId = ids[i] });
            }
            if (DacChannels == null) DacChannels = new List<DacChannelCal>();
            if (FindDac(0) == null) DacChannels.Add(new DacChannelCal { ChannelIndex = 0, PinName = "PA4" });
            if (FindDac(1) == null) DacChannels.Add(new DacChannelCal { ChannelIndex = 1, PinName = "PA5" });
        }

        public CalTable Clone()
        {
            var copy = new CalTable
            {
                Schema = Schema,
                BoardModel = BoardModel,
                FirmwareVersion = FirmwareVersion,
                CalibratedUtc = CalibratedUtc,
                SourceKind = SourceKind,
                NominalVrefVolts = NominalVrefVolts,
                MeasuredVrefVolts = MeasuredVrefVolts,
                UseMeasuredVref = UseMeasuredVref,
                Notes = Notes
            };
            if (AdcChannels != null)
            {
                for (int i = 0; i < AdcChannels.Count; i++)
                {
                    if (AdcChannels[i] != null) copy.AdcChannels.Add(AdcChannels[i].Clone());
                }
            }
            if (DacChannels != null)
            {
                for (int i = 0; i < DacChannels.Count; i++)
                {
                    if (DacChannels[i] != null) copy.DacChannels.Add(DacChannels[i].Clone());
                }
            }
            copy.EnsureDefaultChannels();
            return copy;
        }

        public double EffectiveVrefVolts
        {
            get
            {
                if (UseMeasuredVref && MeasuredVrefVolts >= 1.6 && MeasuredVrefVolts <= 3.8)
                    return MeasuredVrefVolts;
                return (NominalVrefVolts > 0.5 && NominalVrefVolts <= 10.0) ? NominalVrefVolts : DefaultNominalVrefVolts;
            }
        }

        public bool IsCalibrated
        {
            get
            {
                if (SourceKind != CalibrationSourceKind.NominalUncalibrated) return true;
                if (UseMeasuredVref && MeasuredVrefVolts >= 1.6 && MeasuredVrefVolts <= 3.8) return true;
                if (AdcChannels != null)
                {
                    for (int i = 0; i < AdcChannels.Count; i++)
                    {
                        if (AdcChannels[i] != null && !AdcChannels[i].IsIdentity) return true;
                    }
                }
                if (DacChannels != null)
                {
                    for (int i = 0; i < DacChannels.Count; i++)
                    {
                        if (DacChannels[i] != null && !DacChannels[i].IsIdentity) return true;
                    }
                }
                return false;
            }
        }

        public string ProvenanceBadge
        {
            get
            {
                double vref = EffectiveVrefVolts;
                if (!IsCalibrated)
                    return "UNCAL · " + vref.ToString("0.000", CultureInfo.InvariantCulture) + "V NOM";
                switch (SourceKind)
                {
                    case CalibrationSourceKind.SiliconVrefInt:
                        return "CAL · VREFINT " + vref.ToString("0.000", CultureInfo.InvariantCulture) + "V";
                    case CalibrationSourceKind.BenchTwoPoint:
                        return "CAL · 2-PT " + vref.ToString("0.000", CultureInfo.InvariantCulture) + "V";
                    case CalibrationSourceKind.LoadedCertificate:
                        return "CAL · .ENFCAL " + vref.ToString("0.000", CultureInfo.InvariantCulture) + "V";
                    default:
                        return "CAL · " + vref.ToString("0.000", CultureInfo.InvariantCulture) + "V";
                }
            }
        }

        public string ProvenanceSummary
        {
            get
            {
                double vref = EffectiveVrefVolts;
                if (!IsCalibrated)
                    return "Uncalibrated (Vref nominal " + vref.ToString("0.0000", CultureInfo.InvariantCulture) + " V)";

                int trimmedAdc = 0;
                if (AdcChannels != null)
                {
                    for (int i = 0; i < AdcChannels.Count; i++)
                    {
                        if (AdcChannels[i] != null && !AdcChannels[i].IsIdentity) trimmedAdc++;
                    }
                }
                int trimmedDac = 0;
                if (DacChannels != null)
                {
                    for (int i = 0; i < DacChannels.Count; i++)
                    {
                        if (DacChannels[i] != null && !DacChannels[i].IsIdentity) trimmedDac++;
                    }
                }
                return "Calibrated (" + SourceKind
                    + ", Vref=" + vref.ToString("0.0000", CultureInfo.InvariantCulture) + " V"
                    + ", ADC trims=" + trimmedAdc.ToString(CultureInfo.InvariantCulture)
                    + ", DAC trims=" + trimmedDac.ToString(CultureInfo.InvariantCulture) + ")";
            }
        }

        public void Validate()
        {
            if (double.IsNaN(NominalVrefVolts) || double.IsInfinity(NominalVrefVolts) || NominalVrefVolts < 0.5 || NominalVrefVolts > 10.0)
                throw new ArgumentOutOfRangeException(nameof(NominalVrefVolts), "NominalVrefVolts must lie within [0.50 .. 10.0] V.");
            if (UseMeasuredVref && (double.IsNaN(MeasuredVrefVolts) || double.IsInfinity(MeasuredVrefVolts) || MeasuredVrefVolts < 1.6 || MeasuredVrefVolts > 3.8))
                throw new ArgumentOutOfRangeException(nameof(MeasuredVrefVolts), "MeasuredVrefVolts must lie within [1.60 .. 3.80] V when UseMeasuredVref is enabled.");
            if (AdcChannels != null)
            {
                for (int i = 0; i < AdcChannels.Count; i++)
                {
                    if (AdcChannels[i] != null) AdcChannels[i].Validate();
                }
            }
            if (DacChannels != null)
            {
                for (int i = 0; i < DacChannels.Count; i++)
                {
                    if (DacChannels[i] != null) DacChannels[i].Validate();
                }
            }
        }

        public AdcChannelCal FindAdc(string channelId)
        {
            if (string.IsNullOrWhiteSpace(channelId) || AdcChannels == null) return null;
            string key = channelId.Trim();
            for (int i = 0; i < AdcChannels.Count; i++)
            {
                AdcChannelCal c = AdcChannels[i];
                if (c != null && string.Equals(c.ChannelId, key, StringComparison.OrdinalIgnoreCase))
                    return c;
            }
            return null;
        }

        public AdcChannelCal FindAdcByIndex(int channelIndexZeroBased)
        {
            return FindAdc("CH" + (channelIndexZeroBased + 1).ToString(CultureInfo.InvariantCulture));
        }

        public void UpsertAdc(AdcChannelCal cal)
        {
            if (cal == null) throw new ArgumentNullException(nameof(cal));
            cal.Validate();
            if (AdcChannels == null) AdcChannels = new List<AdcChannelCal>();
            for (int i = 0; i < AdcChannels.Count; i++)
            {
                if (AdcChannels[i] != null && string.Equals(AdcChannels[i].ChannelId, cal.ChannelId, StringComparison.OrdinalIgnoreCase))
                {
                    AdcChannels[i] = cal.Clone();
                    return;
                }
            }
            AdcChannels.Add(cal.Clone());
        }

        public DacChannelCal FindDac(int channelIndex)
        {
            if (DacChannels == null) return null;
            for (int i = 0; i < DacChannels.Count; i++)
            {
                DacChannelCal d = DacChannels[i];
                if (d != null && d.ChannelIndex == channelIndex)
                    return d;
            }
            return null;
        }

        public void UpsertDac(DacChannelCal cal)
        {
            if (cal == null) throw new ArgumentNullException(nameof(cal));
            cal.Validate();
            if (DacChannels == null) DacChannels = new List<DacChannelCal>();
            for (int i = 0; i < DacChannels.Count; i++)
            {
                if (DacChannels[i] != null && DacChannels[i].ChannelIndex == cal.ChannelIndex)
                {
                    DacChannels[i] = cal.Clone();
                    return;
                }
            }
            DacChannels.Add(cal.Clone());
        }

        /// <summary>
        /// Converts a signed wire ADC sample (centered around half-scale: u16 - 32768)
        /// into calibrated physical volts in a single fused multiply-add.
        /// When uncalibrated, matches <c>((raw + 32768) / 65535.0) * Vref</c> bit-for-bit.
        /// </summary>
        public double ConvertSignedWireSample(int channelIndexZeroBased, short signedWireSample)
        {
            double vRaw = ((signedWireSample + 32768) / 65535.0) * EffectiveVrefVolts;
            AdcChannelCal adc = FindAdcByIndex(channelIndexZeroBased);
            if (adc == null || adc.IsIdentity) return vRaw;
            return adc.ApplyPinVolts(vRaw);
        }

        /// <summary>
        /// Zero-allocation in-place calibration pass over an array of nominal-Vref pin volts.
        /// </summary>
        public void ApplyAdcInPlace(string channelId, double[] samples, double sourceAssumedVrefVolts)
        {
            if (samples == null || samples.Length == 0) return;
            double srcVref = sourceAssumedVrefVolts > 0.0 ? sourceAssumedVrefVolts : DefaultNominalVrefVolts;
            double vrefRatio = EffectiveVrefVolts / srcVref;
            AdcChannelCal adc = FindAdc(channelId);
            double gain = vrefRatio * (adc != null ? adc.GainTrim * adc.ProbeTrim : 1.0);
            double offset = adc != null ? adc.OffsetVolts * adc.ProbeTrim : 0.0;
            if (Math.Abs(gain - 1.0) <= 1e-12 && Math.Abs(offset) <= 1e-12) return;
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = samples[i] * gain + offset;
            }
        }

        /// <summary>
        /// Returns a pre-compensated DAC voltage table so physical PA4/PA5 output matches target volts.
        /// When DAC trim is identity, returns the input array directly without allocation.
        /// </summary>
        public double[] CompensateDacTable(int dacChannelIndex, double[] targetPinVolts)
        {
            if (targetPinVolts == null || targetPinVolts.Length == 0) return targetPinVolts;
            DacChannelCal dac = FindDac(dacChannelIndex);
            if (dac == null || dac.IsIdentity) return targetPinVolts;
            var compensated = new double[targetPinVolts.Length];
            double invGain = 1.0 / dac.GainTrim;
            double off = dac.OffsetVolts;
            for (int i = 0; i < targetPinVolts.Length; i++)
            {
                compensated[i] = (targetPinVolts[i] - off) * invGain;
            }
            return compensated;
        }

        public void StampCaptureProvenance(IDictionary<string, object> sourceParams)
        {
            if (sourceParams == null) return;
            sourceParams["calibration_status"] = IsCalibrated ? "calibrated" : "uncalibrated_nominal";
            sourceParams["calibration_source"] = SourceKind.ToString();
            sourceParams["calibration_badge"] = ProvenanceBadge;
            sourceParams["calibration_summary"] = ProvenanceSummary;
            sourceParams["effective_vref_v"] = Math.Round(EffectiveVrefVolts, 6);
            if (MeasuredVrefVolts > 0.0)
                sourceParams["measured_vref_v"] = Math.Round(MeasuredVrefVolts, 6);
        }
    }

    /// <summary>
    /// Portable, FNV-1a-64 integrity-checked <c>.enfcal</c> JSON calibration certificate serializer.
    /// Uses Core's zero-dependency <see cref="Json"/> serializer so certificates work identically on
    /// .NET Framework 4.7.2 and .NET 10.
    /// </summary>
    public static class EnfCalFile
    {
        public const string FormatSchema = "enf.cal/v1";

        public static string Serialize(CalTable table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            table.EnsureDefaultChannels();
            table.Validate();

            string stampUtc = string.IsNullOrWhiteSpace(table.CalibratedUtc)
                ? DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
                : table.CalibratedUtc;

            var adcList = new List<object>();
            for (int i = 0; i < table.AdcChannels.Count; i++)
            {
                AdcChannelCal c = table.AdcChannels[i];
                if (c == null) continue;
                adcList.Add(new Dictionary<string, object>
                {
                    ["channel_id"] = c.ChannelId ?? "CH1",
                    ["gain_trim"] = c.GainTrim,
                    ["offset_v"] = c.OffsetVolts,
                    ["probe_trim"] = c.ProbeTrim
                });
            }

            var dacList = new List<object>();
            for (int i = 0; i < table.DacChannels.Count; i++)
            {
                DacChannelCal d = table.DacChannels[i];
                if (d == null) continue;
                dacList.Add(new Dictionary<string, object>
                {
                    ["channel_index"] = d.ChannelIndex,
                    ["pin_name"] = d.PinName ?? (d.ChannelIndex == 1 ? "PA5" : "PA4"),
                    ["gain_trim"] = d.GainTrim,
                    ["offset_v"] = d.OffsetVolts
                });
            }

            string hashHex = ComputeCanonicalHashHex(table, stampUtc);
            var root = new Dictionary<string, object>
            {
                ["schema"] = FormatSchema,
                ["board_model"] = table.BoardModel ?? "",
                ["firmware_version"] = table.FirmwareVersion ?? "",
                ["calibrated_utc"] = stampUtc,
                ["source_kind"] = table.SourceKind.ToString(),
                ["nominal_vref_v"] = table.NominalVrefVolts,
                ["measured_vref_v"] = table.MeasuredVrefVolts,
                ["use_measured_vref"] = table.UseMeasuredVref,
                ["notes"] = table.Notes ?? "",
                ["adc_channels"] = adcList,
                ["dac_channels"] = dacList,
                ["integrity_fnv1a64"] = hashHex
            };
            return Json.Write(root);
        }

        public static CalTable Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidDataException("Empty .enfcal calibration certificate.");

            object parsedRoot;
            try
            {
                parsedRoot = Json.Read(json);
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("Malformed .enfcal calibration JSON: " + ex.Message, ex);
            }
            var d = parsedRoot as IDictionary<string, object>;
            if (d == null)
                throw new InvalidDataException("Invalid .enfcal calibration certificate root object.");

            string schema = Dicts.AsString(d, "schema", "");
            if (!string.Equals(schema, FormatSchema, StringComparison.Ordinal))
                throw new InvalidDataException("Unsupported .enfcal schema '" + schema + "' (expected '" + FormatSchema + "').");

            var table = new CalTable
            {
                Schema = FormatSchema,
                BoardModel = Dicts.AsString(d, "board_model", "STM32H743IIT6"),
                FirmwareVersion = Dicts.AsString(d, "firmware_version", ""),
                CalibratedUtc = Dicts.AsString(d, "calibrated_utc", ""),
                NominalVrefVolts = Dicts.AsDouble(d, "nominal_vref_v", CalTable.DefaultNominalVrefVolts),
                MeasuredVrefVolts = Dicts.AsDouble(d, "measured_vref_v", 0.0),
                UseMeasuredVref = Dicts.AsBool(d, "use_measured_vref", false),
                Notes = Dicts.AsString(d, "notes", "")
            };

            string srcRaw = Dicts.AsString(d, "source_kind", "LoadedCertificate");
            CalibrationSourceKind parsedKind;
            if (Enum.TryParse(srcRaw, true, out parsedKind))
                table.SourceKind = parsedKind == CalibrationSourceKind.NominalUncalibrated
                    ? CalibrationSourceKind.LoadedCertificate : parsedKind;
            else
                table.SourceKind = CalibrationSourceKind.LoadedCertificate;

            object adcObj = Dicts.Get(d, "adc_channels");
            var adcSeq = adcObj as System.Collections.IEnumerable;
            if (adcSeq != null && !(adcObj is string))
            {
                foreach (object item in adcSeq)
                {
                    var row = item as IDictionary<string, object>;
                    if (row == null) continue;
                    table.AdcChannels.Add(new AdcChannelCal
                    {
                        ChannelId = Dicts.AsString(row, "channel_id", "CH1"),
                        GainTrim = Dicts.AsDouble(row, "gain_trim", 1.0),
                        OffsetVolts = Dicts.AsDouble(row, "offset_v", 0.0),
                        ProbeTrim = Dicts.AsDouble(row, "probe_trim", 1.0)
                    });
                }
            }

            object dacObj = Dicts.Get(d, "dac_channels");
            var dacSeq = dacObj as System.Collections.IEnumerable;
            if (dacSeq != null && !(dacObj is string))
            {
                foreach (object item in dacSeq)
                {
                    var row = item as IDictionary<string, object>;
                    if (row == null) continue;
                    table.DacChannels.Add(new DacChannelCal
                    {
                        ChannelIndex = Dicts.AsInt(row, "channel_index", 0),
                        PinName = Dicts.AsString(row, "pin_name", "PA4"),
                        GainTrim = Dicts.AsDouble(row, "gain_trim", 1.0),
                        OffsetVolts = Dicts.AsDouble(row, "offset_v", 0.0)
                    });
                }
            }

            table.EnsureDefaultChannels();
            table.Validate();

            string expectedHash = Dicts.AsString(d, "integrity_fnv1a64", "");
            if (!string.IsNullOrEmpty(expectedHash))
            {
                string actualHash = ComputeCanonicalHashHex(table, table.CalibratedUtc);
                if (!string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Calibration certificate integrity check failed (FNV-1a-64 mismatch: expected " + expectedHash + ", computed " + actualHash + ").");
            }

            table.SourceKind = CalibrationSourceKind.LoadedCertificate;
            return table;
        }

        public static void Save(string path, CalTable table)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Calibration file path is required.", nameof(path));
            string full = Path.GetFullPath(path);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(full, Serialize(table), new UTF8Encoding(false));
        }

        public static CalTable Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Calibration file path is required.", nameof(path));
            return Deserialize(File.ReadAllText(path, Encoding.UTF8));
        }

        public static string ComputeCanonicalHashHex(CalTable table, string stampUtc)
        {
            var sb = new StringBuilder(512);
            sb.Append(FormatSchema).Append('|');
            sb.Append(table.BoardModel ?? "").Append('|');
            sb.Append(stampUtc ?? "").Append('|');
            sb.Append(table.NominalVrefVolts.ToString("G12", CultureInfo.InvariantCulture)).Append('|');
            sb.Append(table.MeasuredVrefVolts.ToString("G12", CultureInfo.InvariantCulture)).Append('|');
            sb.Append(table.UseMeasuredVref ? '1' : '0').Append('|');
            if (table.AdcChannels != null)
            {
                for (int i = 0; i < table.AdcChannels.Count; i++)
                {
                    AdcChannelCal c = table.AdcChannels[i];
                    if (c == null) continue;
                    sb.Append(c.ChannelId).Append(':')
                      .Append(c.GainTrim.ToString("G12", CultureInfo.InvariantCulture)).Append(':')
                      .Append(c.OffsetVolts.ToString("G12", CultureInfo.InvariantCulture)).Append(':')
                      .Append(c.ProbeTrim.ToString("G12", CultureInfo.InvariantCulture)).Append(';');
                }
            }
            sb.Append('|');
            if (table.DacChannels != null)
            {
                for (int i = 0; i < table.DacChannels.Count; i++)
                {
                    DacChannelCal d = table.DacChannels[i];
                    if (d == null) continue;
                    sb.Append(d.ChannelIndex.ToString(CultureInfo.InvariantCulture)).Append(':')
                      .Append(d.GainTrim.ToString("G12", CultureInfo.InvariantCulture)).Append(':')
                      .Append(d.OffsetVolts.ToString("G12", CultureInfo.InvariantCulture)).Append(';');
                }
            }
            byte[] utf8 = Encoding.UTF8.GetBytes(sb.ToString());
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < utf8.Length; i++)
            {
                hash ^= utf8[i];
                hash *= 1099511628211UL;
            }
            return hash.ToString("X16", CultureInfo.InvariantCulture);
        }
    }
}
