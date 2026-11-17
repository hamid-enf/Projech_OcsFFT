// =====================================================================
// ENF OcsFFT — Core / Assistant / RuleEngine.cs
// ---------------------------------------------------------------------
// LX-21.1: Deterministic, offline Lab Guide rule engine (>= 30 rules)
// inspecting ScopeState, FeatureSet, Health Quality, and Link utilization.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Health;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Assistant
{
    public enum RuleSeverity
    {
        Info = 0,
        Warning = 1,
        Error = 2
    }

    public enum AssistantLanguage
    {
        English = 0,
        Persian = 1
    }

    public sealed class ScopeChannelState
    {
        public int ChannelNumber = 1;
        public bool Enabled = true;
        public ChannelCoupling Coupling = ChannelCoupling.DC;
        public double ProbeAttenuation = 1.0;
        public double VDiv = 0.5;
        public double OffsetVolts;
        public bool BwLimit20MHz;
        public bool Inverted;
        public string Unit = "V";
        public double ClippedFraction;
        public double ShuntPowerWatts;
        public double ShuntRatedWatts = 0.5;
        public bool WantsDcMeasurement;
    }

    public sealed class ScopeState
    {
        public ScopeChannelState[] Channels = new ScopeChannelState[0];
        public double SampleRateHz = 100000.0;
        public double TimeDivSeconds = 0.001;
        public int CaptureSampleCount = 4096;
        public bool IsRunning;
        public double LinkUtilizationFraction;
        public double TriggerLevelVolts;
        public int TriggerChannel = 1;
        public long StreamGapCount;
        public double SnrDb = double.NaN;
        public VerdictStatus LastVerdict = VerdictStatus.Unknown;
        public List<string> LastQualityFlags = new List<string>();
        public FeatureSet LastFeatures;
        public bool HasExternalShuntModule;
        public bool HasExternalBuffer;
        public double RequestedDacAmps;
        public double RequestedRfHz;
        public bool HasVnaFileLoaded;
        public bool IsBatteryLab;
        public double BatteryVolts;
        public bool HasDividerAndFuse;
        public string ActiveLabName = "";
        public int FftSize = 1024;
        public bool FftWindowIsRect;
    }

    public sealed class LabRule
    {
        public string Id;
        public string Description;
        public RuleSeverity Severity;
        public Func<ScopeState, bool> Condition;
        public Func<ScopeState, string> MessageBuilder;
        public Func<ScopeState, string> MessageFaBuilder;
        public string[] Suggestions = new string[0];
    }

    public sealed class RuleResult
    {
        public string RuleId;
        public RuleSeverity Severity;
        public string Message;
        public string[] Suggestions = new string[0];
    }

    public static class RuleEngine
    {
        private static readonly List<LabRule> _rules = BuildRules();

        public static IReadOnlyList<LabRule> AllRules { get { return _rules; } }

        public static RuleResult[] Evaluate(ScopeState state)
        {
            return Evaluate(state, AssistantLanguage.English);
        }

        public static RuleResult[] Evaluate(ScopeState state, AssistantLanguage language)
        {
            if (state == null) throw new ArgumentNullException("state");
            var hits = new List<RuleResult>();
            for (int i = 0; i < _rules.Count; i++)
            {
                LabRule r = _rules[i];
                if (r.Condition(state))
                {
                    string msg = (language == AssistantLanguage.Persian && r.MessageFaBuilder != null)
                        ? r.MessageFaBuilder(state)
                        : r.MessageBuilder(state);
                    hits.Add(new RuleResult
                    {
                        RuleId = r.Id,
                        Severity = r.Severity,
                        Message = msg,
                        Suggestions = r.Suggestions
                    });
                }
            }
            return hits.ToArray();
        }

        private static List<LabRule> BuildRules()
        {
            var list = new List<LabRule>(34);

            // R01: ADC clipping
            list.Add(new LabRule
            {
                Id = "R01",
                Description = "Channel ADC clipping > 0.5%",
                Severity = RuleSeverity.Error,
                Condition = s => AnyCh(s, c => c.Enabled && c.ClippedFraction > 0.005),
                MessageBuilder = s => "ADC clipping detected (>0.5%) on active channel.",
                MessageFaBuilder = s => "کلیپ شدن ورودی ADC روی کانال فعال.",
                Suggestions = new[] { "Increase V/div", "Enable 10x probe or external attenuator" }
            });
            // R02: Nyquist / 10x oversampling guard
            list.Add(new LabRule
            {
                Id = "R02",
                Description = "Sample rate < 10x dominant frequency",
                Severity = RuleSeverity.Warning,
                Condition = s => s.LastFeatures != null
                    && !double.IsNaN(s.LastFeatures.GetValueOrNaN("dominant_freq"))
                    && s.LastFeatures.GetValueOrNaN("dominant_freq") > 0.0
                    && s.SampleRateHz < 10.0 * s.LastFeatures.GetValueOrNaN("dominant_freq"),
                MessageBuilder = s => "Sample rate < 10x dominant frequency.",
                MessageFaBuilder = s => "نرخ نمونه کمتر از ۱۰ برابر فرکانس غالب است.",
                Suggestions = new[] { "Increase SampleRateHz to >= 10 * f_dom" }
            });
            // R03: AC coupling + DC measurement
            list.Add(new LabRule
            {
                Id = "R03",
                Description = "AC coupling while measuring DC",
                Severity = RuleSeverity.Warning,
                Condition = s => AnyCh(s, c => c.Enabled && c.Coupling == ChannelCoupling.AC && c.WantsDcMeasurement),
                MessageBuilder = s => "AC coupling blocks DC component during DC measurement.",
                MessageFaBuilder = s => "کوپلینگ AC مولفه‌ی DC را حذف می‌کند.",
                Suggestions = new[] { "Switch channel coupling to DC" }
            });
            // R04: Link utilization > 90%
            list.Add(new LabRule
            {
                Id = "R04",
                Description = "100 Mbit USB/Ethernet link near saturation",
                Severity = RuleSeverity.Error,
                Condition = s => s.LinkUtilizationFraction > 0.90,
                MessageBuilder = s => "Link utilization exceeds 90%.",
                MessageFaBuilder = s => "اشباع لینک ارتباطی بالای ۹۰٪.",
                Suggestions = new[] { "Reduce active channel count or lower sample rate" }
            });
            // R05: Low SNR => Unknown
            list.Add(new LabRule
            {
                Id = "R05",
                Description = "Low SNR forces Unknown verdict",
                Severity = RuleSeverity.Warning,
                Condition = s => s.LastVerdict == VerdictStatus.Unknown
                    && ((!double.IsNaN(s.SnrDb) && s.SnrDb < 10.0) || s.LastQualityFlags.Exists(f => f.Contains("low-snr"))),
                MessageBuilder = s => "Low SNR (<10 dB) caused Unknown verdict.",
                MessageFaBuilder = s => "نسبت سیگنال به نویز پایین باعث وضعیت نامعلوم شد.",
                Suggestions = new[] { "Increase signal amplitude", "Enable averaging or narrow-band filter" }
            });
            // R06: Short window with AC coupling
            list.Add(new LabRule
            {
                Id = "R06",
                Description = "Short capture window under AC coupling",
                Severity = RuleSeverity.Info,
                Condition = s => AnyCh(s, c => c.Enabled && c.Coupling == ChannelCoupling.AC)
                    && s.SampleRateHz > 0.0 && (s.CaptureSampleCount / s.SampleRateHz) < 0.05,
                MessageBuilder = s => "Short capture window (<50 ms) with AC coupling may contain settling tail.",
                MessageFaBuilder = s => "پنجره کوتاه با کوپلینگ AC.",
                Suggestions = new[] { "Increase Time/div or capture length" }
            });
            // R07: 3-channel 2 MS/s bandwidth exceeded
            list.Add(new LabRule
            {
                Id = "R07",
                Description = "3+ channels at >= 2 MS/s exceeds host link",
                Severity = RuleSeverity.Error,
                Condition = s => EnabledCount(s) >= 3 && s.SampleRateHz >= 2000000.0,
                MessageBuilder = s => "3+ channels at 2 MS/s exceeds hardware link ceiling.",
                MessageFaBuilder = s => "ترافیک ۳ کانال در ۲ MS/s از سقف لینک بیشتر است.",
                Suggestions = new[] { "Reduce sample rate to <= 1.9 MS/s or disable 3rd channel" }
            });
            // R08: Stream discontinuity / gaps
            list.Add(new LabRule
            {
                Id = "R08",
                Description = "Stream discontinuity / lost samples",
                Severity = RuleSeverity.Error,
                Condition = s => s.StreamGapCount > 0,
                MessageBuilder = s => "Stream gap detected — phase/verdict results are marked Unknown.",
                MessageFaBuilder = s => "افتاده استریم شناسایی شد.",
                Suggestions = new[] { "Lower sample rate", "Close heavy background apps" }
            });
            // R09: Trigger level off visible graticule (±4 div)
            list.Add(new LabRule
            {
                Id = "R09",
                Description = "Trigger level outside ±4 div visible range",
                Severity = RuleSeverity.Warning,
                Condition = s =>
                {
                    ScopeChannelState ch = FindCh(s, s.TriggerChannel);
                    return ch != null && ch.VDiv > 0.0 && Math.Abs(s.TriggerLevelVolts - ch.OffsetVolts) > 4.0 * ch.VDiv;
                },
                MessageBuilder = s => "Trigger level sits outside ±4 div screen.",
                MessageFaBuilder = s => "سطح تریگر بیرون از کادر عمودی صفحه است.",
                Suggestions = new[] { "Adjust trigger level or channel offset" }
            });
            // R10: Current mode without shunt module (D5)
            list.Add(new LabRule
            {
                Id = "R10",
                Description = "Current unit active without calibrated physical shunt module",
                Severity = RuleSeverity.Info,
                Condition = s => AnyCh(s, c => c.Enabled && string.Equals(c.Unit, "A", StringComparison.Ordinal)) && !s.HasExternalShuntModule,
                MessageBuilder = s => "Current (A) mode without physical shunt hardware uses synthetic/offline calibration.",
                MessageFaBuilder = s => "حالت جریان بدون ماژول شانت فیزیکی.",
                Suggestions = new[] { "Verify external shunt + op-amp scale & offset" }
            });
            // R11: Shunt power rating exceeded
            list.Add(new LabRule
            {
                Id = "R11",
                Description = "Shunt dissipation > rated wattage",
                Severity = RuleSeverity.Error,
                Condition = s => AnyCh(s, c => c.ShuntRatedWatts > 0.0 && c.ShuntPowerWatts > c.ShuntRatedWatts),
                MessageBuilder = s => "Shunt power exceeds rated wattage — risk of thermal drift or damage.",
                MessageFaBuilder = s => "توان شانت از حد مجاز فراتر رفت.",
                Suggestions = new[] { "Lower shunt resistance or current amplitude" }
            });
            // R12: DAC direct current > 5 mA without buffer
            list.Add(new LabRule
            {
                Id = "R12",
                Description = "DAC load current > 5 mA without external buffer",
                Severity = RuleSeverity.Error,
                Condition = s => s.RequestedDacAmps > 0.005 && !s.HasExternalBuffer,
                MessageBuilder = s => "Requested DAC current (>5 mA) requires external op-amp follower buffer.",
                MessageFaBuilder = s => "جریان DAC بیش از ۵ mA نیاز به بافر دارد.",
                Suggestions = new[] { "Add external unity-gain op-amp buffer" }
            });
            // R13: RF > 1 MHz on hardware without VNA file
            list.Add(new LabRule
            {
                Id = "R13",
                Description = "RF frequency > 1 MHz requested on board",
                Severity = RuleSeverity.Error,
                Condition = s => s.RequestedRfHz > 1000000.0 && !s.HasVnaFileLoaded,
                MessageBuilder = s => "On-board hardware is limited to ~1 MHz; import a Touchstone (.s2p) file for RF > 1 MHz.",
                MessageFaBuilder = s => "سقف برد ~۱ MHz است.",
                Suggestions = new[] { "Import Touchstone file or lower frequency <= 1 MHz" }
            });
            // R14: Battery Li-Ion > 3.3V without divider + fuse
            list.Add(new LabRule
            {
                Id = "R14",
                Description = "Battery > 3.3V without resistive divider and fuse",
                Severity = RuleSeverity.Error,
                Condition = s => s.IsBatteryLab && s.BatteryVolts > 3.3 && !s.HasDividerAndFuse,
                MessageBuilder = s => "Battery voltage > 3.3V requires an external resistive divider + inline fuse.",
                MessageFaBuilder = s => "باتری بالای ۳٫۳V نیازمند مقسم و فیوز است.",
                Suggestions = new[] { "Insert resistive divider and fuse before connecting" }
            });
            // R15: Rectangular FFT window on non-coherent signal
            list.Add(new LabRule
            {
                Id = "R15",
                Description = "Rectangular FFT window increases spectral leakage",
                Severity = RuleSeverity.Info,
                Condition = s => s.FftWindowIsRect && s.LastFeatures != null && s.LastFeatures.GetValueOrNaN("spectral_flatness") > 0.01,
                MessageBuilder = s => "Rectangular window may cause spectral leakage on non-periodic tones.",
                MessageFaBuilder = s => "پنجره مستطیلی نشت طیفی ایجاد می‌کند.",
                Suggestions = new[] { "Switch FFT window to Hann or Blackman-Harris" }
            });
            // R16..R32: Additional engineering & acquisition hygiene rules
            AddSimpleRule(list, "R16", "Zero enabled channels", RuleSeverity.Warning,
                s => EnabledCount(s) == 0, "No analog channel is enabled.", "هیچ کانالی فعال نیست.", "Enable CH1 or CH2");
            AddSimpleRule(list, "R17", "Inverted trace reminder", RuleSeverity.Info,
                s => AnyCh(s, c => c.Enabled && c.Inverted), "Trace inversion is ON for an active channel.", "وارون‌سازی سیگنال روشن است.", "Disable Invert if unexpected polarity");
            AddSimpleRule(list, "R18", "20 MHz BW limit active", RuleSeverity.Info,
                s => AnyCh(s, c => c.Enabled && c.BwLimit20MHz), "20 MHz bandwidth filter active.", "فیلتر پهنای باند ۲۰ MHz فعال است.", "Turn off BW Limit for wideband edges");
            AddSimpleRule(list, "R19", "10x probe scale check", RuleSeverity.Info,
                s => AnyCh(s, c => c.Enabled && Math.Abs(c.ProbeAttenuation - 10.0) < 0.1 && c.VDiv < 0.05), "Very small V/div with 10x probe increases noise floor.", "حساسیت زیاد با پروب 10x.", "Use 1x probe for < 50 mV/div");
            AddSimpleRule(list, "R20", "Small FFT size (<256)", RuleSeverity.Warning,
                s => s.FftSize > 0 && s.FftSize < 256, "Small FFT size limits frequency resolution.", "رزولوشن FFT با N<256 پایین است.", "Increase FFT length to >= 1024");
            AddSimpleRule(list, "R21", "Sample count < 64", RuleSeverity.Warning,
                s => s.CaptureSampleCount > 0 && s.CaptureSampleCount < 64, "Capture has < 64 samples — statistical features unstable.", "تعداد نمونه کم است.", "Increase capture depth");
            AddSimpleRule(list, "R22", "Zero sample rate", RuleSeverity.Error,
                s => s.SampleRateHz <= 0.0, "Sample rate must be positive.", "نرخ نمونه‌برداری باید مثبت باشد.", "Set valid SampleRateHz");
            AddSimpleRule(list, "R23", "Zero Time/div", RuleSeverity.Error,
                s => s.TimeDivSeconds <= 0.0, "Time/div must be positive.", "پایه زمانی باید مثبت باشد.", "Set valid Time/div");
            AddSimpleRule(list, "R24", "High crest factor impulsive signal", RuleSeverity.Info,
                s => s.LastFeatures != null && s.LastFeatures.GetValueOrNaN("crest") > 6.0, "High crest factor (>6) indicates impulsive spikes.", "ضریب اوج بالا نشانه پالس‌های تیز است.", "Check peak-detect or trigger holdoff");
            AddSimpleRule(list, "R25", "DC offset > 2x V/div", RuleSeverity.Info,
                s => AnyCh(s, c => c.Enabled && c.VDiv > 0.0 && Math.Abs(c.OffsetVolts) > 2.0 * c.VDiv && c.Coupling == ChannelCoupling.DC), "Large DC offset pushes trace near screen edge.", "افست بزرگ ممکن است شکل‌موج را به حاشیه ببرد.", "Use AC coupling to inspect small ripple");
            AddSimpleRule(list, "R26", "High ZCR broadband noise", RuleSeverity.Info,
                s => s.LastFeatures != null && s.SampleRateHz > 0.0 && s.LastFeatures.GetValueOrNaN("zcr") > 0.4 * s.SampleRateHz, "Very high zero-crossing rate indicates broadband noise.", "نرخ عبور از صفر بالا نشانه نویز پهن‌باند است.", "Enable averaging or low-pass filter");
            AddSimpleRule(list, "R27", "High spectral flatness", RuleSeverity.Info,
                s => s.LastFeatures != null && s.LastFeatures.GetValueOrNaN("spectral_flatness") > 0.7, "Spectrum is nearly flat (noise-like signal).", "طیف بسیار مسطح و شبیه نویز سفید است.", "Verify DUT excitation and probe ground");
            AddSimpleRule(list, "R28", "Non-finite samples skipped", RuleSeverity.Warning,
                s => s.LastFeatures != null && s.LastFeatures.NonFiniteSkipped > 0, "Non-finite samples were skipped during feature extraction.", "نمونه‌های NaN/Inf حذف شدند.", "Inspect capture integrity");
            AddSimpleRule(list, "R29", "Paused while expecting live metrics", RuleSeverity.Info,
                s => !s.IsRunning && s.CaptureSampleCount == 0, "Acquisition stopped with empty buffer.", "نمونه‌برداری متوقف و بافر خالی است.", "Press Run or Single to acquire");
            AddSimpleRule(list, "R30", "Negative trigger channel index", RuleSeverity.Error,
                s => s.TriggerChannel < 1, "Trigger channel index must be >= 1.", "شماره کانال تریگر نامعتبر است.", "Select CH1 or CH2");
            AddSimpleRule(list, "R31", "Health verdict Suspect", RuleSeverity.Warning,
                s => s.LastVerdict == VerdictStatus.Suspect, "Component health verdict is Suspect — inspect Evidence table.", "وضعیت قطعه مشکوک است.", "Repeat capture under steady thermal conditions");
            AddSimpleRule(list, "R32", "Health verdict Fail", RuleSeverity.Error,
                s => s.LastVerdict == VerdictStatus.Fail, "Component health verdict is Fail — outside golden baseline bounds.", "قطعه خارج از محدوده مرجع است.", "Inspect top Evidence features and wiring");

            return list;
        }

        private static void AddSimpleRule(List<LabRule> list, string id, string desc, RuleSeverity sev,
            Func<ScopeState, bool> cond, string msgEn, string msgFa, params string[] sug)
        {
            list.Add(new LabRule
            {
                Id = id,
                Description = desc,
                Severity = sev,
                Condition = cond,
                MessageBuilder = s => msgEn,
                MessageFaBuilder = s => msgFa,
                Suggestions = sug
            });
        }

        private static bool AnyCh(ScopeState s, Func<ScopeChannelState, bool> pred)
        {
            if (s.Channels == null) return false;
            for (int i = 0; i < s.Channels.Length; i++)
                if (s.Channels[i] != null && pred(s.Channels[i])) return true;
            return false;
        }

        private static int EnabledCount(ScopeState s)
        {
            if (s.Channels == null) return 0;
            int count = 0;
            for (int i = 0; i < s.Channels.Length; i++)
                if (s.Channels[i] != null && s.Channels[i].Enabled) count++;
            return count;
        }

        private static ScopeChannelState FindCh(ScopeState s, int ch1Based)
        {
            if (s.Channels == null) return null;
            for (int i = 0; i < s.Channels.Length; i++)
                if (s.Channels[i] != null && s.Channels[i].ChannelNumber == ch1Based) return s.Channels[i];
            return null;
        }
    }
}
