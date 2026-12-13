using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnShowPinCarrier(object sender,RoutedEventArgs e)
        {
            if(_runtimeBusy) { StatusLine.Text="Pause at an accepted publication before inspecting PIN carrier history."; return; }
            if(!_values.TryGet(_lastPicked,out var value)||value.Junction?.Pin==null)
            { StatusLine.Text="Select an explicitly configured independent-carrier PIN diode."; return; }
            if(_runtimeLastPublished==null||!_runtimeLastPublished.PinCarrierByComponent.TryGetValue(_lastPicked,out var endpoint))
            { StatusLine.Text="No accepted independent PIN carrier endpoint. Run the connected circuit first; an imposed preview is not substituted."; return; }
            try
            {
                var verified=PinCarrierEvidence.Create(_lastPicked,value,_runtimeLastPublished,_elements,_diodes,_graph);
                endpoint=verified.Endpoint;
                PinCarrierHistory history=null; string historyStatus="";
                try { history=PinCarrierHistory.Create(_lastPicked,value,_runtimeLastPublished); }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { historyStatus=ex.Message; }
                var window=new PinCarrierEvidenceWindow(endpoint,history,historyStatus) {Owner=this};
                window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle"); window.ShowDialog();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            { StatusLine.Text="PIN carrier evidence refused: "+ex.Message; }
        }
    }
    internal sealed class PinCarrierEvidenceWindow : Window
    {
        private readonly PinCarrierReadback _endpoint;
        private readonly PinCarrierHistory _history;
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        public PinCarrierEvidenceWindow(PinCarrierReadback endpoint,PinCarrierHistory history,string historyStatus)
        {
            _endpoint=endpoint??throw new ArgumentNullException(nameof(endpoint)); _history=history;
            Title="PIN independent carrier population · accepted electrical evidence";
            Width=1120; Height=800; MinWidth=820; MinHeight=540;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var footer=new StackPanel();
            var actions=new WrapPanel();
            AddButton(actions,"Export accepted endpoint",()=>Save(true,false));
            AddButton(actions,"Export original-step carrier history",()=>Save(false,false));
            AddButton(actions,"Export full report",()=>Save(false,true));
            actions.Children.Add(new Button {Content="Close",IsCancel=true,Margin=new Thickness(5)});
            footer.Children.Add(actions); footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom); root.Children.Add(footer);
            var note=new TextBlock {Text="Accepted independent carrier state, conductivity modulation and carrier balance. No solved time advances, no spatial density image is invented and no manufacturer recovery rating is claimed.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,0,5,12)};
            DockPanel.SetDock(note,Dock.Top); root.Children.Add(note);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Accepted physical endpoint",Content=Report(endpoint.Describe())});
            tabs.Items.Add(new TabItem {Header="Carrier balance and work",Content=Report(history==null?"Original-step history unavailable: "+historyStatus:history.Describe())});
            tabs.Items.Add(new TabItem {Header="Actual supported law",Content=Report(endpoint.Binding.Law.Model.Describe())});
            var table=new DataGrid {IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,CanUserDeleteRows=false};
            if(history!=null) table.ItemsSource=history.Intervals;
            tabs.Items.Add(new TabItem {Header="Original accepted intervals",Content=table});
            root.Children.Add(tabs); Content=root;
        }
        private static void AddButton(Panel parent,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(5)};
            button.Click+=(s,e)=>action(); parent.Children.Add(button);
        }
        private static TextBox Report(string text)
        {
            return new TextBox {Text=text,IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(5)};
        }
        private void Save(bool endpoint,bool report)
        {
            if(!endpoint&&!report&&_history==null) { _status.Text="No certified original-step PIN carrier history to export."; return; }
            var dialog=new Microsoft.Win32.SaveFileDialog {Title="Export accepted PIN carrier evidence",Filter=report?"Text|*.txt":"CSV|*.csv",FileName=report?"pin-carrier-evidence.txt":endpoint?"pin-carrier-endpoint.csv":"pin-carrier-original-steps.csv"};
            if(dialog.ShowDialog(this)!=true) return;
            string content=report?_endpoint.Describe()+"\n"+(_history?.Describe()??"Original-step carrier history unavailable.")+"\n"+_endpoint.Binding.Law.Model.Describe():endpoint?_endpoint.ToCsv():_history.ToCsv();
            try { File.WriteAllText(dialog.FileName,content,new UTF8Encoding(false)); _status.Text="Accepted PIN electrical evidence exported; no recovery rating inferred."; }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException) { _status.Text="Export failed: "+ex.Message; }
        }
    }
}
