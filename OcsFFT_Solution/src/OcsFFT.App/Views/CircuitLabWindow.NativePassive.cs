using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnShowNativePassiveEndpoint(object sender,RoutedEventArgs e)
        {
            if(_runtimeBusy) { StatusLine.Text="Pause at an accepted publication before inspecting literal native branch observables."; return; }
            if(!_values.TryGet(_lastPicked,out var value)||value.SourceDefinition?.Network==null)
            { StatusLine.Text="Select a placed passive with an explicitly attached literal native topology."; return; }
            PassiveTerminalBinding binding=null;
            foreach(var item in _passiveTerminalBindings)
            {
                if(item.Owner!=_lastPicked) continue;
                if(binding!=null) { StatusLine.Text="Native endpoint refused: duplicate compiled terminal owner."; return; }
                binding=item;
            }
            try
            {
                var evidence=PassiveNetworkEndpointEvidence.Inspect(_lastPicked,value,binding,_elements,_runtimeLastPublished);
                var window=new NativePassiveEndpointWindow(evidence) {Owner=this};
                window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle"); window.ShowDialog();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            { StatusLine.Text="Native accepted endpoint withheld: "+ex.Message; }
        }
    }
    internal sealed class NativePassiveEndpointWindow : Window
    {
        public NativePassiveEndpointWindow(PassiveNetworkEndpointEvidence endpoint)
        {
            if(endpoint==null) throw new ArgumentNullException(nameof(endpoint));
            Title="Native physical branch endpoint · accepted snapshot, not a preview";
            Width=1050; Height=760; MinWidth=780; MinHeight=540;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var note=new TextBlock {Text="Original accepted physical endpoint only. The current literal topology is checked against branch identity, constitutive values, storage, KCL and voltage loops. This does not prove unchanged source revision over an earlier trajectory. No simulation time advances.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,12)};
            DockPanel.SetDock(note,Dock.Top); root.Children.Add(note);
            var bottom=new StackPanel();
            var status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
            var actions=new WrapPanel();
            Action<bool> save=csv=>
            {
                var file=new Microsoft.Win32.SaveFileDialog {Title="Export accepted native endpoint compatibility evidence",Filter=csv?"CSV (*.csv)|*.csv":"Text (*.txt)|*.txt",FileName=csv?"native-accepted-endpoint.csv":"native-accepted-endpoint.txt"};
                if(file.ShowDialog(this)!=true) return;
                try
                {
                    File.WriteAllText(file.FileName,csv?endpoint.Csv():endpoint.Describe(),new UTF8Encoding(false));
                    status.Text="Accepted endpoint exported. No interval heat/work history or manufacturer qualification is inferred.";
                }
                catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException) { status.Text="Export failed: "+ex.Message; }
            };
            var csvButton=new Button {Content="Export original endpoint CSV",Margin=new Thickness(4)};
            csvButton.Click+=(s,e)=>save(true); actions.Children.Add(csvButton);
            var reportButton=new Button {Content="Export compatibility report",Margin=new Thickness(4)};
            reportButton.Click+=(s,e)=>save(false); actions.Children.Add(reportButton);
            actions.Children.Add(new Button {Content="Close",IsCancel=true,Margin=new Thickness(4)});
            bottom.Children.Add(actions); bottom.Children.Add(status); DockPanel.SetDock(bottom,Dock.Bottom); root.Children.Add(bottom);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Endpoint and checks",Content=new TextBox {Text=endpoint.Describe(),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)}});
            var rows=new DataGrid {ItemsSource=endpoint.Branches,IsReadOnly=true,AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,Margin=new Thickness(4)};
            AddColumn(rows,"Native branch","NativeName"); AddColumn(rows,"Kind","Accepted.Kind");
            AddColumn(rows,"Value (SI)","ConfiguredSiValue"); AddColumn(rows,"Unit","Unit");
            AddColumn(rows,"Voltage (V)","Accepted.VoltageAminusB"); AddColumn(rows,"Current A→B (A)","Accepted.CurrentAtoBAmps");
            AddColumn(rows,"Absorbed power (W)","Accepted.AbsorbedPowerWatts"); AddColumn(rows,"Stored energy (J)","Accepted.StoredEnergyJoules");
            tabs.Items.Add(new TabItem {Header="Original physical branches",Content=rows}); root.Children.Add(tabs); Content=root;
        }
        private static void AddColumn(DataGrid grid,string title,string path)
        {
            grid.Columns.Add(new DataGridTextColumn {Header=title,Binding=new System.Windows.Data.Binding(path),IsReadOnly=true});
        }
    }
}
