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
        private void OnShowLayeredCapacitorEndpoint(object sender,RoutedEventArgs e)
        {
            if(_runtimeBusy||_runtimeSession!=null&&!_runtimePaused)
            {
                StatusLine.Text="Pause at an accepted publication before inspecting layered dielectric evidence.";
                return;
            }
            var component=_graph.Component(_lastPicked);
            var template=component==null?null:PartLibrary.Resolve(component,_values);
            if(component==null||!_values.TryGet(component.Id,out var value)||value.Passive?.Layered==null)
            {
                StatusLine.Text="Select a capacitor with explicitly configured physical layered dielectric geometry.";
                return;
            }
            try
            {
                var endpoint=LayeredCapacitorEndpoint.Inspect(component.Id,template,value,_ambientCelsius,_elements,_storageBindings,_runtimeLastPublished);
                var window=new LayeredCapacitorEndpointWindow(endpoint) {Owner=this};
                window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                window.ShowDialog();
            }
            catch(ArgumentException ex) { StatusLine.Text="Layered evidence withheld: "+ex.Message; }
            catch(InvalidOperationException ex) { StatusLine.Text="Layered model boundary: "+ex.Message; }
        }
    }
    internal sealed class LayeredCapacitorEndpointWindow : Window
    {
        private readonly LayeredCapacitorEndpoint _endpoint;
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        public LayeredCapacitorEndpointWindow(LayeredCapacitorEndpoint endpoint)
        {
            _endpoint=endpoint??throw new ArgumentNullException(nameof(endpoint));
            Title="Layered capacitor · accepted electrical endpoint";
            Width=1020;
            Height=760;
            MinWidth=780;
            MinHeight=520;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var footer=new StackPanel();
            var buttons=new WrapPanel();
            var report=new Button {Content="Export accepted endpoint report",Margin=new Thickness(5)};
            var csv=new Button {Content="Export accepted endpoint CSV",Margin=new Thickness(5)};
            buttons.Children.Add(report);
            buttons.Children.Add(csv);
            buttons.Children.Add(new Button {Content="Close",IsCancel=true,Margin=new Thickness(5)});
            footer.Children.Add(buttons);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            root.Children.Add(new TextBox
            {
                Text=endpoint.Describe(),IsReadOnly=true,AcceptsReturn=true,
                TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto
            });
            Content=root;
            report.Click+=(s,e)=>Save(false);
            csv.Click+=(s,e)=>Save(true);
        }
        private void Save(bool csv)
        {
            var file=new Microsoft.Win32.SaveFileDialog
            {
                Filter=csv?"CSV (*.csv)|*.csv":"Text (*.txt)|*.txt",
                FileName=csv?"layered-capacitor-accepted-endpoint.csv":"layered-capacitor-accepted-endpoint.txt"
            };
            if(file.ShowDialog(this)!=true) return;
            try
            {
                File.WriteAllText(file.FileName,csv?_endpoint.Csv():_endpoint.Describe(),new UTF8Encoding(false));
                _status.Text="Accepted electrical observables exported separately from conditional field proxy and material/geometry limits.";
            }
            catch(IOException ex) { _status.Text="Export failed: "+ex.Message; }
            catch(UnauthorizedAccessException ex) { _status.Text="Export denied: "+ex.Message; }
        }
    }
}
