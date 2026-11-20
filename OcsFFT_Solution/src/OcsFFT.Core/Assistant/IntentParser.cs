// =====================================================================
// ENF OcsFFT — Core / Assistant / IntentParser.cs
// ---------------------------------------------------------------------
// LX-21.2: Deterministic bilingual (Persian + English) regex command
// intent parser with zero NLP/LLM dependency.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Enf.OcsFFT.Core.Assistant
{
    public enum IntentKind
    {
        Unknown = 0,
        SetChannelVDiv = 1,
        SetTimeDivision = 2,
        SetSampleRate = 3,
        SetTriggerLevel = 4,
        SetTriggerEdge = 5,
        SetCoupling = 6,
        StartRun = 7,
        StopRun = 8,
        AutoSet = 9,
        Measure = 10,
        OpenLab = 11
    }

    public sealed class Intent
    {
        public IntentKind Kind = IntentKind.Unknown;
        public Dictionary<string, object> Params = new Dictionary<string, object>(StringComparer.Ordinal);
        public double Confidence;
        public string RawText = "";
    }

    public static class IntentParser
    {
        private static readonly Regex RxCh = new Regex(@"(?:ch(?:annel)?|کانال)\s*([1-4])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxNumUnit = new Regex(@"([-+]?\d+(?:\.\d+)?)\s*(mv|v|kv|ms|us|µs|ns|s|khz|mhz|hz|ks/s|ms/s|s/s)?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static Intent Parse(string text)
        {
            var intent = new Intent { RawText = text ?? "" };
            if (string.IsNullOrWhiteSpace(text)) return intent;
            string t = text.Trim();
            string lower = t.ToLowerInvariant();

            // 1. Simple action verbs
            if (Regex.IsMatch(lower, @"\b(stop|halt|pause)\b") || t.Contains("توقف") || t.Contains("استاپ") || t.Contains("نگه دار"))
            {
                intent.Kind = IntentKind.StopRun;
                intent.Confidence = 1.0;
                return intent;
            }
            if (Regex.IsMatch(lower, @"\b(run|start|go)\b") || t.Contains("شروع") || t.Contains("اجرا"))
            {
                if (!lower.Contains("lab") && !t.Contains("آزمایشگاه"))
                {
                    intent.Kind = IntentKind.StartRun;
                    intent.Confidence = 1.0;
                    return intent;
                }
            }
            if (Regex.IsMatch(lower, @"\bauto\s*set\b|\bautoscale\b") || t.Contains("اتوست") || t.Contains("خودکار"))
            {
                intent.Kind = IntentKind.AutoSet;
                intent.Confidence = 1.0;
                return intent;
            }

            // 2. Open Lab
            if (lower.Contains("open") && lower.Contains("lab") || t.Contains("باز کن") && (t.Contains("آزمایشگاه") || t.Contains("لب")))
            {
                intent.Kind = IntentKind.OpenLab;
                intent.Confidence = 0.95;
                if (lower.Contains("rf")) intent.Params["name"] = "RF";
                else if (lower.Contains("current") || t.Contains("جریان")) intent.Params["name"] = "Current";
                else if (lower.Contains("audio") || t.Contains("صوت")) intent.Params["name"] = "Audio";
                else if (lower.Contains("filter") || t.Contains("فیلتر")) intent.Params["name"] = "Filter";
                else if (lower.Contains("robot") || t.Contains("ربات")) intent.Params["name"] = "Robotics";
                else intent.Params["name"] = "General";
                return intent;
            }

            // 3. Measure metric
            if (lower.Contains("measure") || lower.Contains("freq") || lower.Contains("rms") || lower.Contains("vpp")
                || t.Contains("اندازه") || t.Contains("فرکانس") || t.Contains("بده"))
            {
                if (!lower.Contains("sample") && !t.Contains("نمونه"))
                {
                    intent.Kind = IntentKind.Measure;
                    intent.Confidence = 0.95;
                    int ch = ExtractChannel(t);
                    if (ch > 0) intent.Params["ch"] = ch;
                    if (lower.Contains("freq") || t.Contains("فرکانس")) intent.Params["metric"] = "frequency";
                    else if (lower.Contains("rms")) intent.Params["metric"] = "rms";
                    else if (lower.Contains("vpp") || lower.Contains("peak")) intent.Params["metric"] = "vpp";
                    else if (lower.Contains("dc") || lower.Contains("mean")) intent.Params["metric"] = "mean";
                    else intent.Params["metric"] = "summary";
                    return intent;
                }
            }

            // 4. Channel V/div
            if (lower.Contains("v/div") || lower.Contains("vdiv") || t.Contains("ولت‌دیو") || t.Contains("ولت دیو"))
            {
                double val;
                if (TryExtractScaledNumber(t, "v", out val) && val > 0.0)
                {
                    intent.Kind = IntentKind.SetChannelVDiv;
                    intent.Params["ch"] = Math.Max(1, ExtractChannel(t));
                    intent.Params["value"] = val;
                    intent.Confidence = 1.0;
                    return intent;
                }
            }

            // 5. Time/div
            if (lower.Contains("t/div") || lower.Contains("timebase") || lower.Contains("time/div")
                || t.Contains("زمان‌دیو") || t.Contains("زمان دیو"))
            {
                double val;
                if (TryExtractScaledNumber(t, "s", out val) && val > 0.0)
                {
                    intent.Kind = IntentKind.SetTimeDivision;
                    intent.Params["value"] = val;
                    intent.Confidence = 1.0;
                    return intent;
                }
            }

            // 6. Sample rate
            if (lower.Contains("sample rate") || lower.Contains("samplerate") || lower.Contains("fs")
                || t.Contains("نرخ نمونه"))
            {
                double val;
                if (TryExtractScaledNumber(t, "hz", out val) && val > 0.0)
                {
                    intent.Kind = IntentKind.SetSampleRate;
                    intent.Params["value"] = val;
                    intent.Confidence = 1.0;
                    return intent;
                }
            }

            // 7. Coupling
            if (lower.Contains("coupling") || t.Contains("کوپلینگ"))
            {
                intent.Kind = IntentKind.SetCoupling;
                intent.Params["ch"] = Math.Max(1, ExtractChannel(t));
                intent.Params["coupling"] = Regex.IsMatch(lower, @"\bac\b") ? "AC"
                    : (Regex.IsMatch(lower, @"\bgnd\b") ? "GND" : "DC");
                intent.Confidence = 0.95;
                return intent;
            }

            // 8. Trigger edge / level
            if (lower.Contains("trig") || t.Contains("تریگر"))
            {
                if (lower.Contains("rising") || lower.Contains("falling") || t.Contains("بالارونده") || t.Contains("پایین"))
                {
                    intent.Kind = IntentKind.SetTriggerEdge;
                    intent.Params["edge"] = (lower.Contains("falling") || t.Contains("پایین")) ? "Falling" : "Rising";
                    intent.Confidence = 0.95;
                    return intent;
                }
                double val;
                if (TryExtractScaledNumber(t, "v", out val))
                {
                    intent.Kind = IntentKind.SetTriggerLevel;
                    intent.Params["ch"] = Math.Max(1, ExtractChannel(t));
                    intent.Params["value"] = val;
                    intent.Confidence = 0.95;
                    return intent;
                }
            }

            return intent;
        }

        private static int ExtractChannel(string text)
        {
            Match m = RxCh.Match(text);
            int ch;
            if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out ch))
                return ch;
            return 0;
        }

        private static bool TryExtractScaledNumber(string text, string family, out double value)
        {
            value = 0.0;
            // Remove channel tokens like CH1 so "1" isn't confused with value
            string cleaned = RxCh.Replace(text, " ");
            Match m = RxNumUnit.Match(cleaned);
            if (!m.Success) return false;
            double num;
            if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out num)) return false;
            string unit = m.Groups[2].Value.ToLowerInvariant();
            double mul = 1.0;
            if (family == "v")
            {
                if (unit == "mv") mul = 1e-3;
                else if (unit == "kv") mul = 1e3;
            }
            else if (family == "s")
            {
                if (unit == "ms") mul = 1e-3;
                else if (unit == "us" || unit == "µs") mul = 1e-6;
                else if (unit == "ns") mul = 1e-9;
            }
            else if (family == "hz")
            {
                if (unit == "khz" || unit == "ks/s") mul = 1e3;
                else if (unit == "mhz" || unit == "ms/s") mul = 1e6;
            }
            value = num * mul;
            return true;
        }
    }
}
