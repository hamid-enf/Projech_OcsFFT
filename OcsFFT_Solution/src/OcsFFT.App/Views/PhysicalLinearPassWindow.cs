using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhysicalLinearPassWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly Slider _index=new Slider {Minimum=1,Value=1,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        public PhysicalLinearPassWindow(PhysicalAssemblyRun run)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            var parts=run.Document.Components.Where(p=>p.Analog?.LinearPass!=null).Select(p=>p.Id).ToArray();
            if(parts.Length==0||run.Samples.Count<2) throw new ArgumentException("Actual accepted independent signed pass-regulator trajectory required; no old regulator fixture or commercial PN is substituted.");
            Title="Actual signed linear regulator / thermal work and external feedback";
            Width=1160;
            Height=760;
            MinWidth=850;
            MinHeight=520;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=300};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual accepted interval",Content=_report});
            tabs.Items.Add(new TabItem {Header="Actual junction-state rendering",Content=_preview});
            root.Children.Add(tabs);
            settings.Children.Add(new TextBlock {Text="Actual independent pass regulator",Margin=new Thickness(4),FontWeight=FontWeights.SemiBold});
            settings.Children.Add(_component);
            settings.Children.Add(_index);
            Add(settings,"Inspect selected actual interval",Refresh);
            Add(settings,"Summarize actual history",History);
            Add(settings,"Export actual complete interval history…",()=>Save(LinearPassInterval.HistoryCsv(_run,Id)));
            Add(settings,"Inspect independent retained evidence",()=>_report.Text=AssemblyConstructionLedger.Csv(_run.Document));
            settings.Children.Add(new TextBlock {
                Text="Actual selected node voltages, signed currents, startup/command state and junction temperature come from one accepted run. Thermal/UVLO memory used in the preceding interval is distinct from the next committed state. Initial states have no solved work receipt.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            settings.Children.Add(new TextBlock {
                Text="The external divider, output capacitor, ESR and load are separately editable main components. Changing them changes the actual shared-node solution. This inspector never inserts a fixture capacitor, divides a fixed 5 V source or substitutes a hidden voltage target for adjustable pin behavior.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            settings.Children.Add(new TextBlock {
                Text="Internal geometry is explanatory macro geometry, not manufacturer CAD. Pin order/polarity marker identifies this macro only. Actual die color uses retained temperature support, not measured thermography. The four-terminal adjustable macro must never be presented as a three-pin LM317/LM337. No measured PSRR, noise spectrum or ESR stability qualification exists.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            _index.Maximum=run.Samples.Count-1;
            _index.Value=_index.Maximum;
            _index.ValueChanged+=(s,e)=>Guard(Refresh);
            _component.SelectionChanged+=(s,e)=>Guard(Refresh);
            _component.ItemsSource=parts;
            _component.SelectedIndex=0;
        }
        private string Id => _component.SelectedItem as string??throw new ArgumentException("Select an actual pass regulator.");
        private int Index => Math.Clamp((int)Math.Round(_index.Value),1,_run.Samples.Count-1);
        private void Refresh()
        {
            if(_component.SelectedItem==null) return;
            var receipt=new LinearPassInterval(_run,Id,Index);
            _report.Text=receipt.Describe();
            var part=_run.Document.Components.Single(p=>p.Id==Id);
            _preview.SetAssembly(PhysicalAssemblyVisual.Body(part,_run,_run.Samples[Index],true),part.Span*1.2,"Actual accepted temperature; explanatory macro internals only, NOT manufacturer CAD/pinout or a measured thermal image.");
            _status.Text=Id+" / accepted endpoint "+Index+"; time "+receipt.End.ToString("G10",CultureInfo.InvariantCulture)+" s; complete run = "+_run.IsComplete;
        }
        private void History()
        {
            var rows=Enumerable.Range(1,_run.Samples.Count-1).Select(i=>new LinearPassInterval(_run,Id,i)).ToArray();
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            _report.Text="Actual retained signed linear regulator history / "+Id+"\n"+
                "Represented accepted intervals = "+rows.Length+"; complete run = "+_run.IsComplete+"\n"+
                "Actual terminal work = "+N(rows.Sum(p=>p.ActualTerminalWork))+" J\n"+
                "Thermal storage increment = "+N(rows.Sum(p=>p.ThermalIncrement))+" J\n"+
                "Signed ambient export = "+N(rows.Sum(p=>p.AmbientWork))+" J\n"+
                "Combined cumulative closure = "+N(rows.Sum(p=>p.CombinedClosure))+" J\n"+
                "Maximum absolute actual interval closure = "+N(rows.Max(p=>Math.Abs(p.CombinedClosure)))+" J\n"+
                "Actual junction range = "+N(rows.Min(p=>p.JunctionKelvin))+" .. "+N(rows.Max(p=>p.JunctionKelvin))+" K\n"+
                "Signed output range = "+N(rows.Min(p=>p.Output))+" .. "+N(rows.Max(p=>p.Output))+" V\n"+
                "Physical dissipative device heat is internal transfer into the junction reservoir, not an additional external loss. External capacitor storage, ESR/feedback/load heat belong to their own actual main components. Closure is not accuracy, hardware fidelity or manufacturer qualification.";
        }
        private void Save(string text)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName="actual-signed-linear-pass-history.csv",Filter="CSV (*.csv)|*.csv"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
        private void Add(Panel panel,string label,Action action)
        {
            var button=new Button {Content=label,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception ex) {_status.Text="Refused: "+ex.Message;}
        }
    }
}
