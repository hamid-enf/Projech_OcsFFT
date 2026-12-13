using System;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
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
            var window=new JunctionExtensionWindow(value) {Owner=this};
            window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
            if(window.ShowDialog()!=true||window.ConfiguredExtension==null) return;
            _values.Set(component.Id,new PartValue(value.Primary,value.Source,value.SeriesResistance,
                sourceDefinition:value.SourceDefinition,junction:window.ConfiguredExtension));
            RebuildElements(); ShowValue(component.Id);
            StatusLine.Text="Explicit junction conduction law updated; previous accepted trajectory invalidated. No recovery/charge or optical calibration was inferred.";
        }
    }
}
