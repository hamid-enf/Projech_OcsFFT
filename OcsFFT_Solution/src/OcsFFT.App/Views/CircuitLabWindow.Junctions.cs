using System;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnShowRgbTrace(object sender,RoutedEventArgs e)
        {
            var component=_graph.Component(_lastPicked);
            if(component==null||!RgbLedModel.IsDefinition(component.Definition.Value)||!_values.TryGet(component.Id,out var value))
            { StatusLine.Text="Select a configured four-pin RGB LED first."; return; }
            if(_runtimeBusy||_runtimeLastPublished==null)
            { StatusLine.Text="Pause after an accepted transient publication before inspecting RGB trace data."; return; }
            try
            {
                var binding=Enf.OcsFFT.Core.Lab.Analysis.RgbTerminalBinding.Create(_graph,component,value);
                var trace=Enf.OcsFFT.Core.Lab.Analysis.RgbLedTrace.Create(binding,_runtimeLastPublished,_diodes);
                var endpoint=Enf.OcsFFT.Core.Lab.Solver.RgbLedObservation.FromTransient(component.Id,value,_runtimeLastPublished);
                var window=new RgbLedTraceWindow(trace,endpoint) {Owner=this};
                window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle"); window.ShowDialog();
            }
            catch(ArgumentException ex) { StatusLine.Text="RGB retained data unavailable: "+ex.Message; }
            catch(InvalidOperationException ex) { StatusLine.Text="RGB retained data refused: "+ex.Message; }
        }
        private void OnConfigureJunctionExtension(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            var component=_graph.Component(_lastPicked);
            var template=component==null?null:PartLibrary.Resolve(component,_values);
            if(template?.IsDiode!=true||!_values.TryGet(_lastPicked,out var value))
            {
                StatusLine.Text="Select a supported diode/LED junction first.";
                return;
            }
            if(_runtimeBusy||_runtimeSession!=null&&!_runtimePaused)
            {
                StatusLine.Text="Pause the electrical run before changing junction physics.";
                return;
            }
            if(template.Definition.Value==PhotodiodeIlluminationModel.Definition)
            {
                var photoEditor=new PhotodiodeEditorWindow(template,value) {Owner=this};
                photoEditor.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                if(photoEditor.ShowDialog()!=true||photoEditor.ConfiguredValue==null) return;
                _values.Set(component.Id,photoEditor.ConfiguredValue);
                RebuildElements();
                ShowValue(component.Id);
                StatusLine.Text="Spectral collection and physical aperture updated; prior electrical trajectory invalidated.";
                return;
            }
            if(value.Junction?.Pin!=null)
            {
                var pinEditor=new PinCarrierEditorWindow(value) {Owner=this};
                pinEditor.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                if(pinEditor.ShowDialog()!=true||pinEditor.ConfiguredValue==null) return;
                _values.Set(component.Id,pinEditor.ConfiguredValue); RebuildElements(); ShowValue(component.Id);
                StatusLine.Text="Independent PIN carrier/contact/transport coefficients updated; previous trajectory invalidated.";
                return;
            }
            if(value.Junction?.Rgb!=null)
            {
                var rgbWindow=new RgbLedEditorWindow(template,value) {Owner=this};
                rgbWindow.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                if(rgbWindow.ShowDialog()!=true||rgbWindow.ConfiguredValue==null) return;
                _values.Set(component.Id,rgbWindow.ConfiguredValue); RebuildElements(); ShowValue(component.Id);
                StatusLine.Text="All three RGB junction parameter sets updated; previous trajectory invalidated.";
                return;
            }
            var window=new JunctionExtensionWindow(value) {Owner=this};
            window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
            if(window.ShowDialog()!=true||window.ConfiguredExtension==null) return;
            _values.Set(component.Id,new PartValue(value.Primary,value.Source,value.SeriesResistance,
                sourceDefinition:value.SourceDefinition,junction:window.ConfiguredExtension));
            RebuildElements(); ShowValue(component.Id);
            StatusLine.Text="Explicit junction law updated; previous trajectory invalidated. Only explicitly attached reverse depletion storage is compiled; no recovery or optical calibration was inferred.";
        }
    }
}
