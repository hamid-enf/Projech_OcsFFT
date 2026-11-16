// =====================================================================
// ENF OcsFFT — Core / Assistant / LabWizard.cs
// ---------------------------------------------------------------------
// LX-21.3: Step-by-step guided lab workflow with gating check conditions
// against ScopeState, wiring diagram ID, and safety warnings.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Health;

namespace Enf.OcsFFT.Core.Assistant
{
    public sealed class WizardStep
    {
        public int StepNumber;
        public string Title = "";
        public string Instruction = "";
        public string WiringDiagramId = "";
        public string SafetyWarning = "";
        public Func<ScopeState, bool> CheckCondition;

        public bool IsSatisfied(ScopeState state)
        {
            if (CheckCondition == null) return true;
            return state != null && CheckCondition(state);
        }
    }

    public sealed class LabWizardSession
    {
        public string LabId = "";
        public string LabTitle = "";
        public IReadOnlyList<WizardStep> Steps { get; private set; }
        public int CurrentIndex { get; private set; }

        public LabWizardSession(string labId, string labTitle, IReadOnlyList<WizardStep> steps)
        {
            LabId = labId ?? "";
            LabTitle = labTitle ?? "";
            Steps = steps ?? new WizardStep[0];
        }

        public WizardStep CurrentStep
        {
            get { return (CurrentIndex >= 0 && CurrentIndex < Steps.Count) ? Steps[CurrentIndex] : null; }
        }

        public bool CanAdvance(ScopeState state)
        {
            WizardStep cur = CurrentStep;
            if (cur == null) return false;
            return cur.IsSatisfied(state);
        }

        public bool TryAdvance(ScopeState state)
        {
            if (!CanAdvance(state)) return false;
            if (CurrentIndex + 1 < Steps.Count)
            {
                CurrentIndex++;
                return true;
            }
            return false;
        }

        public bool TryBack()
        {
            if (CurrentIndex > 0) { CurrentIndex--; return true; }
            return false;
        }
    }

    public static class LabWizards
    {
        public static LabWizardSession CreateCircuitHealthWizard()
        {
            var steps = new List<WizardStep>
            {
                new WizardStep
                {
                    StepNumber = 1,
                    Title = "Check Probe & Coupling",
                    Instruction = "Connect CH1 across DUT, verify DC coupling and no ADC clipping.",
                    WiringDiagramId = "wiring_dut_ch1",
                    SafetyWarning = "Verify voltage does not exceed ±3.3V ADC rail (or use 10x divider).",
                    CheckCondition = s => s.Channels != null && s.Channels.Length >= 1 && s.Channels[0] != null
                        && s.Channels[0].Enabled && s.Channels[0].ClippedFraction <= 0.005
                },
                new WizardStep
                {
                    StepNumber = 2,
                    Title = "Acquire Sufficient Samples",
                    Instruction = "Run acquisition at >= 10 kS/s with at least 256 samples and zero stream gaps.",
                    WiringDiagramId = "wiring_dut_ch1",
                    SafetyWarning = "",
                    CheckCondition = s => s.SampleRateHz >= 10000.0 && s.CaptureSampleCount >= 256 && s.StreamGapCount == 0
                },
                new WizardStep
                {
                    StepNumber = 3,
                    Title = "Inspect Verdict & Evidence",
                    Instruction = "Review golden baseline comparison and confirm Verdict != Unknown.",
                    WiringDiagramId = "wiring_dut_ch1",
                    SafetyWarning = "",
                    CheckCondition = s => s.LastVerdict != VerdictStatus.Unknown
                }
            };
            return new LabWizardSession("circuit_health", "Circuit Health Check", steps);
        }

        public static LabWizardSession CreateBatterySafetyWizard()
        {
            var steps = new List<WizardStep>
            {
                new WizardStep
                {
                    StepNumber = 1,
                    Title = "Divider & Fuse Verification",
                    Instruction = "Install resistive divider + inline fuse if battery > 3.3V.",
                    WiringDiagramId = "wiring_battery_divider",
                    SafetyWarning = "DANGER: Never connect Li-Ion cell > 3.3V directly to STM32 ADC pin!",
                    CheckCondition = s => s.IsBatteryLab && (s.BatteryVolts <= 3.3 || s.HasDividerAndFuse)
                },
                new WizardStep
                {
                    StepNumber = 2,
                    Title = "Acquire Discharge / Pulse Trace",
                    Instruction = "Capture at least 512 samples without clipping.",
                    WiringDiagramId = "wiring_battery_divider",
                    SafetyWarning = "",
                    CheckCondition = s => s.CaptureSampleCount >= 512
                        && (s.Channels == null || s.Channels.Length == 0 || s.Channels[0] == null || s.Channels[0].ClippedFraction <= 0.005)
                }
            };
            return new LabWizardSession("battery_lab", "Battery Internal Resistance & SoC", steps);
        }
    }
}
