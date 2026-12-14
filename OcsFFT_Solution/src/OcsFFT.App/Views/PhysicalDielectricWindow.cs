using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhysicalDielectricWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _refinementPrior;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _path=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {Margin=new Thickness(4)};
        private readonly Slider _index=new Slider {Minimum=1,Maximum=1,Value=1,IsSnapToTickEnabled=true,TickFrequency=1,Margin=new Thickness(4)};
        private readonly TextBox _boundary=Input("");
        private readonly TextBox _frequency=Input("1000");
        private readonly TextBox _first=Input("1");
        private readonly TextBox _last=Input("1000000");
        private readonly TextBox _count=Input("61");
        private readonly CheckBox _electrothermal=new CheckBox {Content="LOCAL electrothermal feedback",IsChecked=true,Margin=new Thickness(4)};
        private readonly TextBox _terminations=new TextBox {AcceptsReturn=true,MinHeight=115,FontFamily=new FontFamily("Consolas"),Margin=new Thickness(4),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private readonly DielectricHistoryPlot _plot=new DielectricHistoryPlot();
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private DielectricHistory _history;
        private bool _refreshing;
        private string ComponentId => _component.SelectedItem as string??throw new ArgumentException("Select an actual component with retained dielectric physics.");
        private string PathId => _path.SelectedItem as string??throw new ArgumentException("Select an actual retained dielectric path.");
        private AssemblyComponent Component => _run.Document.Components.Single(c=>c.Id==ComponentId);
        private DielectricRelaxationPath Path => Component.Coupled.Dielectrics.Paths.Single(p=>p.Id==PathId);
        private int Index => Math.Clamp((int)Math.Round(_index.Value),1,_run.Samples.Count-1);
        public PhysicalDielectricWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun refinementPrior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _refinementPrior=refinementPrior;
            if(run.Samples.Count<2) throw new ArgumentException("Actual accepted dielectric trajectory required; initial states alone have no operating receipts.");
            var ids=run.Document.Components.Where(c=>c.Coupled?.Dielectrics!=null).Select(c=>c.Id).ToArray();
            if(ids.Length==0) throw new ArgumentException("No independently retained dielectric network in this accepted run. Explicitly add paths in the construction editor before running the actual main network.");
            Title="Actual dielectric displacement / absorption / thermal work";
            Width=1260;
            Height=850;
            MinWidth=900;
            MinHeight=580;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=350,Margin=new Thickness(5)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual work / local response report",Content=_report});
            tabs.Items.Add(new TabItem {Header="Actual accepted history",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Independent electrode / field representation",Content=_preview});
            root.Children.Add(tabs);
            Heading(settings,"Actual accepted component / retained path / endpoint");
            settings.Children.Add(_component);
            settings.Children.Add(_path);
            _index.Maximum=run.Samples.Count-1;
            _index.Value=_index.Maximum;
            settings.Children.Add(_index);
            Add(settings,"Inspect actual accepted path interval",Accepted);
            Add(settings,"Summarize actual field / thermal work",()=>_report.Text=History().Describe());
            Add(settings,"Inspect actual support / charge continuity",()=>_report.Text=new DielectricSupportAudit(_run,ComponentId,PathId).Describe());
            Add(settings,"Compare actual retained step-refinement pair",()=>_report.Text=Refinement().Describe());
            Add(settings,"Export actual retained refinement pairs…",()=>Save("actual-dielectric-refinement.csv",Refinement().Csv()));
            Add(settings,"Inspect original independent inputs / geometry",()=>_report.Text=DielectricEvidence.Describe(Component));
            Add(settings,"Export actual field / thermal history…",()=>Save("actual-dielectric-history.csv",History().Csv()));
            Add(settings,"Export actual dimensional domain witnesses…",()=>Save("actual-dielectric-domains.csv",new DielectricSupportAudit(_run,ComponentId,PathId).Csv()));
            Heading(settings,"Actual explicit pin boundary (semicolon-separated)");
            settings.Children.Add(_boundary);
            Add(settings,"Inspect actual boundary current decomposition",()=>_report.Text=Boundary().Describe());
            Add(settings,"Export actual boundary current history…",()=>Save("actual-dielectric-boundary.csv",Boundary().Csv()));
            Heading(settings,"Actual history scalar (Unknown is not zero)");
            settings.Children.Add(_quantity);
            Heading(settings,"Separate LOCAL added-path response");
            Field(settings,"Local frequency [Hz]",_frequency);
            settings.Children.Add(_electrothermal);
            Add(settings,"Inspect selected LOCAL path slopes",()=>_report.Text=Local().Describe());
            Add(settings,"Export selected matching LOCAL path…",()=>Save("local-dielectric-response.csv",Local().Csv()));
            Add(settings,"Export matching LOCAL added-network matrix…",()=>Save("local-dielectric-matrix.csv",Ports().Csv()));
            Add(settings,"Inspect full added-network port matrix",()=>_report.Text=Ports().Describe());
            Heading(settings,"LOCAL terminations: pin ; ohm/open ; source real ; imag");
            settings.Children.Add(_terminations);
            Add(settings,"Load explicit 50-ohm LOCAL example",DefaultTerminations);
            Add(settings,"Export matching LOCAL loaded port response…",()=>Save("local-dielectric-loaded.csv",Ports().Load(Terminations()).Csv()));
            Add(settings,"Solve explicitly terminated LOCAL added graph",()=>_report.Text=Ports().Load(Terminations()).Describe());
            Heading(settings,"Separate LOCAL path frequency sweep");
            Field(settings,"First [Hz]",_first);
            Field(settings,"Last [Hz]",_last);
            Field(settings,"Explicit log samples",_count);
            Add(settings,"Inspect LOCAL isothermal / electrothermal comparison",()=>_report.Text=Sweep().Describe());
            Add(settings,"Export matching LOCAL frequency sweep…",()=>Save("local-dielectric-frequency.csv",Sweep().Csv()));
            settings.Children.Add(new TextBlock {
                Text="The actual complete component currents already include these added paths. Path-only receipts are a decomposition, not extra power to sum again. Actual added current can be displacement or relaxation without a metallic short. Conductive leakage remains Unknown unless separately retained.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            settings.Children.Add(new TextBlock {
                Text="Copper/blue plates and bonds are independently retained explanatory geometry. Translucent dielectric color maps actual temperature across the declared thermal domain; dashed arrows indicate signed representative V/separation, not moving charge particles or an insulation rating. No breakdown/arc or certified safety is shown.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            settings.Children.Add(new TextBlock {
                Text="LOCAL results describe only the added dielectric network, not the original coil, gate, optotransistor or fuse. Normalized peak phasors are infinitesimal slopes at one accepted endpoint; they do not authorize finite-amplitude drive. Local controls never change MAIN wiring. Export recomputes from current fields/endpoint rather than exporting a stale cached local result.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            _component.SelectionChanged+=(s,e)=>Guard(SelectComponent);
            _path.SelectionChanged+=(s,e)=>Guard(SelectPath);
            _quantity.SelectionChanged+=(s,e)=>Guard(Plot);
            _index.ValueChanged+=(s,e)=>Guard(Accepted);
            _quantity.ItemsSource=DielectricHistoryPlot.Quantities;
            _quantity.SelectedIndex=0;
            _component.ItemsSource=ids;
            _component.SelectedIndex=0;
        }
        private void SelectComponent()
        {
            if(_refreshing||_component.SelectedItem==null) return;
            _refreshing=true;
            try
            {
                _history=null;
                _plot.Clear();
                _path.ItemsSource=Component.Coupled.Dielectrics.Paths.Select(p=>p.Id).ToArray();
                _path.SelectedIndex=0;
            }
            finally {_refreshing=false;}
            SelectPath();
        }
        private void SelectPath()
        {
            if(_refreshing||_path.SelectedItem==null) return;
            _history=null;
            _plot.Clear();
            _report.Clear();
            _boundary.Text=Path.PositivePin;
            DefaultTerminations();
            Accepted();
            Plot();
        }
        private DielectricRefinementComparison Refinement() => new DielectricRefinementComparison(_refinementPrior??throw new ArgumentException("Retain a same-document half-step run in the parent workbench first. This inspector never launches an extra solve."),_run,ComponentId,PathId);
        private DielectricBoundaryHistory Boundary() => new DielectricBoundaryHistory(_run,ComponentId,_boundary.Text.Split(';',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries));
        private DielectricHistory History() => _history??=new DielectricHistory(_run,ComponentId,PathId);
        private DielectricLocalResponse Local() => new DielectricLocalResponse(_run,ComponentId,PathId,Index,Number(_frequency.Text),_electrothermal.IsChecked==true);
        private DielectricNetworkPorts Ports() => new DielectricNetworkPorts(_run,ComponentId,Index,Number(_frequency.Text),_electrothermal.IsChecked==true);
        private DielectricFrequencySweep Sweep()
        {
            if(!int.TryParse(_count.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int count)) throw new ArgumentException("Explicit integer local log sample count required.");
            return new DielectricFrequencySweep(_run,ComponentId,PathId,Index,Number(_first.Text),Number(_last.Text),count);
        }
        private void Accepted()
        {
            if(_refreshing||_path.SelectedItem==null) return;
            _report.Text=new DielectricIntervalReceipt(_run,ComponentId,PathId,Index).Describe();
            var sample=_run.Samples[Index];
            _preview.SetAssembly(DielectricPackageVisual.IsolatedView(Component,_run,sample,PathId),Component.Span*1.2,"Actual retained plates and terminal geometry, accepted polarization/temperature and representative signed field. Not manufacturer CAD, spatial field integration or withstand certification.");
            _status.Text=ComponentId+" / "+PathId+" / accepted "+Index+" at "+sample.Seconds.ToString("G10",CultureInfo.InvariantCulture)+" s; run complete = "+_run.IsComplete;
        }
        private void Plot()
        {
            if(_refreshing||_path.SelectedItem==null||!(_quantity.SelectedItem is string quantity)) return;
            _plot.Set(History(),quantity);
        }
        private void DefaultTerminations()
        {
            if(_path.SelectedItem==null) return;
            _terminations.Text=string.Join("\n",Component.PinIds.Select(pin=>pin+" ; 50 ; "+(pin==Path.PositivePin?"1":"0")+" ; 0"));
        }
        private IReadOnlyList<DielectricLocalTermination> Terminations()
        {
            if(_terminations.Text.Length>8192) throw new ArgumentException("Bounded complete local termination text required.");
            var result=new List<DielectricLocalTermination>();
            foreach(string row in _terminations.Text.Replace("\r","").Split('\n'))
            {
                if(string.IsNullOrWhiteSpace(row)) continue;
                var fields=row.Split(';');
                if(fields.Length!=4) throw new ArgumentException("Every LOCAL termination row is existingPin ; positiveOhms/open ; realPeakVolts ; imaginaryPeakVolts.");
                double? resistance=string.Equals(fields[1].Trim(),"open",StringComparison.OrdinalIgnoreCase)?null:Number(fields[1]);
                result.Add(new DielectricLocalTermination(fields[0].Trim(),resistance,new Complex(Number(fields[2]),Number(fields[3]))));
            }
            return result.AsReadOnly();
        }
        private static TextBox Input(string text) => new TextBox {Text=text,Margin=new Thickness(4)};
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI number required.");
            return value;
        }
        private static void Heading(Panel panel,string text) => panel.Children.Add(new TextBlock {Text=text,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,12,4,4)});
        private static void Field(Panel panel,string text,Control field)
        {
            panel.Children.Add(new TextBlock {Text=text,Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap});
            panel.Children.Add(field);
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
        private void Save(string name,string text)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="CSV (*.csv)|*.csv|All files (*.*)|*.*"};
            if(dialog.ShowDialog(this)==true)
            {
                File.WriteAllText(dialog.FileName,text);
                _status.Text="Exported "+dialog.FileName;
            }
        }
    }
}
