using System;
using System.Collections.Generic;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void UpdatePartObservations(TransientResult run)
        {
            PublishElectricalVisualFrame(run);
            var messages=new StringBuilder();
            foreach(var diode in _diodes)
            {
                var component=_graph.Component(diode.Owner);
                if(component==null||!component.Definition.Value.StartsWith("led.",StringComparison.Ordinal)) continue;
                var voltage=run.Voltage(diode.Owner);
                if(voltage.Length!=run.Time.Length||voltage.Length==0) continue;
                var observation=LedOperatingObservation.FromSamples(diode.Model,run.Time,voltage);
                _scene.SetLedObservation(diode.Owner,observation);
                AppendLedObservation(messages,component.Reference,observation);
            }
            foreach(var component in _graph.Components) if(IsPolarizedCapacitor(component.Definition.Value))
            {
                var voltage=run.Voltage(component.Id); double minimum=0;
                foreach(double value in voltage) minimum=Math.Min(minimum,value);
                if(minimum<-.01) messages.Append(component.Reference).Append(": REVERSE-BIASED POLARIZED CAPACITOR · change orientation or use ceramic for bipolar AC; breakdown/damage NOT modelled. ");
            }
            PartOperatingText.Text=messages.Length==0?"":messages.ToString();
        }
        private void UpdatePartObservations(OperatingPointResult op,IList<LabElement> originalElements)
        {
            CaptureDcElectricalVisuals(op,originalElements);
            if(op==null||!op.Ok) { PartOperatingText.Text=""; return; }
            var messages=new StringBuilder();
            foreach(var diode in _diodes)
            {
                var component=_graph.Component(diode.Owner);
                if(component==null||!component.Definition.Value.StartsWith("led.",StringComparison.Ordinal)) continue;
                double voltage=op.VoltageBetween(diode.Anode,diode.Cathode);
                if(!double.IsFinite(voltage)) continue;
                var observation=LedOperatingObservation.AtVoltage(diode.Model,voltage);
                _scene.SetLedObservation(diode.Owner,observation); AppendLedObservation(messages,component.Reference,observation);
            }
            foreach(var component in _graph.Components) if(IsPolarizedCapacitor(component.Definition.Value)&&component.Pins.Count==2)
            {
                double voltage=op.VoltageBetween(_graph.NetOf(PinId.Of(component.Id,component.Pins[0].Name)),_graph.NetOf(PinId.Of(component.Id,component.Pins[1].Name)));
                if(voltage<-.01) messages.Append(component.Reference).Append(": REVERSE-BIASED POLARIZED CAPACITOR · polarity must be corrected; no damage simulation. ");
            }
            PartOperatingText.Text=messages.ToString();
        }
        private static bool IsPolarizedCapacitor(string definition)
        {
            return definition=="capacitor.electrolytic.generic"||DiscreteLibraryProfiles.Find(definition)?.Polarized==true
                &&DiscreteLibraryProfiles.Find(definition)?.Family==DiscreteFamily.Capacitor;
        }
        private static void AppendLedObservation(StringBuilder text,string reference,LedOperatingObservation observation)
        {
            text.Append(reference).Append(": mean forward ").Append((observation.MeanForwardAmps*1000).ToString("G4",System.Globalization.CultureInfo.InvariantCulture)).Append(" mA · ");
            if(observation.ReverseBiasObserved) text.Append("reverse bias observed; no reverse-breakdown model · ");
            if(observation.AboveDisplayReference) text.Append("peak above 20 mA display reference (NOT a device rating) · ");
            text.Append("brightness is a visual mapping, not calibrated light output. ");
        }
    }
}
