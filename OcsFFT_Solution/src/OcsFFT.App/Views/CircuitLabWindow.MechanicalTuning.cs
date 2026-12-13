using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnShowMechanicalTuningEndpoint(object sender,RoutedEventArgs e)
        {
            if(_runtimeBusy||_runtimeSession!=null&&!_runtimePaused) { StatusLine.Text="Pause at an accepted electrical publication before inspecting a mechanically tuned component."; return; }
            if(!_values.TryGet(_lastPicked,out var value)||value.Passive?.Tuning==null)
            { StatusLine.Text="Select a component with an explicitly configured static rotor/core setting."; return; }
            var component=_graph.Component(_lastPicked);
            var template=component==null?null:PartLibrary.Resolve(component,_values);
            try
            {
                var endpoint=MechanicalTuningEndpoint.Inspect(_lastPicked,template,value,_ambientCelsius,_elements,_storageBindings,_runtimeLastPublished);
                var window=new MechanicalTuningEndpointWindow(endpoint) {Owner=this};
                window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle"); window.ShowDialog();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            { StatusLine.Text="Tuned electrical endpoint withheld: "+ex.Message; }
        }
    }
    internal sealed class MechanicalTuningEndpointWindow : Window
    {
        private readonly MechanicalTuningEndpoint _endpoint;
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        public MechanicalTuningEndpointWindow(MechanicalTuningEndpoint endpoint)
        {
            _endpoint=endpoint??throw new ArgumentNullException(nameof(endpoint));
            Title="Static tuning · accepted electrical endpoint / conditional effort";
            Width=1040; Height=780; MinWidth=800; MinHeight=520; WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var header=new TextBlock {Text="Electrical voltage, current, power and field energy come from the original accepted endpoint. Rotor/core position is a static configured setting. The coenergy force/torque is a conditional diagnostic, not a solved or measured mechanical observable.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,12)};
            DockPanel.SetDock(header,Dock.Top); root.Children.Add(header);
            var footer=new StackPanel(); var actions=new WrapPanel();
            var report=new Button {Content="Export endpoint and model report",Margin=new Thickness(4)};
            var csv=new Button {Content="Export original electrical endpoint CSV",Margin=new Thickness(4)};
            report.Click+=(s,e)=>Save(false); csv.Click+=(s,e)=>Save(true);
            actions.Children.Add(report); actions.Children.Add(csv); actions.Children.Add(new Button {Content="Close",IsCancel=true,Margin=new Thickness(4)});
            footer.Children.Add(actions); footer.Children.Add(_status); DockPanel.SetDock(footer,Dock.Bottom); root.Children.Add(footer);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Accepted electrical state / limits",Content=Readout(endpoint.Describe())});
            tabs.Items.Add(new TabItem {Header="Configured geometry / field law",Content=Readout(endpoint.GeometryReport)});
            root.Children.Add(tabs); Content=root;
        }
        private static TextBox Readout(string text)
        {
            return new TextBox {Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
        }
        private void Save(bool csv)
        {
            var file=new Microsoft.Win32.SaveFileDialog {Title="Export static tuning electrical evidence",Filter=csv?"CSV (*.csv)|*.csv":"Text (*.txt)|*.txt",FileName=csv?"static-tuning-endpoint.csv":"static-tuning-endpoint.txt"};
            if(file.ShowDialog(this)!=true) return;
            try
            {
                File.WriteAllText(file.FileName,csv?_endpoint.Csv():_endpoint.Describe(),new UTF8Encoding(false));
                _status.Text="Endpoint exported with explicit conditional-effort distinction. No motion or work-history rating inferred.";
            }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException) { _status.Text="Export failed: "+ex.Message; }
        }
    }
}
