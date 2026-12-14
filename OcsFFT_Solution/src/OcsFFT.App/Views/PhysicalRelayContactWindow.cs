using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhysicalRelayContactWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _coarse;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {Margin=new Thickness(4)};
        private readonly Slider _index=new Slider {Minimum=1,Maximum=1,Value=1,IsSnapToTickEnabled=true,TickFrequency=1,Margin=new Thickness(4)};
        private readonly TextBox _pressureThreshold=Input("0");
        private readonly TextBox _frequency=Input("1");
        private readonly TextBox _coilVoltage=Input("12");
        private readonly TextBox _coilResistance=Input("10");
        private readonly TextBox _contactVoltage=Input("5");
        private readonly TextBox _contactResistance=Input("1");
        private readonly TextBox _noLoad=Input("100");
        private readonly TextBox _ncLoad=Input("150");
        private readonly TextBox _ambient=Input("298.15");
        private readonly TextBox _samples=Input("81");
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly RelayContactHistoryPlot _plot=new RelayContactHistoryPlot();
        private readonly CheckBox _contactsOnly=new CheckBox {Content="Focus on retained contact leaves only",Margin=new Thickness(4)};
        private RelayContactHistory _history;
        private string ComponentId => _component.SelectedItem as string??throw new ArgumentException("Select an actual compliant pressure-contact relay.");
        private AssemblyComponent Component => _run.Document.Components.Single(p=>p.Id==ComponentId);
        private int Index => Math.Clamp((int)Math.Round(_index.Value),1,_run.Samples.Count-1);
        public PhysicalRelayContactWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun coarse=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _coarse=coarse;
            if(run.Samples.Count<2) throw new ArgumentException("Actual accepted relay trajectory required; initial states alone have no operating current/work.");
            var ids=run.Document.Components.Where(p=>p.Coupled?.RelayContacts!=null).Select(p=>p.Id).ToArray();
            if(ids.Length==0) throw new ArgumentException("No retained compliant relay in this run. Explicitly enable its pressure/thermal construction and rerun the actual network first.");
            Title="Actual compliant relay contacts / mechanical and thermal work";
            Width=1240;
            Height=850;
            MinWidth=900;
            MinHeight=570;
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
            tabs.Items.Add(new TabItem {Header="Actual contact / energy report",Content=_report});
            tabs.Items.Add(new TabItem {Header="Actual represented history",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Actual moving contact geometry",Content=_preview});
            root.Children.Add(tabs);
            Heading(settings,"Actual relay / accepted endpoint");
            settings.Children.Add(_component);
            _index.Maximum=run.Samples.Count-1;
            _index.Value=_index.Maximum;
            settings.Children.Add(_index);
            Add(settings,"Inspect actual contact/thermal interval",Accepted);
            Add(settings,"Summarize actual retained work history",()=>_report.Text=History().Describe());
            Add(settings,"Inspect actual dimensional support / passivity",()=>_report.Text=new RelayContactSupportAudit(_run,ComponentId).Describe());
            Add(settings,"Inspect original independent evidence",()=>_report.Text=RelayContactEvidence.Describe(Component));
            Field(settings,"Report-only normal-force threshold [N]",_pressureThreshold);
            Add(settings,"Inspect represented touch/pressure transitions",()=>_report.Text=Transitions().Describe());
            Add(settings,"Inspect actual per-node thermal exchange",()=>_report.Text=new RelayThermalNodeLedger(_run,ComponentId).Describe());
            Add(settings,"Export actual per-node thermal work…",()=>Save("actual-relay-thermal-nodes.csv",new RelayThermalNodeLedger(_run,ComponentId).Csv()));
            Add(settings,"Export actual contact geometry / state…",()=>Save("actual-relay-contact-geometry.csv",new RelayContactGeometrySnapshot(Component,_run,_run.Samples[Index]).Csv()));
            Add(settings,"Inspect complete core + dielectric energy",()=>_report.Text=new RelayCompleteEnergyLedger(_run,ComponentId).Describe());
            Add(settings,"Inspect actual same-document refinement",()=>_report.Text=Refinement().Describe());
            Add(settings,"Export actual interval history…",()=>Save("actual-relay-pressure-history.csv",History().Csv()));
            Add(settings,"Export actual support witnesses…",()=>Save("actual-relay-support.csv",new RelayContactSupportAudit(_run,ComponentId).Csv()));
            Add(settings,"Export represented contact transitions…",()=>Save("actual-relay-transitions.csv",Transitions().Csv()));
            Add(settings,"Export actual refinement pairs…",()=>Save("actual-relay-refinement.csv",Refinement().Csv()));
            Heading(settings,"Actual represented history quantity");
            settings.Children.Add(_quantity);
            settings.Children.Add(_contactsOnly);
            Heading(settings,"Separate LOCAL frozen-mechanism thermal slopes");
            Field(settings,"Local frequency [Hz]",_frequency);
            Add(settings,"Inspect LOCAL electrothermal response",()=>_report.Text=Thermal().Describe());
            Add(settings,"Export matching LOCAL response…",()=>Save("local-relay-thermal-response.csv",Thermal().Csv()));
            Heading(settings,"Explicit LOCAL source/load assumptions");
            Field(settings,"Coil source EMF [V]",_coilVoltage);
            Field(settings,"Coil source resistance [ohm]",_coilResistance);
            Field(settings,"Contact supply EMF [V]",_contactVoltage);
            Field(settings,"Contact source resistance [ohm]",_contactResistance);
            Field(settings,"NO load [ohm]",_noLoad);
            Field(settings,"NC load [ohm]",_ncLoad);
            Field(settings,"Local ambient [K]",_ambient);
            Field(settings,"Static force-section samples",_samples);
            Add(settings,"Inspect LOCAL static force section",()=>_report.Text=Section().Describe());
            Add(settings,"Export matching LOCAL force section…",()=>Save("local-relay-force-section.csv",Section().Csv()));
            Add(settings,"Export matching LOCAL thermal candidate…",()=>Save("local-relay-thermal-candidate.csv",Equilibrium().Csv()));
            Add(settings,"Find LOCAL conditional thermal candidate",()=>_report.Text=Equilibrium().Describe());
            settings.Children.Add(new TextBlock {
                Text="Actual contacts follow compression and normal force, not the compatibility operated flag. Leaf tips stop at their actual fixed pad while the retained compliant leaf deflects. Gold contact pads indicate positive compressive force; temperature colors use declared model support, not measured thermography. Exterior force bars appear only with actual accepted evidence.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            settings.Children.Add(new TextBlock {
                Text="Internal coil turns and layout are explanatory retained geometry, not manufacturer CAD. Motion/temperature comes from the same actual node/state run. No prescribed bounce pulse train, arc, welding or damage is animated. Current and work are unavailable at initialization, never fabricated as zero.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            settings.Children.Add(new TextBlock {
                Text="LOCAL analyses freeze the explicitly stated mechanical/thermal boundaries. They do not change MAIN sources, loads, contact forces, temperatures or history, and they do not certify pickup, bounce, stability or lifetime. Exports recompute current fields/endpoint so an old cached LOCAL response cannot masquerade as a matching result.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            _component.SelectionChanged+=(s,e)=>Guard(SelectComponent);
            _index.ValueChanged+=(s,e)=>Guard(Accepted);
            _quantity.SelectionChanged+=(s,e)=>Guard(Plot);
            _contactsOnly.Checked+=(s,e)=>Guard(Preview);
            _contactsOnly.Unchecked+=(s,e)=>Guard(Preview);
            _quantity.ItemsSource=RelayContactHistoryPlot.Quantities;
            _quantity.SelectedIndex=0;
            _component.ItemsSource=ids;
            _component.SelectedIndex=0;
        }
        private RelayContactTransitionLedger Transitions() => new RelayContactTransitionLedger(_run,ComponentId,Number(_pressureThreshold.Text));
        private RelayContactHistory History() => _history??=new RelayContactHistory(_run,ComponentId);
        private RelayThermalResponse Thermal() => new RelayThermalResponse(_run,ComponentId,Index,Number(_frequency.Text));
        private RelayContactRefinement Refinement() => new RelayContactRefinement(_coarse??throw new ArgumentException("Retain a same-document half-step pair in the parent workbench first; this inspector never starts a solve."),_run,ComponentId);
        private RelayStaticForceSection Section()
        {
            if(!int.TryParse(_samples.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int count)) throw new ArgumentException("Explicit integer local section sample count required.");
            return new RelayStaticForceSection(_run,ComponentId,Index,Number(_coilVoltage.Text),Number(_coilResistance.Text),count);
        }
        private RelayThermalEquilibrium Equilibrium() => new RelayThermalEquilibrium(_run,ComponentId,Index,Number(_coilVoltage.Text),Number(_coilResistance.Text),Number(_contactVoltage.Text),Number(_contactResistance.Text),Number(_noLoad.Text),Number(_ncLoad.Text),Number(_ambient.Text));
        private void SelectComponent()
        {
            if(_component.SelectedItem==null) return;
            _history=null;
            _plot.Clear();
            _report.Clear();
            Accepted();
            Plot();
        }
        private void Accepted()
        {
            if(_component.SelectedItem==null) return;
            _report.Text=new RelayContactInterval(_run,ComponentId,Index).Describe();
            _status.Text=ComponentId+" / actual accepted "+Index+" at "+_run.Samples[Index].Seconds.ToString("G10",CultureInfo.InvariantCulture)+" s; complete run = "+_run.IsComplete;
            Preview();
        }
        private void Preview()
        {
            if(_component.SelectedItem==null) return;
            var body=RelayPressureContactVisual.Create(Component,_run,_run.Samples[Index],true,_contactsOnly.IsChecked==true);
            _preview.SetAssembly(body,Component.Span*(_contactsOnly.IsChecked==true ? .55:1.2),"Actual retained geometry and accepted displacement/temperature/force; explanatory coil turns. No CAD, contact arc, wear or switching qualification is inferred.");
        }
        private void Plot()
        {
            if(_component.SelectedItem==null||!(_quantity.SelectedItem is string quantity)) return;
            _plot.Set(History(),quantity);
        }
        private static TextBox Input(string text) => new TextBox {Text=text,Margin=new Thickness(4)};
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI number required.");
            return value;
        }
        private static void Heading(Panel panel,string text) => panel.Children.Add(new TextBlock {Text=text,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,12,4,4),TextWrapping=TextWrapping.Wrap});
        private static void Field(Panel panel,string text,Control field)
        {
            panel.Children.Add(new TextBlock {Text=text,Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap});
            panel.Children.Add(field);
        }
        private void Add(Panel panel,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(5)};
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
