using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class RgbLedTraceWindow : Window
    {
        private readonly RgbLedTrace _trace;
        private readonly RgbLedObservation _endpoint;
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        public RgbLedTraceWindow(RgbLedTrace trace,RgbLedObservation endpoint)
        {
            if(trace==null||endpoint==null||trace.Owner!=endpoint.Owner||!endpoint.PhysicalSeconds.HasValue)
                throw new ArgumentException("Choose matching retained RGB trace and accepted endpoint.");
            _trace=trace; _endpoint=endpoint;
            Title="RGB retained solved data · "+trace.Owner; Width=1050; Height=740; MinWidth=800; MinHeight=500;
            var root=new Grid {Margin=new Thickness(12)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.Children.Add(new TextBlock {Text="Read-only accepted electrical data. Opening/exporting does not run the bench or advance physical time. Missing colors remain unavailable. Endpoint current is accepted branch data; retained-knot current summaries are explicitly reconstructed.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,10)});
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Accepted endpoint",Content=Text(endpoint.Describe())});
            tabs.Items.Add(new TabItem {Header="Retained-knot summary",Content=Text(trace.Describe())});
            tabs.Items.Add(new TabItem {Header="Retained-knot CSV preview",Content=Text(trace.ToCsv())});
            Grid.SetRow(tabs,1); root.Children.Add(tabs);
            var actions=new WrapPanel();
            var endpointExport=new Button {Content="Export accepted endpoint CSV",Margin=new Thickness(4)};
            var traceExport=new Button {Content="Export retained-knot CSV",Margin=new Thickness(4)};
            var close=new Button {Content="Close",IsCancel=true,Margin=new Thickness(4)};
            actions.Children.Add(endpointExport); actions.Children.Add(traceExport); actions.Children.Add(close);
            Grid.SetRow(actions,2); root.Children.Add(actions); Grid.SetRow(_status,3); root.Children.Add(_status); Content=root;
            endpointExport.Click+=(s,e)=>Export(true); traceExport.Click+=(s,e)=>Export(false);
            _status.Text="Electrical powers are not calibrated light output, damage prediction or heat partition.";
        }
        private static TextBox Text(string value)
        {
            return new TextBox {Text=value,IsReadOnly=true,AcceptsReturn=true,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontFamily=new System.Windows.Media.FontFamily("Consolas"),Padding=new Thickness(8)};
        }
        private void Export(bool endpoint)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {Filter="CSV (*.csv)|*.csv",FileName=endpoint?"rgb-accepted-endpoint.csv":"rgb-retained-voltage-knots.csv",AddExtension=true,DefaultExt=".csv"};
            if(dialog.ShowDialog(this)!=true) return;
            try
            {
                File.WriteAllText(dialog.FileName,endpoint?_endpoint.ToCsv():_trace.ToCsv(),new UTF8Encoding(false));
                _status.Text=endpoint?"Accepted electrical endpoint saved.":"Retained-knot reconstruction saved; not an accepted work ledger.";
            }
            catch(IOException ex) { _status.Text="Could not save CSV: "+ex.Message; }
            catch(UnauthorizedAccessException ex) { _status.Text="Could not save CSV: "+ex.Message; }
        }
    }
}
