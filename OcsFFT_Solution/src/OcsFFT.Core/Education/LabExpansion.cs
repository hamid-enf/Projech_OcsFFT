// =====================================================================
// ENF OcsFFT — Core / Education / LabExpansion.cs
// ---------------------------------------------------------------------
// LX-04 + LX-07: Extends the existing Education framework (LabTemplate,
// LabReport, DeviceCapabilities, SignalRecipe) with:
//   * LabCapabilityRequirement + LabGating (honest hardware locking —
//     never faked when silicon/external module is absent);
//   * LabSafetyProfile + SafetyConsentRecord (LX-07 shared safety gate);
//   * WiringCard (deterministic SVG connection diagram generator);
//   * LabReportExtras (attaches LX-03 Verdict + LX-02 Features + warnings);
//   * EducationalRecipes (sampling/aliasing, filter step, impedance, DCIR).
//
// HONEST SCOPE:
//   * Capability gating enforces physical board limits (3.3 V single-ended
//     ADC, <= 2 MS/s, optional external current-shunt module).
//   * WiringCard produces a schematic connection guide, not a PCB netlist.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Health;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Education
{
    public sealed class LabCapabilityRequirement
    {
        public int MinAdcChannels;
        public int MinDacChannels;
        public double MinSampleRateHz;
        public bool RequiresPwm;
        public bool RequiresCurrentModule;
        public List<string> RequiredLabs = new List<string>();
    }

    public static class LabGating
    {
        public static bool Check(
            LabCapabilityRequirement req,
            DeviceCapabilities dev,
            bool hasCurrentModule,
            ICollection<string> availableLabs,
            out string reason)
        {
            if (req == null)
            {
                reason = null;
                return true;
            }
            if (dev == null)
            {
                reason = "No acquisition device is connected or selected.";
                return false;
            }

            int adcCount = 0;
            if (dev.Channels != null)
            {
                for (int i = 0; i < dev.Channels.Count; i++)
                {
                    DeviceChannel ch = dev.Channels[i];
                    if (ch != null && !ch.Digital) adcCount++;
                }
            }

            if (req.MinAdcChannels > 0 && adcCount < req.MinAdcChannels)
            {
                reason = "Locked: requires " + req.MinAdcChannels
                    + " analog ADC channel(s); connected device offers " + adcCount + ".";
                return false;
            }
            if (req.MinDacChannels > 0 && dev.DacChannelCount < req.MinDacChannels)
            {
                reason = "Locked: requires " + req.MinDacChannels
                    + " DAC channel(s); connected device offers " + dev.DacChannelCount + ".";
                return false;
            }
            if (req.MinSampleRateHz > 0.0 && dev.MaxSampleRateHz > 0.0
                && dev.MaxSampleRateHz < req.MinSampleRateHz)
            {
                reason = "Locked: requires >= "
                    + req.MinSampleRateHz.ToString("0.###", CultureInfo.InvariantCulture)
                    + " Hz sample rate; device ceiling is "
                    + dev.MaxSampleRateHz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz.";
                return false;
            }
            if (req.RequiresPwm && (dev.PwmOutputs == null || dev.PwmOutputs.Count == 0))
            {
                reason = "Locked: requires a hardware PWM output; none reported by this device.";
                return false;
            }
            if (req.RequiresCurrentModule && !hasCurrentModule)
            {
                reason = "Locked: external shunt/amplifier current module is not configured (LX-01).";
                return false;
            }
            if (req.RequiredLabs != null && req.RequiredLabs.Count > 0)
            {
                for (int i = 0; i < req.RequiredLabs.Count; i++)
                {
                    string dep = req.RequiredLabs[i];
                    if (string.IsNullOrWhiteSpace(dep)) continue;
                    if (availableLabs == null || !availableLabs.Contains(dep))
                    {
                        reason = "Locked: prerequisite lab/module '" + dep + "' is not active.";
                        return false;
                    }
                }
            }

            reason = null;
            return true;
        }
    }

    public sealed class LabSafetyProfile
    {
        public double MaxInputVoltage = 3.3;
        public double MaxInputCurrentMa = 500.0;
        public List<string> MandatoryWarnings = new List<string>();
        public List<string> SafetyChecklist = new List<string>();
        public bool RequiresExplicitConsent = true;
        public double MaxDacOutputVpp = 2.81;
        public double MaxPwmDutyCycle = 1.0;

        public string Validate()
        {
            if (double.IsNaN(MaxInputVoltage) || MaxInputVoltage <= 0.0)
                return "MaxInputVoltage must be positive.";
            if (double.IsNaN(MaxInputCurrentMa) || MaxInputCurrentMa < 0.0)
                return "MaxInputCurrentMa must be non-negative.";
            if (double.IsNaN(MaxDacOutputVpp) || MaxDacOutputVpp < 0.0)
                return "MaxDacOutputVpp must be non-negative.";
            if (double.IsNaN(MaxPwmDutyCycle) || MaxPwmDutyCycle < 0.0 || MaxPwmDutyCycle > 1.0)
                return "MaxPwmDutyCycle must lie in [0, 1].";
            return null;
        }

        public bool IsConsentSatisfied(SafetyConsentRecord record, out string reason)
        {
            if (!RequiresExplicitConsent && (SafetyChecklist == null || SafetyChecklist.Count == 0))
            {
                reason = null;
                return true;
            }
            if (record == null || !record.Accepted)
            {
                reason = "Safety consent has not been confirmed for this lab.";
                return false;
            }
            if (SafetyChecklist != null && record.CheckedItems < SafetyChecklist.Count)
            {
                reason = "All " + SafetyChecklist.Count + " safety checklist item(s) must be confirmed.";
                return false;
            }
            reason = null;
            return true;
        }

        public static LabSafetyProfile BoardDirect3V3()
        {
            var p = new LabSafetyProfile { MaxInputVoltage = 3.3, MaxInputCurrentMa = 10.0 };
            p.MandatoryWarnings.Add("STM32H743 ADC inputs are single-ended 0..3.3 V only.");
            p.MandatoryWarnings.Add("Never connect mains, bipolar, or >3.3 V signals without an external divider/protection front-end.");
            p.SafetyChecklist.Add("Verified input amplitude stays strictly within 0..3.3 V at the ADC pin.");
            p.SafetyChecklist.Add("Verified common ground connection before enabling DAC/PWM outputs.");
            return p;
        }
    }

    public sealed class SafetyConsentRecord
    {
        public string LabId = "";
        public string OperatorName = "";
        public bool Accepted;
        public int CheckedItems;
        public DateTime TimestampUtc = DateTime.UtcNow;
    }

    public sealed class WiringNode
    {
        public string Id = "";
        public string Label = "";
        public double X;
        public double Y;
    }

    public sealed class WiringEdge
    {
        public string From = "";
        public string To = "";
        public string Label = "";
        public string Color = "#1f4e79";
    }

    public sealed class WiringCard
    {
        public string Title = "";
        public List<WiringNode> Nodes = new List<WiringNode>();
        public List<WiringEdge> Edges = new List<WiringEdge>();

        public string ToSvg()
        {
            var byId = new Dictionary<string, WiringNode>(StringComparer.Ordinal);
            double maxX = 420.0;
            double maxY = 180.0;
            for (int i = 0; i < Nodes.Count; i++)
            {
                WiringNode n = Nodes[i];
                if (n == null || string.IsNullOrEmpty(n.Id)) continue;
                byId[n.Id] = n;
                if (n.X + 100.0 > maxX) maxX = n.X + 100.0;
                if (n.Y + 60.0 > maxY) maxY = n.Y + 60.0;
            }

            var sb = new StringBuilder(1024);
            sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"")
              .Append(((int)Math.Ceiling(maxX)).ToString(CultureInfo.InvariantCulture))
              .Append("\" height=\"")
              .Append(((int)Math.Ceiling(maxY)).ToString(CultureInfo.InvariantCulture))
              .Append("\" viewBox=\"0 0 ")
              .Append(((int)Math.Ceiling(maxX)).ToString(CultureInfo.InvariantCulture)).Append(" ")
              .Append(((int)Math.Ceiling(maxY)).ToString(CultureInfo.InvariantCulture))
              .Append("\">\n");

            if (!string.IsNullOrEmpty(Title))
            {
                sb.Append("  <text x=\"12\" y=\"20\" font-family=\"Consolas,monospace\" font-size=\"13\" font-weight=\"bold\" fill=\"#1f4e79\">")
                  .Append(XmlEsc(Title)).Append("</text>\n");
            }

            for (int i = 0; i < Edges.Count; i++)
            {
                WiringEdge e = Edges[i];
                if (e == null) continue;
                WiringNode a, b;
                if (!byId.TryGetValue(e.From, out a) || !byId.TryGetValue(e.To, out b)) continue;
                string col = string.IsNullOrWhiteSpace(e.Color) ? "#1f4e79" : e.Color;
                sb.Append("  <line x1=\"").Append(a.X.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append("\" y1=\"").Append(a.Y.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append("\" x2=\"").Append(b.X.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append("\" y2=\"").Append(b.Y.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append("\" stroke=\"").Append(XmlEsc(col))
                  .Append("\" stroke-width=\"2\" />\n");
                if (!string.IsNullOrEmpty(e.Label))
                {
                    double mx = 0.5 * (a.X + b.X);
                    double my = 0.5 * (a.Y + b.Y) - 6.0;
                    sb.Append("  <text x=\"").Append(mx.ToString("0.#", CultureInfo.InvariantCulture))
                      .Append("\" y=\"").Append(my.ToString("0.#", CultureInfo.InvariantCulture))
                      .Append("\" text-anchor=\"middle\" font-family=\"Consolas,monospace\" font-size=\"11\" fill=\"#333\">")
                      .Append(XmlEsc(e.Label)).Append("</text>\n");
                }
            }

            for (int i = 0; i < Nodes.Count; i++)
            {
                WiringNode n = Nodes[i];
                if (n == null || string.IsNullOrEmpty(n.Id)) continue;
                sb.Append("  <circle cx=\"").Append(n.X.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append("\" cy=\"").Append(n.Y.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append("\" r=\"18\" fill=\"#f4f7fb\" stroke=\"#1f4e79\" stroke-width=\"2\" />\n");
                sb.Append("  <text x=\"").Append(n.X.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append("\" y=\"").Append((n.Y + 4.0).ToString("0.#", CultureInfo.InvariantCulture))
                  .Append("\" text-anchor=\"middle\" font-family=\"Consolas,monospace\" font-size=\"11\" fill=\"#111\">")
                  .Append(XmlEsc(string.IsNullOrEmpty(n.Label) ? n.Id : n.Label)).Append("</text>\n");
            }

            sb.Append("</svg>\n");
            return sb.ToString();
        }

        public static WiringCard ImpedanceLab()
        {
            var card = new WiringCard { Title = "2-Channel Impedance Sweep (R_ref + DUT)" };
            card.Nodes.Add(new WiringNode { Id = "DAC", Label = "DAC1", X = 50, Y = 80 });
            card.Nodes.Add(new WiringNode { Id = "CH1", Label = "CH1", X = 130, Y = 80 });
            card.Nodes.Add(new WiringNode { Id = "MID", Label = "CH2", X = 250, Y = 80 });
            card.Nodes.Add(new WiringNode { Id = "GND", Label = "GND", X = 370, Y = 80 });
            card.Edges.Add(new WiringEdge { From = "DAC", To = "CH1", Label = "Vin" });
            card.Edges.Add(new WiringEdge { From = "CH1", To = "MID", Label = "R_ref" });
            card.Edges.Add(new WiringEdge { From = "MID", To = "GND", Label = "DUT", Color = "#b71c1c" });
            return card;
        }

        public static WiringCard ShuntCurrentLab()
        {
            var card = new WiringCard { Title = "External Shunt + Amplifier (0..3.3 V ADC)" };
            card.Nodes.Add(new WiringNode { Id = "LOAD", Label = "DUT", X = 60, Y = 80 });
            card.Nodes.Add(new WiringNode { Id = "SHUNT", Label = "R_shunt", X = 180, Y = 80 });
            card.Nodes.Add(new WiringNode { Id = "AMP", Label = "CSA/Amp", X = 300, Y = 80 });
            card.Nodes.Add(new WiringNode { Id = "ADC", Label = "CH1", X = 410, Y = 80 });
            card.Edges.Add(new WiringEdge { From = "LOAD", To = "SHUNT", Label = "I_load" });
            card.Edges.Add(new WiringEdge { From = "SHUNT", To = "AMP", Label = "V_shunt" });
            card.Edges.Add(new WiringEdge { From = "AMP", To = "ADC", Label = "0..3.3V", Color = "#1b5e20" });
            return card;
        }

        private static string XmlEsc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '&': sb.Append("&amp;"); break;
                    case '<': sb.Append("&lt;"); break;
                    case '>': sb.Append("&gt;"); break;
                    case '"': sb.Append("&quot;"); break;
                    case '\'': sb.Append("&apos;"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }
    }

    public sealed class LabAssistantWarning
    {
        public string Code = "";
        public string Severity = "info"; // "info" | "warn" | "error"
        public string Message = "";
    }

    public sealed class LabReportExtras
    {
        public Verdict ComponentVerdict;
        public FeatureSet Features;
        public List<LabAssistantWarning> AssistantWarnings = new List<LabAssistantWarning>();
        public WiringCard Wiring;
        public string GateReason = "";
        public SafetyConsentRecord SafetyConsent;
    }

    public static class EducationalRecipes
    {
        public static SignalRecipe CreateSamplingAliasingDemo(double sampleRateHz = 20000.0)
        {
            return new SignalRecipe
            {
                Kind = SignalRecipeKind.Tones,
                SampleRateHz = sampleRateHz,
                Seed = 101,
                Tones = new List<ToneRecipe>
                {
                    new ToneRecipe { FrequencyHz = 1000.0, Amplitude = 1.0, PhaseDeg = 0.0, Shape = WaveShape.Sine }
                }
            };
        }

        public static SignalRecipe CreateFilterStepResponseDemo(double sampleRateHz = 100000.0)
        {
            return new SignalRecipe
            {
                Kind = SignalRecipeKind.Tones,
                SampleRateHz = sampleRateHz,
                Seed = 102,
                Tones = new List<ToneRecipe>
                {
                    new ToneRecipe { FrequencyHz = 500.0, Amplitude = 1.0, PhaseDeg = 0.0, Shape = WaveShape.Square }
                }
            };
        }

        public static SignalRecipe CreateImpedanceCapSweepDemo(double sampleRateHz = 500000.0)
        {
            return new SignalRecipe
            {
                Kind = SignalRecipeKind.Sweep,
                SampleRateHz = sampleRateHz,
                Seed = 103,
                SweepStartHz = 100.0,
                SweepEndHz = 100000.0,
                SweepPeriodSec = 0.05,
                SweepMode = SweepMode.Exponential,
                SweepAmplitudeStart = 1.0,
                SweepAmplitudeEnd = 1.0
            };
        }

        public static SignalRecipe CreateBatteryDcirPulseDemo(double sampleRateHz = 1000.0)
        {
            var pre = new SignalRecipe { Kind = SignalRecipeKind.Tones, SampleRateHz = sampleRateHz, DcOffset = 3.20, Tones = new List<ToneRecipe>() };
            var load = new SignalRecipe { Kind = SignalRecipeKind.Tones, SampleRateHz = sampleRateHz, DcOffset = 3.12, Tones = new List<ToneRecipe>() };
            var rec = new SignalRecipe { Kind = SignalRecipeKind.Tones, SampleRateHz = sampleRateHz, DcOffset = 3.19, Tones = new List<ToneRecipe>() };
            return new SignalRecipe
            {
                Kind = SignalRecipeKind.Sequence,
                SampleRateHz = sampleRateHz,
                Seed = 104,
                Steps = new List<SequenceStepRecipe>
                {
                    new SequenceStepRecipe { DurationSec = 1.0, Recipe = pre },
                    new SequenceStepRecipe { DurationSec = 1.0, Recipe = load },
                    new SequenceStepRecipe { DurationSec = 1.0, Recipe = rec }
                }
            };
        }
    }
}
