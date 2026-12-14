using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class AssemblyPartChoice
    {
        public AssemblyAnalogVariant Variant { get; }
        public AssemblyPartChoice(AssemblyAnalogVariant variant) {Variant=variant;Name=variant.Name;}
        public string Name { get; }
        public AssemblyAnalogFamily? Analog { get; }
        public AssemblyPartChoice(AssemblyAnalogFamily kind) {Analog=kind;Name="Physical analog · "+kind;}
        public AssemblyPrimitive? Primitive { get; }
        public InstrumentedFamily? Instrumented { get; }
        public CoupledDeviceFamily? Coupled { get; }
        public AssemblyPartChoice(AssemblyPrimitive kind) {Primitive=kind;Name="Primitive · "+kind;}
        public AssemblyPartChoice(InstrumentedFamily kind) {Instrumented=kind;Name=InstrumentedIdentity.Description(kind);}
        public AssemblyPartChoice(CoupledDeviceFamily kind) {Coupled=kind;Name="Coupled physical · "+kind;}
    }
    internal sealed class AssemblyTerminalDraft
    {
        public string Pin { get; set; }
        public string Node { get; set; }
        public string InitialVoltsForNewNode { get; set; }
    }
    internal sealed class AssemblyPartEditorWindow : Window
    {
        private readonly PhysicalAssemblyDocument _before;
        private readonly ComboBox _family=new ComboBox {DisplayMemberPath="Name",MinWidth=360,Margin=new Thickness(4)};
        private readonly TextBox _query=new TextBox {Width=180,Margin=new Thickness(4)};
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly ObservableCollection<AssemblyTerminalDraft> _terminals=new ObservableCollection<AssemblyTerminalDraft>();
        private readonly DataGrid _mapping=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,MinHeight=180};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly TextBlock _meaning=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly List<AssemblyPartChoice> _choices=new List<AssemblyPartChoice>();
        public PhysicalAssemblyDocument Result { get; private set; }
        public AssemblyPartEditorWindow(PhysicalAssemblyDocument before)
        {
            _before=before??throw new ArgumentNullException(nameof(before));
            Title="Place independent construction · explicit physical terminal mapping";
            Width=850;
            Height=900;
            MinWidth=680;
            MinHeight=650;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            foreach(var variant in AssemblyAnalogVariantLibrary.All) _choices.Add(new AssemblyPartChoice(variant));
            foreach(var kind in Enum.GetValues<AssemblyPrimitive>()) _choices.Add(new AssemblyPartChoice(kind));
            foreach(var kind in Enum.GetValues<InstrumentedFamily>()) _choices.Add(new AssemblyPartChoice(kind));
            foreach(var kind in Enum.GetValues<CoupledDeviceFamily>()) _choices.Add(new AssemblyPartChoice(kind));
            var root=new DockPanel {Margin=new Thickness(12)};
            var bottom=new StackPanel();
            var actions=new WrapPanel();
            var add=new Button {Content="Place and bind every explicit terminal",Margin=new Thickness(4),Padding=new Thickness(8)};
            var cancel=new Button {Content="Cancel",IsCancel=true,Margin=new Thickness(4)};
            actions.Children.Add(add);
            actions.Children.Add(cancel);
            bottom.Children.Add(actions);
            bottom.Children.Add(_status);
            DockPanel.SetDock(bottom,Dock.Bottom);
            root.Children.Add(bottom);
            var form=new StackPanel();
            form.Children.Add(new TextBlock {Text="Placement never infers wiring. Enter an existing node identity or explicitly create a new node with initial potential. New isolated islands may be structurally valid but unsolvable until wired; no source or ground is automatically inserted.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            var select=new WrapPanel();
            select.Children.Add(_query);
            select.Children.Add(_family);
            form.Children.Add(select);
            form.Children.Add(_meaning);
            Field(form,"id","Stable component ID","part"+(before.Components.Count+1));
            var positioning=new WrapPanel();
            Field(positioning,"x","X m","0");
            Field(positioning,"y","Y m","0");
            Field(positioning,"z","Z m","0");
            Field(positioning,"angle","Rotation deg","0");
            form.Children.Add(positioning);
            var primitive=new WrapPanel();
            Field(primitive,"value","Primitive SI value / driver maximum |V|","1000");
            Field(primitive,"series","Inductor / driver explicit series ohm","0.1");
            form.Children.Add(primitive);
            var dimensions=new WrapPanel();
            Field(dimensions,"length","Primitive body length m","0.012");
            Field(dimensions,"width","Primitive body width m","0.005");
            Field(dimensions,"height","Primitive body height m","0.005");
            form.Children.Add(dimensions);
            form.Children.Add(new TextBlock {Text="Electrical packages below retain their own independent saved dimensions/materials/pins. Primitive body fields do not retune or replace those packages. Use full project JSON for complete attributed model/package edits.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            var drive=new WrapPanel();
            Field(drive,"before","Driver/optical/field/depth before SI","0");
            Field(drive,"during","During pulse SI","0");
            Field(drive,"on","Pulse on s","0");
            Field(drive,"off","Pulse off s",N(before.Duration));
            Field(drive,"ramp","Linear edge ramp s","0");
            form.Children.Add(drive);
            Field(form,"ambient","Explicit external ambient K","298.15");
            _mapping.Columns.Add(new DataGridTextColumn {Header="Physical pin (read-only)",Binding=new Binding("Pin"),IsReadOnly=true,Width=180});
            _mapping.Columns.Add(new DataGridTextColumn {Header="Explicit node ID",Binding=new Binding("Node"),Width=200});
            _mapping.Columns.Add(new DataGridTextColumn {Header="Initial V only if new node",Binding=new Binding("InitialVoltsForNewNode"),Width=180});
            _mapping.ItemsSource=_terminals;
            form.Children.Add(_mapping);
            form.Children.Add(new TextBlock {Text="Existing nodes: "+string.Join(", ",before.Nodes.Select(n=>n.Id+" ("+N(n.InitialVolts)+" V)")),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            root.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            Content=root;
            _family.ItemsSource=_choices;
            _family.SelectionChanged+=(s,e)=>Select();
            _query.TextChanged+=(s,e)=>_family.ItemsSource=_choices.Where(c=>c.Name.Contains(_query.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
            add.Click+=(s,e)=>Commit();
            _family.SelectedIndex=0;
        }
        private void Field(Panel parent,string key,string caption,string value)
        {
            var panel=new StackPanel {Margin=new Thickness(4)};
            panel.Children.Add(new TextBlock {Text=caption,TextWrapping=TextWrapping.Wrap,MaxWidth=220});
            var input=new TextBox {Text=value,MinWidth=95,MaxWidth=240,Margin=new Thickness(0,3,0,2)};
            _fields.Add(key,input);
            panel.Children.Add(input);
            parent.Children.Add(panel);
        }
        private void Select()
        {
            _terminals.Clear();
            if(_family.SelectedItem is not AssemblyPartChoice choice) return;
            IEnumerable<string> names;
            if(choice.Primitive.HasValue) names=new[] {"P","N"};
            else if(choice.Instrumented.HasValue) names=InstrumentedExperiment.Educational(choice.Instrumented.Value).Package.Pins.Select(p=>p.Id);
            else if(choice.Variant!=null) names=choice.Variant.Create().Package.Pins.Select(p=>p.Id);
            else if(choice.Analog.HasValue) names=AssemblyAnalogConstruction.Educational(choice.Analog.Value).Package.Pins.Select(p=>p.Id);
            else names=CoupledFamilyExperiment.Educational(choice.Coupled.Value).Package.Pins.Select(p=>p.Id);
            foreach(string pin in names) _terminals.Add(new AssemblyTerminalDraft {Pin=pin,Node="0",InitialVoltsForNewNode="0"});
            bool primitive=choice.Primitive.HasValue;
            foreach(string field in new[] {"value","length","width","height"}) _fields[field].IsEnabled=primitive;
            _meaning.Text=choice.Name+". No manufacturer PN/calibration claim. Every row below is an actual physical pin, not a decorative symbol terminal.";
            if(choice.Instrumented==InstrumentedFamily.InstrumentationAmplifier) _meaning.Text+=" RG1/RG2 require an ACTUAL external gain network. No gain-setting resistor is silently inserted.";
            if(choice.Instrumented==InstrumentedFamily.SynchronousBuck) _meaning.Text+=" EN must explicitly share VIN's node. Supply must support regeneration.";
            _status.Text="Default node 0 is only an editable starting entry; explicitly wire power and signal terminals before solving.";
        }
        private void Commit()
        {
            try
            {
                _mapping.CommitEdit(DataGridEditingUnit.Cell,true);
                _mapping.CommitEdit(DataGridEditingUnit.Row,true);
                var choice=_family.SelectedItem as AssemblyPartChoice??throw new ArgumentException("Select an independent family.");
                var newNodes=new Dictionary<string,AssemblyNode>(StringComparer.Ordinal);
                var existing=new HashSet<string>(_before.Nodes.Select(n=>n.Id),StringComparer.Ordinal);
                var links=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(var row in _terminals)
                {
                    string node=row.Node.Trim();
                    links.Add(row.Pin,node);
                    if(existing.Contains(node)) continue;
                    var created=new AssemblyNode(node,Number(row.InitialVoltsForNewNode));
                    if(newNodes.TryGetValue(node,out var previous)&&previous.InitialVolts!=created.InitialVolts) throw new ArgumentException("Repeated new-node initial conditions disagree: "+node);
                    newNodes[node]=created;
                }
                var evidence=new Provenance(SourceKind.UserDefined,"User-placed arbitrary-node assembly construction; exact input, not manufacturer data");
                InstrumentedExperiment instrumented=choice.Instrumented.HasValue?InstrumentedExperiment.Educational(choice.Instrumented.Value):null;
                CoupledFamilyExperiment coupled=choice.Coupled.HasValue?CoupledFamilyExperiment.Educational(choice.Coupled.Value):null;
                string unit=choice.Primitive==AssemblyPrimitive.Resistor?"ohm":choice.Primitive==AssemblyPrimitive.Capacitor?"F":choice.Primitive==AssemblyPrimitive.Inductor?"H":"V";
                var value=choice.Primitive.HasValue?ParameterSpec.Exact("value",unit,Value("value"),evidence):null;
                var drive=new AssemblyDrive(Value("before"),Value("during"),Value("on"),Value("off"),evidence,Value("ramp"));
                var pose=new AssemblyPose(Value("x"),Value("y"),Value("z"),Value("angle"));
                var component=new AssemblyComponent(_fields["id"].Text.Trim(),choice.Primitive,value,Value("series"),Value("length"),Value("width"),Value("height"),instrumented,coupled,drive,AssemblyDrive.Constant(Value("ambient")),pose,links,analog:choice.Variant!=null?choice.Variant.Create():choice.Analog.HasValue?AssemblyAnalogConstruction.Educational(choice.Analog.Value):null);
                var document=PhysicalAssemblyEdits.Add(_before,component,newNodes.Values);
                new AssemblyUnknownLayout(document);
                Result=document;
                DialogResult=true;
            }
            catch(Exception ex) { _status.Text="Placement refused: "+ex.Message; }
        }
        private double Value(string key) => Number(_fields[key].Text);
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant SI value required.");
            return value;
        }
    }
}
