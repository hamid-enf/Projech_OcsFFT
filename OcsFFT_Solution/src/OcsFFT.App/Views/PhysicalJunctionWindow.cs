using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhysicalJunctionWindow : Window
    {
        private readonly LabProject _project;
        private readonly ProjectPhysicalRun _run;
        private readonly ProjectPhysicalCompilation _compiled;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _minimum=Field("0");
        private readonly TextBox _maximum=Field("0.8");
        private readonly CheckBox _conductance=new CheckBox {Content="Plot actual differential terminal conductance",Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
        private readonly PhysicalJunctionPlot _plot=new PhysicalJunctionPlot();
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)};
        private PhysicalJunctionCharacterization _curve;
        private readonly ComboBox _branch=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _population=Field("0");
        private readonly Slider _sample=new Slider {Minimum=1,Maximum=1,Value=1,IsSnapToTickEnabled=true,TickFrequency=1,Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {Margin=new Thickness(4),ItemsSource=PhysicalJunctionHistoryPlot.Quantities,SelectedIndex=0};
        private readonly PhysicalJunctionHistoryPlot _historyPlot=new PhysicalJunctionHistoryPlot();
        private PhysicalJunctionDynamicHistory _history;
        private AssemblyComponent Component => _compiled.Assembly.Components.Single(c=>c.Id==(string)_component.SelectedItem);
        private InfrastructureBranch Branch => Component.Infrastructure.Branches.Single(b=>b.Id==(_branch.SelectedItem as string??Component.Infrastructure.Branches.First(b=>b.JunctionLaw!=null).Id));
        public PhysicalJunctionWindow(LabProject project,ProjectPhysicalRun run=null)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            _project=project;
            _run=run!=null&&run.Matches(project)?run:null;
            _compiled=_run?.Compilation??ProjectPhysicalCompiler.Compile(project);
            _compiled.RequireAssembly();
            Title="Actual independent junction conduction / polarity / evidence";
            Width=1160;
            Height=760;
            MinWidth=850;
            MinHeight=520;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(340)});
            root.Children.Add(grid);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Independent terminal characteristic",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Actual placed package / polarity",Content=_preview});
            tabs.Items.Add(new TabItem {Header="Actual accepted charge / carrier history",Content=_historyPlot});
            tabs.Items.Add(new TabItem {Header="Retained evidence / accepted work",Content=_report});
            grid.Children.Add(tabs);
            var settings=new StackPanel {Margin=new Thickness(6)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Grid.SetColumn(scroll,1);
            grid.Children.Add(scroll);
            Heading(settings,"Actual common-network junction component");
            settings.Children.Add(_component);
            settings.Children.Add(_branch);
            _branch.SelectionChanged+=(s,e)=>Guard(()=> {if(_branch.SelectedItem!=null) SelectBranch();});
            _component.SelectionChanged+=(s,e)=>Guard(SelectComponent);
            Heading(settings,"Explicit terminal voltage window / V");
            settings.Children.Add(_minimum);
            settings.Children.Add(_maximum);
            settings.Children.Add(_conductance);
            Heading(settings,"Explicit PIN fixed-population section / C");
            settings.Children.Add(_population);
            Heading(settings,"Actual accepted endpoint");
            _sample.Maximum=Math.Max(1,(_run?.Samples.Count??2)-1);
            _sample.Value=_sample.Maximum;
            settings.Children.Add(_sample);
            _sample.ValueChanged+=(s,e)=>Guard(ShowAccepted);
            settings.Children.Add(_quantity);
            _quantity.SelectionChanged+=(s,e)=>Guard(()=> {if(_history!=null) _historyPlot.Set(_history,(string)_quantity.SelectedItem);});
            AddButton(settings,"Inspect selected actual charge / population endpoint",ShowAccepted);
            AddButton(settings,"Plot actual accepted junction history",ShowHistory);
            AddButton(settings,"Export actual accepted dynamic history…",()=>Save("main-junction-dynamic.csv",History().Csv()));
            _conductance.Checked+=(s,e)=>Guard(Plot);
            _conductance.Unchecked+=(s,e)=>Guard(Plot);
            AddButton(settings,"Evaluate retained fixed-temperature law",Sample);
            AddButton(settings,"Review original exact coefficient evidence",Evidence);
            AddButton(settings,"Review accepted conduction power split",()=>_report.Text=PhysicalJunctionCharacterization.AcceptedHistory(_run??throw new ArgumentException("No matching accepted actual main run."),Component.Id,Branch.Id));
            AddButton(settings,"Export sampled actual terminal I/V…",()=>Save("retained-junction-curve.csv",(_curve??throw new ArgumentException("Evaluate a current actual characteristic first.")).Csv()));
            AddButton(settings,"Export independent coefficient evidence…",()=>Save("retained-junction-evidence.csv",EvidenceCsv()));
            settings.Children.Add(new TextBlock {Text="Anode/cathode identities come from original explicit pin names, never pin order or a body shape. Shared glass/plastic packages do not share electrical laws. Actual main wiring, source/load and temperature determine operation; an I/V curve is not a solved circuit.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            settings.Children.Add(new TextBlock {Text="Yellow curve segments use the retained mathematical continuation and are not calibrated physical forward/avalanche operation. Original depletion/diffusion charge, independent PIN population, separate RGB channels and stationary spectral collection are retained when explicitly defined. No absent physical law is filled from a shared package.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            settings.Children.Add(new TextBlock {Text="Junction electrical dissipation is not automatically emitted light or a spatial temperature. The package preview uses declared dimensions and explicit terminal coordinates, not an inferred die or unverified manufacturer CAD.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            _component.ItemsSource=_compiled.Assembly.Components.Where(c=>c.Infrastructure?.Branches.Any(b=>b.JunctionLaw!=null)==true).Select(c=>c.Id).ToArray();
            if(_component.Items.Count==0) throw new ArgumentException("No supported actual independent legacy junction was compiled in this main document. Other semiconductor macro families retain their own existing physical editors.");
            _component.SelectedIndex=0;
        }
        private void SelectComponent()
        {
            if(_component.SelectedItem==null) return;
            _curve=null;
            _history=null;
            _historyPlot.Clear();
            _branch.ItemsSource=Component.Infrastructure.Branches.Where(b=>b.JunctionLaw!=null).Select(b=>b.Id).ToArray();
            _branch.SelectedIndex=0;
        }
        private void SelectBranch()
        {
            _curve=null;
            _history=null;
            _historyPlot.Clear();
            var law=Branch.JunctionLaw;
            if(law.Model.Extension!=null)
            {
                _minimum.Text=N(law.Model.Extension.MinimumVoltage.Typ);
                _maximum.Text=N(law.Model.Extension.MaximumVoltage.Typ);
            }
            else
            {
                _minimum.Text="0";
                _maximum.Text="0.8";
            }
            if(law.DiffusionLaw!=null) _maximum.Text=N(law.DiffusionLaw.AcceptedForwardCeiling);
            var body=JunctionBody(null);
            var marker=PotentiometerVisual.Material(Color.FromRgb(225,190,80));
            var cathode=Component.Infrastructure.Nodes.Single(n=>n.Id==Branch.Negative);
            var k=Component.LocalEnd(cathode.Pin);
            PotentiometerVisual.Add(body,PotentiometerVisual.Box(k.X,k.Y,k.Z,.0006,.0006,.0006),marker);
            _preview.SetAssembly(body,Component.Span*1.4,"Actual declared independent body/lead dimensions. Gold terminal marker is the explicit cathode pin, not a fabricated internal die. Geometry does not select Is/n/Rs/breakdown behavior.");
            Evidence();
        }
        private void Sample()
        {
            _curve=PhysicalJunctionCharacterization.Sample(Branch,Number(_minimum.Text),Number(_maximum.Text),population:Branch.JunctionLaw.PinLaw==null?null:Number(_population.Text));
            Plot();
            _report.Text=_curve.Describe();
        }
        private Model3DGroup JunctionBody(PhysicalAssemblySnapshot sample)
        {
            var owner=_compiled.ComponentOwners[Component.Id];
            var actual=_project.Graph.Component(owner);
            var footprint=PartLibrary.Resolve(actual,_project.Values).Footprint;
            return RetainedJunctionConstructionVisual.Create(Component,footprint,sample,true);
        }
        private PhysicalJunctionDynamicHistory History()
        {
            if(_run==null) throw new ArgumentException("No matching actual accepted common-network trajectory.");
            return new PhysicalJunctionDynamicHistory(_run.Run,Component.Id,Branch.Id);
        }
        private void ShowHistory()
        {
            _history=History();
            _historyPlot.Set(_history,(string)_quantity.SelectedItem);
            _report.Text=_history.Describe();
        }
        private void ShowAccepted()
        {
            if(_component.SelectedItem==null||_branch.SelectedItem==null) return;
            if(_run==null||_run.Samples.Count<2) throw new ArgumentException("Run the actual wired main network through at least one accepted interval before inspecting state/current receipts.");
            int index=Math.Clamp((int)_sample.Value,1,_run.Samples.Count-1);
            var sample=_run.Run.Samples[index];
            var point=new PhysicalJunctionDynamicState(Component,Branch,_run.Run.Samples[index-1],sample);
            _report.Text=point.Describe();
            if(Branch.JunctionLaw.PinLaw!=null) _population.Text=N(point.Charge.Value);
            _preview.SetAssembly(JunctionBody(sample),Component.Span*1.8,"Actual declared envelope and original pin identities. Exterior bars indicate signed-current log magnitude and declared PIN population fraction. They are not die geometry, carrier density, luminous flux or a spatial field solution.");
        }
        private void Plot()
        {
            if(_curve!=null) _plot.Set(_curve,_conductance.IsChecked==true);
        }
        private void Evidence()
        {
            var law=Branch.JunctionLaw;
            var text=new System.Text.StringBuilder(Branch.Origin+"\n"+law.Basis+"\n");
            text.Append("Actual junction temperature: ").Append(N(law.Kelvin)).Append(" K; Is reference temperature: ").Append(N(law.ReferenceKelvin)).AppendLine(" K");
            foreach(var coefficient in law.Coefficients())
            {
                text.Append(coefficient.Name).Append(" = ").Append(N(coefficient.Selected)).Append(' ').AppendLine(coefficient.Unit);
                text.Append("  original bounds ").Append(N(coefficient.Minimum)).Append("..").AppendLine(N(coefficient.Maximum));
                text.Append("  ").Append(coefficient.Source).Append(" | ").Append(coefficient.Reference).Append(" | ").Append(coefficient.Page).Append(" | ").AppendLine(coefficient.Revision);
            }
            if(law.Dynamics!=null) text.AppendLine(law.Dynamics.Describe());
            text.AppendLine("No shared package-to-electrical lookup is performed. These are retained input evidence labels, not newly verified manufacturer values. Unknown physical/optical/charge parameters are not filled from unrelated parts.");
            _report.Text=text.ToString();
        }
        private string EvidenceCsv()
        {
            var text=new System.Text.StringBuilder("origin,name,unit,min,selected,max,source,reference,page,revision,uncertainty_percent\n");
            foreach(var p in Branch.JunctionLaw.Coefficients())
                text.Append(Q(Branch.Origin)).Append(',').Append(Q(p.Name)).Append(',').Append(Q(p.Unit)).Append(',').Append(N(p.Minimum)).Append(',').Append(N(p.Selected)).Append(',').Append(N(p.Maximum)).Append(',').Append(p.Source).Append(',').Append(Q(p.Reference)).Append(',').Append(Q(p.Page)).Append(',').Append(Q(p.Revision)).Append(',').Append(p.UncertaintyPercent.HasValue?N(p.UncertaintyPercent.Value):"").AppendLine();
            return text.ToString();
        }
        private void Save(string name,string text)
        {
            var file=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="CSV (*.csv)|*.csv"};
            if(file.ShowDialog(this)==true) File.WriteAllText(file.FileName,text);
        }
        private void AddButton(Panel parent,string label,Action action)
        {
            var button=new Button {Content=label,Padding=new Thickness(5),Margin=new Thickness(4)};
            button.Click+=(s,e)=>Guard(action);
            parent.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception ex) {_status.Text="Actual junction inspection refused: "+ex.Message;}
        }
        private static TextBox Field(string text) => new TextBox {Text=text,Margin=new Thickness(4)};
        private static void Heading(Panel parent,string label) => parent.Children.Add(new TextBlock {Text=label,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,10,4,4)});
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture voltage required.");
            return value;
        }
        private static string Q(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
