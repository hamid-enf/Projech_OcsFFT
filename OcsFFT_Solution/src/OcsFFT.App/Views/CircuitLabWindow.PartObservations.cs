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
            AppendMagneticObservations(messages,run);
            AppendRgbObservations(messages,run);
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
            AppendMagneticObservations(messages,op);
            AppendRgbObservations(messages,op);
            PartOperatingText.Text=messages.ToString();
        }
        private void AppendMagneticObservations(StringBuilder messages,TransientResult run)
        {
            RememberMagneticPublication(run);
            foreach(var component in _graph.Components) if(MagneticAssemblyModel.IsDefinition(component.Definition.Value))
            {
                try
                {
                    var value=_values.TryGet(component.Id,out var configured)?configured:PartLibrary.Resolve(component,_values).NewValue();
                    var binding=Enf.OcsFFT.Core.Lab.Analysis.MagneticAssemblyBinding.Create(_graph,component,value,_elements);
                    messages.AppendLine(binding.Endpoint(run).Describe());
                }
                catch(ArgumentException ex) { messages.Append(component.Reference).Append(": magnetic evidence unavailable: ").AppendLine(ex.Message); }
                catch(InvalidOperationException ex) { messages.Append(component.Reference).Append(": magnetic model refused: ").AppendLine(ex.Message); }
            }
        }
        private void AppendMagneticObservations(StringBuilder messages,OperatingPointResult point)
        {
            foreach(var component in _graph.Components) if(MagneticAssemblyModel.IsDefinition(component.Definition.Value))
            {
                try
                {
                    var value=_values.TryGet(component.Id,out var configured)?configured:PartLibrary.Resolve(component,_values).NewValue();
                    var binding=Enf.OcsFFT.Core.Lab.Analysis.MagneticAssemblyBinding.Create(_graph,component,value,_elements);
                    messages.AppendLine(binding.OperatingPoint(point,_elements).Describe());
                }
                catch(ArgumentException ex) { messages.Append(component.Reference).Append(": magnetic DC evidence unavailable: ").AppendLine(ex.Message); }
            }
        }
        private void AppendRgbObservations(StringBuilder messages,TransientResult run)
        {
            foreach(var component in _graph.Components) if(RgbLedModel.IsDefinition(component.Definition.Value))
            {
                try
                {
                    var value=_values.TryGet(component.Id,out var configured)?configured:PartLibrary.Resolve(component,_values).NewValue();
                    Enf.OcsFFT.Core.Lab.Analysis.RgbTerminalBinding.Create(_graph,component,value).ValidateAcceptedEndpoint(run);
                    var observation=RgbLedObservation.FromTransient(component.Id,value,run);
                    _scene.SetRgbObservation(component.Id,observation); messages.AppendLine(observation.Describe());
                }
                catch(ArgumentException ex) { _scene.SetRgbObservation(component.Id,null); messages.Append(component.Reference).Append(": RGB observation unavailable: ").AppendLine(ex.Message); }
                catch(InvalidOperationException ex) { _scene.SetRgbObservation(component.Id,null); messages.Append(component.Reference).Append(": RGB model refused: ").AppendLine(ex.Message); }
            }
        }
        private void AppendRgbObservations(StringBuilder messages,OperatingPointResult point)
        {
            foreach(var component in _graph.Components) if(RgbLedModel.IsDefinition(component.Definition.Value))
            {
                try
                {
                    var value=_values.TryGet(component.Id,out var configured)?configured:PartLibrary.Resolve(component,_values).NewValue();
                    Enf.OcsFFT.Core.Lab.Analysis.RgbTerminalBinding.Create(_graph,component,value).ValidateCompiled(_diodes);
                    var observation=RgbLedObservation.AtOperatingPoint(component.Id,value,point,_diodes);
                    _scene.SetRgbObservation(component.Id,observation); messages.AppendLine(observation.Describe());
                }
                catch(ArgumentException ex) { _scene.SetRgbObservation(component.Id,null); messages.Append(component.Reference).Append(": RGB observation unavailable: ").AppendLine(ex.Message); }
                catch(InvalidOperationException ex) { _scene.SetRgbObservation(component.Id,null); messages.Append(component.Reference).Append(": RGB model refused: ").AppendLine(ex.Message); }
            }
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
