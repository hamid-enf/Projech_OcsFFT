using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Family-aware text for an original accepted terminal endpoint.
    /// No inferred internal charge, temperature, flux or device rating.</summary>
    public sealed class DiscreteElectricalCue
    {
        public DiscreteFamily Family { get; }
        public string Technology { get; }
        public string VoltageState { get; }
        public string CurrentState { get; }
        public bool? ReversePolarizedVoltage { get; }
        public bool? ForwardLedCurrent { get; }
        public string Detail { get; }
        public string Summary { get; }

        public DiscreteElectricalCue(PartTemplate template,BenchElectricalVisualItem item,JunctionExtension extension=null)
        {
            if(template==null||item==null||item.TargetKind!=BenchVisualTargetKind.Component)
                throw new ArgumentException("A supported discrete template and explicit component endpoint are required.");
            Family=DiscretePartSelection.FamilyOf(template);
            Technology=template.TechnologyName;
            VoltageState=Sign(item.VoltageVolts,"positive A−B","negative A−B","exact zero A−B","voltage unavailable");
            CurrentState=Sign(item.CurrentAmps,"forward A→B","reverse B→A","exact zero current","current undetermined");
            bool polarized=template.Definition.Value=="capacitor.electrolytic.generic"
                ||DiscreteLibraryProfiles.Find(template.Definition.Value)?.Polarized==true;
            if(Family==DiscreteFamily.Capacitor&&polarized)
            {
                ReversePolarizedVoltage=item.VoltageVolts.HasValue?item.VoltageVolts.Value<0:null;
                Detail=!ReversePolarizedVoltage.HasValue?"Polarized capacitor voltage unavailable; no safe-polarity inference.":
                    ReversePolarizedVoltage.Value?"Negative terminal voltage on a polarized capacitor. Reverse damage/leakage escalation is not simulated; correct orientation or use an appropriate non-polarized technology.":
                    "Nonnegative terminal voltage at this endpoint only; this is not a voltage-rating, ripple-current, temperature or lifetime pass.";
            }
            else if(Family==DiscreteFamily.Capacitor)
            {
                Detail="Non-polarized technology. Terminal voltage is not automatically the internal capacitor voltage behind ESR/ESL. No charge, dielectric field or stored-energy animation is inferred from the terminal bar.";
            }
            else if(Family==DiscreteFamily.Inductor)
            {
                Detail="Terminal current/voltage only. In a parasitic equivalent, winding-branch current can differ from total terminal current. Do not infer magnetic flux, core saturation, copper temperature or stored energy from arrow speed.";
            }
            else if(Family==DiscreteFamily.Led)
            {
                ForwardLedCurrent=item.CurrentAmps.HasValue?item.CurrentAmps.Value>0:null;
                Detail=!ForwardLedCurrent.HasValue?"LED current undetermined; no zero-light or safe-current inference.":
                    ForwardLedCurrent.Value?"Positive accepted conventional terminal current. Lens brightness is an illustrative mapping, not calibrated optical output or a rated-current assertion.":
                    "No positive forward terminal current at this endpoint. Reverse breakdown, optical leakage and damage are not modeled.";
            }
            else if(Family==DiscreteFamily.Diode)
            {
                Detail=extension!=null?extension.Describe():"Anode/cathode forward-junction model only. Current direction and voltage polarity are independent numeric observations. Reverse breakdown, reverse recovery and junction charge are not inferred from the body family.";
            }
            else
            {
                Detail="Resistor terminal V/I only. Body size/color does not imply a wattage, operating-temperature or tolerance certificate. Reactive parasitics can make terminal V×I differ from resistive heating alone.";
            }
            Summary=Technology+" · "+VoltageState+" · "+CurrentState
                +(ReversePolarizedVoltage==true?" · REVERSE POLARIZED VOLTAGE":"")
                +" · "+Detail;
        }
        private static string Sign(double? value,string positive,string negative,string zero,string unavailable)
        {
            if(!value.HasValue) return unavailable;
            if(!double.IsFinite(value.Value)) throw new ArgumentException("Endpoint quantity must be finite or explicitly unknown.");
            if(value.Value>0) return positive;
            if(value.Value<0) return negative;
            return zero;
        }
        public string ToText()
        {
            return Summary+"\nOnly the original signed terminal endpoint is classified. No deadband, material curve, manufacturer ordering code, interpolated waveform or numerical acceptance tolerance is inferred. The graphics master and current/voltage visibility preferences remain separate controls.\n";
        }
    }
}
