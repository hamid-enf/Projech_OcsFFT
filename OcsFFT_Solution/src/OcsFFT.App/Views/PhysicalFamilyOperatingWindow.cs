using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhysicalFamilyOperatingWindow : Window
    {
        private readonly LabProject _project;
        private readonly ProjectPhysicalRun _run;
        private readonly TextBox _search=new TextBox {Margin=new Thickness(4)};
        private readonly ComboBox _family=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly Slider _sample=new Slider {Minimum=0,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(4)};
        private readonly CheckBox _cutaway=new CheckBox {Content="Show retained construction cutaway",Margin=new Thickness(4),IsChecked=false};
        private readonly CheckBox _terminalMarkers=new CheckBox {Content="Show actual current / pin endpoint markers",Margin=new Thickness(4),IsChecked=true};
        private readonly TextBox _report=Report();
        private readonly TextBox _stateTable=Report();
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly ComboBox _quantity=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _historyTable=Report();
        private readonly TextBox _first=new TextBox {Text="0",Margin=new Thickness(4)};
        private readonly TextBox _last=new TextBox {Margin=new Thickness(4)};
        private bool _refreshing;
        private AssemblyComponent Component => _run.Run.Document.Components.Single(c=>c.Id==((string)_component.SelectedItem??throw new ArgumentException("Select an actual placed physical component.")));
        private int Index => Math.Clamp((int)_sample.Value,0,_run.Samples.Count-1);
        public PhysicalFamilyOperatingWindow(LabProject project,ProjectPhysicalRun run)
        {
            if(project==null||run==null||!run.Matches(project)) throw new ArgumentException("Matching authoritative main document and actual accepted run required.");
            _project=project;
            _run=run;
            Title="Actual shared-network physical family states / terminals / geometry";
            Width=1300;
            Height=800;
            MinWidth=900;
            MinHeight=540;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=335,Margin=new Thickness(6)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual geometry / moving state",Content=_preview});
            tabs.Items.Add(new TabItem {Header="Operating interpretation",Content=_report});
            tabs.Items.Add(new TabItem {Header="Actual terminal / state table",Content=_stateTable});
            tabs.Items.Add(new TabItem {Header="Accepted quantity history",Content=_historyTable});
            root.Children.Add(tabs);
            Heading(settings,"Search actual components / stable identity");
            settings.Children.Add(_search);
            settings.Children.Add(_family);
            settings.Children.Add(_component);
            _family.ItemsSource=new[] {"All actual families"}.Concat(run.Run.Document.Components.Select(c=>c.FamilyName).Distinct(StringComparer.Ordinal).OrderBy(s=>s,StringComparer.Ordinal)).ToArray();
            _family.SelectedIndex=0;
            _search.TextChanged+=(s,e)=>Guard(Filter);
            _family.SelectionChanged+=(s,e)=>Guard(Filter);
            _component.SelectionChanged+=(s,e)=>Guard(SelectComponent);
            Heading(settings,"Actual accepted endpoint (not a new solve)");
            _sample.Maximum=run.Samples.Count-1;
            _sample.Value=_sample.Maximum;
            settings.Children.Add(_sample);
            _sample.ValueChanged+=(s,e)=>Guard(Refresh);
            AddButton(settings,"Initial prescribed fields only",()=>_sample.Value=0);
            AddButton(settings,"Previous actual endpoint",()=>_sample.Value=Math.Max(0,Index-1));
            AddButton(settings,"Next actual endpoint",()=>_sample.Value=Math.Min(_run.Samples.Count-1,Index+1));
            settings.Children.Add(_cutaway);
            settings.Children.Add(_terminalMarkers);
            _cutaway.Checked+=(s,e)=>Guard(Refresh);
            _cutaway.Unchecked+=(s,e)=>Guard(Refresh);
            _terminalMarkers.Checked+=(s,e)=>Guard(Refresh);
            _terminalMarkers.Unchecked+=(s,e)=>Guard(Refresh);
            Heading(settings,"Accepted observation history / exact key");
            settings.Children.Add(_quantity);
            _quantity.SelectionChanged+=(s,e)=>Guard(ShowHistory);
            Heading(settings,"Explicit accepted endpoint window / s");
            _last.Text=N(run.Samples.Last().Seconds);
            settings.Children.Add(_first);
            settings.Children.Add(_last);
            AddButton(settings,"Inspect exact accepted quantity window",ShowHistory);
            AddButton(settings,"Export selected endpoint inventory…",()=>Save("main-family-accepted-endpoint.csv",Snapshot().Csv()));
            AddButton(settings,"Inspect actual committed hybrid / digital memory",()=>_report.Text=new PhysicalFamilyMemorySnapshot(_run.Run,Component.Id,Index).Describe());
            AddButton(settings,"Export actual committed memory…",()=>Save("main-family-committed-memory.csv",new PhysicalFamilyMemorySnapshot(_run.Run,Component.Id,Index).Csv()));
            AddButton(settings,"Export selected accepted observation window…",()=>Save("main-family-observation.csv",HistoryCsv()));
            AddButton(settings,"Export actual construction / input ledger…",()=>Save("main-physical-construction.csv",AssemblyConstructionLedger.Csv(run.Run.Document)));
            settings.Children.Add(new TextBlock {Text="Blue/amber terminal markers distinguish signed current into/out of the actual component. Marker size is a logarithmic display scale, not conductor cross-section, light emission, temperature or a safety limit. Initial endpoints have no fabricated current.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            settings.Children.Add(new TextBlock {Text="This window inspects every existing shared-network family with its own retained model and package. It does not insert fixture sources/loads, force outputs, replace manufacturer parameters, claim unsupported model laws or run another simulation.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            Filter();
        }
        private PhysicalFamilyOperatingSnapshot Snapshot() => new PhysicalFamilyOperatingSnapshot(_run.Run,Component.Id,Index);
        private void Filter()
        {
            if(_refreshing) return;
            string previous=_component.SelectedItem as string;
            string family=_family.SelectedItem as string;
            string[] words=(_search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var components=_run.Run.Document.Components.Where(c=>(family==null||family=="All actual families"||c.FamilyName==family)&&words.All(w=>(c.Id+" "+c.FamilyName+" "+DescribeOwner(c.Id)).Contains(w,StringComparison.OrdinalIgnoreCase))).Select(c=>c.Id).ToArray();
            _refreshing=true;
            try
            {
                _component.ItemsSource=components;
                _component.SelectedItem=components.Contains(previous)?previous:components.FirstOrDefault();
            }
            finally {_refreshing=false;}
            if(components.Length>0) SelectComponent();
            else _status.Text="No actual component matches this family/search. No placeholder or catalog-only behavior is inserted.";
        }
        private string DescribeOwner(string solver)
        {
            return _run.Compilation.ComponentOwners.TryGetValue(solver,out var owner)?owner.Value:"derived physical copper / bench";
        }
        private void SelectComponent()
        {
            if(_refreshing||_component.SelectedItem==null) return;
            string prefix=Component.Id+".";
            var keys=_run.Run.Samples.Skip(1).SelectMany(s=>s.Observations.Keys.Where(k=>k.StartsWith(prefix,StringComparison.Ordinal))).Distinct(StringComparer.Ordinal).Select(k=>k.Substring(prefix.Length)).OrderBy(k=>k,StringComparer.Ordinal).ToArray();
            _quantity.ItemsSource=keys;
            _quantity.SelectedIndex=keys.Length>0?0:-1;
            Refresh();
        }
        private void Refresh()
        {
            if(_refreshing||_component.SelectedItem==null) return;
            var snapshot=Snapshot();
            _report.Text=snapshot.Describe();
            var text=new StringBuilder("ACTUAL MAIN OWNER: "+DescribeOwner(Component.Id)+"\n");
            text.AppendLine("PIN                    NODE                       V             INTO A             WORLD X/Y/Z m");
            foreach(var terminal in snapshot.Terminals)
                text.Append(terminal.Pin.PadRight(23)).Append(terminal.Node.PadRight(25)).Append(N(terminal.Volts)).Append(" | ").Append(terminal.IntoComponentAmps.HasValue?N(terminal.IntoComponentAmps.Value):"unavailable initial").Append(" | ").Append(N(terminal.WorldEndpoint.X)).Append(", ").Append(N(terminal.WorldEndpoint.Y)).Append(", ").AppendLine(N(terminal.WorldEndpoint.Z));
            text.AppendLine("\nSOLVED STATE             VALUE / UNIT                 DECLARED DOMAIN / HEADROOM");
            foreach(var state in snapshot.States)
                text.Append(state.Key).Append(" | ").Append(N(state.Value)).Append(' ').Append(state.Unit).Append(" | [").Append(N(state.Minimum)).Append(", ").Append(N(state.Maximum)).Append("] | ").AppendLine(N(state.Headroom));
            _stateTable.Text=text.ToString();
            var body=Body();
            if(_terminalMarkers.IsChecked==true) Markers(body,snapshot);
            _preview.SetAssembly(body,Component.Span*1.8,DescribeOwner(Component.Id)+" | "+snapshot.Family+" | accepted t="+N(snapshot.Seconds)+" s. Original pin/package geometry and actual accepted moving states; no new physical solve.");
            _status.Text=(_run.IsComplete?"Complete finite record":"ACCEPTED PREFIX ONLY")+" | endpoint "+Index+" / "+(_run.Samples.Count-1)+" | t="+N(snapshot.Seconds)+" s | KCL "+(snapshot.KclResidual.HasValue?N(snapshot.KclResidual.Value)+" A":"unavailable at initial endpoint");
        }
        private Model3DGroup Body()
        {
            var part=Component;
            var sample=_run.Run.Samples[Index];
            if(part.Infrastructure?.Branches.Any(b=>b.JunctionLaw!=null)==true&&_run.Compilation.ComponentOwners.TryGetValue(part.Id,out var owner))
            {
                var actual=_project.Graph.Component(owner);
                return RetainedJunctionConstructionVisual.Create(part,PartLibrary.Resolve(actual,_project.Values).Footprint,sample,_cutaway.IsChecked==true);
            }
            if(part.Infrastructure?.MutualFields.Count>0) return RetainedMutualFieldVisual.Create(part,sample,_cutaway.IsChecked==true);
            return PhysicalAssemblyVisual.Body(part,_run.Run,sample,_cutaway.IsChecked==true);
        }
        private static void Markers(Model3DGroup body,PhysicalFamilyOperatingSnapshot state)
        {
            foreach(var terminal in state.Terminals)
            {
                double current=terminal.IntoComponentAmps??0;
                double scale=terminal.IntoComponentAmps.HasValue?1+Math.Clamp(Math.Log10(1+Math.Abs(current)/1e-6),0,5)*.15:1;
                var color=!terminal.IntoComponentAmps.HasValue?Color.FromRgb(135,142,151):current>=0?Color.FromRgb(73,166,218):Color.FromRgb(224,177,75);
                var material=PotentiometerVisual.Material(color);
                var point=terminal.LocalEndpoint;
                double size=.0005*scale;
                PotentiometerVisual.Add(body,PotentiometerVisual.Box(point.X,point.Y,point.Z,size,size,size),material);
            }
        }
        private IEnumerable<(double seconds,double value,string unit)> Window()
        {
            if(!double.TryParse(_first.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double first)||!double.TryParse(_last.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double last)||!double.IsFinite(first)||!double.IsFinite(last)||first<0||first>last||last>_run.Samples.Last().Seconds)
                throw new ArgumentException("Finite increasing window inside the actual accepted record required.");
            string key=Component.Id+"."+((string)_quantity.SelectedItem??throw new ArgumentException("Choose an actual accepted observation key."));
            foreach(var sample in _run.Run.Samples.Where(s=>s.HasIntervalReceipt&&s.Seconds>=first&&s.Seconds<=last))
            {
                if(!sample.Observations.TryGetValue(key,out var quantity)) throw new ArgumentException("Actual selected quantity is absent on part of this window; no zero substitution or incomplete export.");
                yield return (sample.Seconds,quantity.Value,quantity.Unit);
            }
        }
        private void ShowHistory()
        {
            if(_refreshing||_component.SelectedItem==null||_quantity.SelectedItem==null) return;
            var rows=Window().ToArray();
            var text=new StringBuilder(_run.IsComplete?"COMPLETE finite accepted history\n":"ACCEPTED PREFIX ONLY\n");
            text.Append(Component.Id).Append('.').AppendLine((string)_quantity.SelectedItem);
            if(rows.Length==0) throw new ArgumentException("No accepted interval endpoints in the selected window.");
            text.Append("Actual endpoints: ").Append(rows.Length).Append(" | represented range ").Append(N(rows.Min(p=>p.value))).Append("..").Append(N(rows.Max(p=>p.value))).Append(' ').AppendLine(rows[0].unit);
            text.AppendLine("This table is an endpoint inventory. No interpolation, peak certification, sample-rate conversion, integration of untyped quantities or localized event timing is asserted.");
            foreach(var row in rows.Take(4096)) text.Append(N(row.seconds)).Append(" s | ").Append(N(row.value)).Append(' ').AppendLine(row.unit);
            if(rows.Length>4096) text.AppendLine("Display limited to 4096 endpoints; export retains the complete selected accepted window.");
            _historyTable.Text=text.ToString();
        }
        private string HistoryCsv()
        {
            var rows=Window().ToArray();
            if(rows.Length==0) throw new ArgumentException("No actual accepted endpoint in window.");
            var text=new StringBuilder("# "+(_run.IsComplete?"Complete finite record":"Accepted prefix only")+"; selected endpoint inventory, not continuous-time interpolation\n");
            text.Append("# MAIN SHA-256: ").AppendLine(_run.DocumentFingerprint);
            text.AppendLine("main_owner,solver_component,family,key,time_s,value,unit");
            foreach(var row in rows)
                text.Append(Q(DescribeOwner(Component.Id))).Append(',').Append(Q(Component.Id)).Append(',').Append(Q(Component.FamilyName)).Append(',').Append(Q((string)_quantity.SelectedItem)).Append(',').Append(N(row.seconds)).Append(',').Append(N(row.value)).Append(',').Append(Q(row.unit)).AppendLine();
            return text.ToString();
        }
        private void Save(string name,string text)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="CSV (*.csv)|*.csv"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception ex) {_status.Text="Actual family inspection refused: "+ex.Message;}
        }
        private void AddButton(Panel parent,string text,Action action)
        {
            var button=new Button {Content=text,Padding=new Thickness(5),Margin=new Thickness(4)};
            button.Click+=(s,e)=>Guard(action);
            parent.Children.Add(button);
        }
        private static TextBox Report() => new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
        private static void Heading(Panel panel,string label) => panel.Children.Add(new TextBlock {Text=label,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,9,4,4)});
        private static string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
        private static string Q(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
    }
}
