using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum LabStarterKind { Divider, RcCharge, RlCurrent, RlcRing, DiodeLimiter, LedLoad, SupplyCurrentLimit, ResistorHeating }

    /// <summary>Explicit user-loaded baseline, never an automatic startup part
    /// or evidence that a solver/renderer test has passed.</summary>
    public sealed class LabStarterCircuit
    {
        public LabStarterKind Kind { get; }
        public string Title { get; }
        public string Purpose { get; }
        public double MaximumStepSeconds { get; }
        public double RecordSeconds { get; }
        public double PlaybackRate { get; }
        public double SecondsPerDivision { get; }
        public string IdealReference { get; }
        public IReadOnlyList<string> OwnerChecks { get; }
        public string Limitation { get; }="Editable starting circuit for combined owner validation, not a test result or readiness certificate. Contacts/strips/jumpers have explicit estimated resistance; generator output impedance and scope input R/C are real model elements. Ideal references are explanatory, not exact acceptance bounds for the loaded network. Generic diode/LED and thermal values are not manufacturer calibration. Saved project does not include playback/transport UI settings or this guide; loading this preset explicitly applies them.";
        internal LabStarterCircuit(LabStarterKind kind,string title,string purpose,double step,double record,double playback,double timebase,string reference,params string[] checks)
        {
            Kind=kind;
            Title=title;
            Purpose=purpose;
            MaximumStepSeconds=step;
            RecordSeconds=record;
            PlaybackRate=playback;
            SecondsPerDivision=timebase;
            IdealReference=reference;
            OwnerChecks=Array.AsReadOnly((string[])checks.Clone());
        }
        public override string ToString() { return Title; }
    }

    public static class LabStarterCircuits
    {
        public static IReadOnlyList<LabStarterCircuit> All { get; }=Array.AsReadOnly(new[]
        {
            new LabStarterCircuit(LabStarterKind.Divider,"01 · PSU / divider / two scope channels",
                "Check source, physical wiring, DC level, shared returns, scope channel selection and save/reopen together.",1e-5,.002,.001,.0002,
                "With ideal wiring and unloaded 1 kohm + 1 kohm divider on 5 V, midpoint is 2.5 V and loop current 2.5 mA. Real modeled source/contact/probe loading shifts this slightly.",
                "CH1 observes supply input; CH2 observes midpoint. Both returns are physically connected to the same named return network.",
                "Run DC operating point, then Play. The DC trace should be flat, not a fake periodic waveform.",
                "Select a jumper: identify it in the top selection area without forcing open the right dock.",
                "Save and reopen; check values, tip holes, jumper endpoints and source enable state remain the same."),
            new LabStarterCircuit(LabStarterKind.RcCharge,"02 · RC charge / pause / raw acquisition",
                "Check accepted capacitor memory and scope acquisition on the same physical clock.",2e-6,.006,.001,.0005,
                "Ideal 1 kohm and 1 uF gives tau=1 ms. Unenergized 5 V step gives capacitor voltage 5*(1-exp(-t/tau)); finite source/wiring and scope loading change the loaded pole/final level.",
                "Start C/L unenergized is selected. CH2 starts near zero and charges; CH1 observes applied source.",
                "Pause part-way: voltage/temperature must not advance from wall time. Resume must continue, not restart charging.",
                "Acquire Roll from the running trajectory. Zoom to raw data before cursor/step analysis; compressed history is not raw.",
                "Stop/reset and Play again should intentionally restart storage from the selected initial-state contract."),
            new LabStarterCircuit(LabStarterKind.RlCurrent,"03 · RL current / storage / branch observations",
                "Check inductor current buildup and electrical observables without substituting a phasor animation.",2e-7,.0006,.0001,.00005,
                "Ideal 100 ohm and 10 mH gives tau=100 us and final current 50 mA for 5 V. CH2 observes inductor voltage, which decays while current rises.",
                "Inspect accepted inductor current in component observations/balance; voltage and current are different quantities.",
                "Pause/resume must preserve magnetic storage. Initial inductor current is zero under the selected unenergized contract.",
                "CH1 is source voltage and CH2 is inductor voltage relative to return; do not mistake CH2 for current in amperes."),
            new LabStarterCircuit(LabStarterKind.RlcRing,"04 · RLC transient / ringing / scope timing",
                "Check multiple storage states, overshoot and accepted-time rendering together.",1e-7,.001,.0002,.0001,
                "Ideal series R=10 ohm, L=1 mH, C=1 uF gives alpha=5000 /s and undamped omega=31622.8 rad/s. A 1 V unenergized step is underdamped; actual wiring/source loss changes the ring.",
                "CH2 observes capacitor voltage, including overshoot; CH1 observes the applied source.",
                "Do not demand exact ideal peak timing/amplitude from the physically loaded model or call numerical dissipation calibrated heat.",
                "Check Play, Pause, raw Roll acquisition and a retained-history view without changing source frequency to fit the display."),
            new LabStarterCircuit(LabStarterKind.DiodeLimiter,"05 · generator / generic diode / waveform",
                "Check generator tips, finite output impedance, diode polarity and receiver waveform.",1e-6,.005,.001,.0005,
                "A 1 kHz sine, 4 Vpp open circuit, drives 1 kohm then a generic forward diode to return. Positive output is forward-limited; negative output follows the input through finite loading. This is a limiter, not a rectifier with a smoothing capacitor.",
                "Only generator CH1 is enabled; PSU remains disconnected/off. CH1 sees loaded input; CH2 sees diode anode voltage.",
                "Check diode anode/cathode package orientation and actual current sign; reverse breakdown/recovery are not modeled here.",
                "Change time/div without changing generator frequency. Disable generator output through its runtime OFF command and inspect later accepted samples."),
            new LabStarterCircuit(LabStarterKind.LedLoad,"06 · PSU / series resistor / red LED",
                "Check diode current, LED observation and graphics against actual solved branch data.",1e-5,.01,.002,.001,
                "A 5 V supply drives 330 ohm and the generic red LED model. Current is limited by the resistor; LED forward voltage/brightness is model-dependent, not a calibrated optical measurement.",
                "Check anode/cathode direction, a nonzero forward current and the linked LED state in the scene.",
                "Brightness is a rendering of accepted electrical observations, not a lumen/watt or lifetime prediction.",
                "Changing or removing the resistor must invalidate the old trajectory; a stale LED glow must not survive reset."),
            new LabStarterCircuit(LabStarterKind.SupplyCurrentLimit,"07 · PSU constant-current load",
                "Check actual CV/CC regulation and readback, not just front-panel setpoint text.",1e-5,.003,.001,.0003,
                "With 5 V setpoint, 10 mA current limit and 100 ohm load, the ideal CC operating voltage is about 1 V rather than 5 V. Contacts and scope load make small differences.",
                "PSU CH1 should enter CC with approximately 10 mA delivered; do not report setpoint as measured load voltage.",
                "CH1 and CH2 both observe the load/input node at different free holes on the same explicit network.",
                "Raise the limit manually and confirm a newly accepted trajectory/readback can return to CV. A stale old CC label is not evidence."),
            new LabStarterCircuit(LabStarterKind.ResistorHeating,"08 · resistor TCR / thermal memory",
                "Check electrical/thermal state, pause, history and scene selection together on a slow physical timescale.",.001,1,.2,.1,
                "The declared estimated one-mass thermal model has Rtheta=200 K/W and Ctheta=0.02 J/K, tau=4 s. A nominal 100 ohm resistor on 10 V dissipates near 1 W initially; positive TCR reduces constant-voltage power as it heats.",
                "Accepted thermal evidence must distinguish old-temperature electrical resistance from resistance evaluated at the new accepted temperature.",
                "Pause freezes accepted temperature; resume continues it. Stop/reset restarts at explicit ambient, not hot equilibrium.",
                "Inspect retained thermal endpoints and exported signed ambient heat. Estimated mounting data is not a manufacturer temperature or damage certificate.")
        });

        public static LabStarterCircuit Find(LabStarterKind kind)
        {
            foreach(var item in All) if(item.Kind==kind) return item;
            throw new ArgumentException("Unknown laboratory starter circuit.");
        }
    }
}
