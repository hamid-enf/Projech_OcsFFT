using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class FunctionalSourceEdgeRow
    {
        public string Seconds { get; set; }
        public string Volts { get; set; }
    }
    internal sealed class FunctionalGraphEditorWindow : Window
    {
        private readonly FunctionalGraphSession _session;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _pin=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _node=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _coefficient=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _value=Input("0");
        private readonly TextBox _initial=Input("0");
        private readonly TextBox _sourceInitial=Input("0");
        private readonly TextBox _series=Input("100");
        private readonly TextBox _newNode=Input("split-node");
        private readonly TextBox _attribution=Input("Explicit user-defined actual graph construction edit; not manufacturer evidence");
        private readonly TextBox[] _pose=Enumerable.Range(0,4).Select(i=>Input("0")).ToArray();
        private readonly TextBox[] _geometry=Enumerable.Range(0,7).Select(i=>Input("0")).ToArray();
        private readonly TextBox _step=Input("2e-7");
        private readonly TextBox _duration=Input(".001");
        private readonly TextBox _ambient=Input("298.15");
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly TextBox _inventory=new TextBox {IsReadOnly=true,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly DataGrid _edges=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=true,CanUserDeleteRows=true};
        private readonly ObservableCollection<FunctionalSourceEdgeRow> _edgeRows=new ObservableCollection<FunctionalSourceEdgeRow>();
        public FunctionalGraphEditorWindow(FunctionalGraphSession session)
        {
            _session=session??throw new ArgumentNullException(nameof(session));
            Title="Actual graph edits / independent lead geometry / finite source timeline";
            Width=1140;
            Height=800;
            MinWidth=850;
            MinHeight=520;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var controls=new StackPanel {Width=350};
            var scroll=new ScrollViewer {Content=controls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Label(controls,"Actual component",_component);
            Add(controls,"Edit selected moving-coil speaker/basket…",()=>
            {
                var editor=new MovingCoilEditorWindow(_session.Current,Id()) {Owner=this};
                if(editor.ShowDialog()==true) Change(()=>_session.Adopt(editor.Result));
            });
            Add(controls,"Edit selected reciprocal thermoelectric/package…",()=>
            {
                var editor=new ThermoelectricEditorWindow(_session.Current,Id()) {Owner=this};
                if(editor.ShowDialog()==true) Change(()=>_session.Adopt(editor.Result));
            });
            Add(controls,"Edit selected independent weighted resistor DAC/package…",()=>
            {
                var editor=new WeightedDacEditorWindow(_session.Current,Id()) {Owner=this};
                if(editor.ShowDialog()==true) Change(()=>_session.Adopt(editor.Result));
            });
            Add(controls,"Edit selected independent track/hold/package…",()=>
            {
                var editor=new TrackHoldEditorWindow(_session.Current,Id()) {Owner=this};
                if(editor.ShowDialog()==true) Change(()=>_session.Adopt(editor.Result));
            });
            Add(controls,"Edit selected independent gate-charge mux/package…",()=>
            {
                var editor=new MuxEditorWindow(_session.Current,Id()) {Owner=this};
                if(editor.ShowDialog()==true) Change(()=>_session.Adopt(editor.Result));
            });
            Add(controls,"Edit selected independent optical coupler/package…",()=>
            {
                var editor=new OpticalCouplerEditorWindow(_session.Current,Id()) {Owner=this};
                if(editor.ShowDialog()==true) Change(()=>_session.Adopt(editor.Result));
            });
            Add(controls,"Edit selected independent differential link/package…",()=>
            {
                var editor=new DifferentialLinkEditorWindow(_session.Current,Id()) {Owner=this};
                if(editor.ShowDialog()==true) Change(()=>_session.Adopt(editor.Result));
            });
            Add(controls,"Edit selected actual autonomous pump/package…",()=>
            {
                var editor=new ChargePumpEditorWindow(_session.Current,Id()) {Owner=this};
                if(editor.ShowDialog()==true) Change(()=>_session.Adopt(editor.Result));
            });
            Add(controls,"Edit selected actual motor/load/body…",()=>
            {
                var editor=new BrushMotorEditorWindow(_session.Current,Id()) {Owner=this};
                if(editor.ShowDialog()==true) Change(()=>_session.Adopt(editor.Result));
            });
            Label(controls,"Existing named pin",_pin);
            Label(controls,"Target / initial node",_node);
            Label(controls,"Changed-assumption attribution",_attribution);
            Add(controls,"Join selected pin to existing node",()=>Change(()=>_session.Rewire(Id(),Pin(),Node())));
            Label(controls,"New split-node identity",_newNode);
            Label(controls,"Explicit initial node potential V",_initial);
            Add(controls,"Split selected physical terminal",()=>Change(()=>_session.Split(Id(),Pin(),_newNode.Text,Number(_initial))));
            Add(controls,"Set selected node initial V",()=>Change(()=>_session.Initial(Node(),Number(_initial))));
            Heading(controls,"Rigid body pose, independent of connections");
            string[] poseLabels={"X m","Y m","Z m","Rotation deg"};
            for(int i=0;i<_pose.Length;i++) Label(controls,poseLabels[i],_pose[i]);
            Add(controls,"Apply body pose without rewiring",()=>Change(()=>_session.Move(Id(),Number(_pose[0]),Number(_pose[1]),Number(_pose[2]),Number(_pose[3]))));
            Heading(controls,"Actual passive value OR model coefficient");
            controls.Children.Add(_coefficient);
            Label(controls,"Selected dimensional value",_value);
            Add(controls,"Apply independent R/C/L value",()=>Change(()=>_session.Passive(Id(),Number(_value),_attribution.Text)));
            Add(controls,"Apply selected general/pass/amplifier coefficient",()=>Change(ApplyCoefficient));
            Label(controls,"Actual prescribed ambient K",_ambient);
            Add(controls,"Apply supported constant ambient",()=>Change(()=>_session.Ambient(Id(),Number(_ambient),_attribution.Text)));
            Heading(controls,"Finite source actual EMF and R");
            Label(controls,"Initial / constant EMF V",_sourceInitial);
            Label(controls,"Source internal ohms",_series);
            Add(controls,"Apply explicit source timeline from grid",()=>Change(ApplyTimeline));
            Add(controls,"Replace source with constant EMF",()=>Change(()=>_session.ConstantSource(Id(),Number(_sourceInitial),Number(_series),_attribution.Text)));
            Heading(controls,"Independent named lead geometry");
            string[] geometryLabels={"Anchor X m","Anchor Y m","Anchor Z m","End X m","End Y m","End Z m","Lead radius m"};
            for(int i=0;i<_geometry.Length;i++) Label(controls,geometryLabels[i],_geometry[i]);
            Add(controls,"Apply selected lead only / keep electrical law",()=>Change(ApplyGeometry));
            Heading(controls,"Shared time grid, no silent source truncation");
            Label(controls,"Maximum interval s",_step);
            Label(controls,"Duration s",_duration);
            Add(controls,"Apply graph time grid",()=>Change(()=>_session.TimeGrid(Number(_step),Number(_duration))));
            Add(controls,"Undo accepted edit",()=>Change(_session.Undo));
            Add(controls,"Redo accepted edit",()=>Change(_session.Redo));
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual pin geometry / incidence inventory",Content=_inventory});
            tabs.Items.Add(new TabItem {Header="Explicit finite-source timeline (s / V)",Content=_edges});
            root.Children.Add(tabs);
            FunctionalCircuitDesignerWindow.Column(_edges,"Absolute seconds","Seconds",180,false);
            FunctionalCircuitDesignerWindow.Column(_edges,"EMF after edge V","Volts",180,false);
            _edges.ItemsSource=_edgeRows;
            _component.SelectionChanged+=(s,e)=>Safe(Select);
            _pin.SelectionChanged+=(s,e)=>Safe(SelectPin);
            _coefficient.SelectionChanged+=(s,e)=>Safe(SelectCoefficient);
            _node.SelectionChanged+=(s,e)=>Safe(()=>
            {
                if(_node.SelectedItem is string node) _initial.Text=N(_session.Current.Nodes.Single(n=>n.Id==node).InitialVolts);
            });
            Refresh();
        }
        private static TextBox Input(string value) => new TextBox {Text=value,Margin=new Thickness(4)};
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static double Number(TextBox box)
        {
            if(!double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Finite invariant-culture numeric field required.");
            return value;
        }
        private string Id() => _component.SelectedItem as string??throw new ArgumentException("Choose an actual component.");
        private string Pin() => _pin.SelectedItem as string??throw new ArgumentException("Choose an existing physical terminal.");
        private string Node() => _node.SelectedItem as string??throw new ArgumentException("Choose an existing explicit node.");
        private AssemblyComponent Part() => _session.Current.Components.Single(p=>p.Id==Id());
        private void Safe(Action action)
        {
            try {action();}
            catch(Exception error) {_status.Text=error.Message;}
        }
        private void Change(Action action)
        {
            action();
            Refresh();
            _status.Text="Actual graph revision "+_session.Revision+" accepted atomically; no runtime solve performed. Geometry, connectivity, source EMF and electrical coefficients remain independently editable.";
        }
        private static void Label(Panel parent,string text,UIElement control)
        {
            parent.Children.Add(new TextBlock {Text=text,Margin=new Thickness(4)});
            parent.Children.Add(control);
        }
        private static void Heading(Panel parent,string text)
        {
            parent.Children.Add(new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,14,4,4)});
        }
        private void Add(Panel parent,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(3)};
            button.Click+=(s,e)=>Safe(action);
            parent.Children.Add(button);
        }
        private void Refresh()
        {
            string selected=_component.SelectedItem as string;
            _component.ItemsSource=_session.Current.Components.Select(p=>p.Id).ToArray();
            _component.SelectedItem=_session.Current.Components.Any(p=>p.Id==selected)?selected:_session.Current.Components.First().Id;
            _node.ItemsSource=_session.Current.Nodes.Select(n=>n.Id).ToArray();
            _node.SelectedItem="0";
            _step.Text=N(_session.Current.Step);
            _duration.Text=N(_session.Current.Duration);
            _inventory.Text=new FunctionalWiringReview(_session.Current).Describe();
            Select();
        }
        private void Select()
        {
            if(_component.SelectedItem==null) return;
            var part=Part();
            _pin.ItemsSource=part.PinIds;
            _pin.SelectedIndex=0;
            double[] pose={part.Pose.X,part.Pose.Y,part.Pose.Z,part.Pose.Degrees};
            for(int i=0;i<pose.Length;i++) _pose[i].Text=N(pose[i]);
            _value.Text=N(part.Value?.Typ??0);
            _ambient.Text=N(part.Environment.At(0));
            _sourceInitial.Text=N(part.Drive.At(0));
            _series.Text=N(part.SeriesOhms);
            _edgeRows.Clear();
            if(part.Drive.Timeline!=null)
            {
                foreach(var edge in part.Drive.Timeline.Edges)
                    _edgeRows.Add(new FunctionalSourceEdgeRow {Seconds=N(edge.Seconds),Volts=N(edge.ValueAfter)});
            }
            else
            {
                if(part.Drive.RampSeconds>0&&part.Drive.Before!=part.Drive.During)
                    _status.Text="Selected source has finite ramps. Replacing it with the STEP timeline is explicit and discards ramp interpolation; original remains unchanged until Apply.";
                if(part.Drive.On>0&&part.Drive.On<_session.Current.Duration)
                    _edgeRows.Add(new FunctionalSourceEdgeRow {Seconds=N(part.Drive.On),Volts=N(part.Drive.During)});
                if(part.Drive.Off<=_session.Current.Duration&&part.Drive.Off>0)
                    _edgeRows.Add(new FunctionalSourceEdgeRow {Seconds=N(part.Drive.Off),Volts=N(part.Drive.Before)});
            }
            var values=part.Analog?.GeneralIc?.Inputs.Export()??part.Analog?.LinearPass?.Inputs.Export();
            _coefficient.ItemsSource=part.Analog?.Amplifier!=null?
                FunctionalGraphSession.AmplifierCoefficients(part.Analog.Amplifier).Keys.ToArray():
                values?.Select(p=>p.Name).ToArray()??Array.Empty<string>();
            _coefficient.SelectedIndex=0;
            SelectPin();
        }
        private void SelectPin()
        {
            if(_component.SelectedItem==null||_pin.SelectedItem==null) return;
            var part=Part();
            _node.SelectedItem=part.Node(Pin());
            var lead=part.Analog?.Package.Pins.Single(p=>p.Id==Pin());
            if(lead==null) return;
            double[] values={lead.Anchor.X,lead.Anchor.Y,lead.Anchor.Z,lead.End.X,lead.End.Y,lead.End.Z,lead.Radius};
            for(int i=0;i<values.Length;i++) _geometry[i].Text=N(values[i]);
        }
        private void SelectCoefficient()
        {
            if(_component.SelectedItem==null||_coefficient.SelectedItem is not string key) return;
            var part=Part();
            var inputs=part.Analog?.GeneralIc?.Inputs??part.Analog?.LinearPass?.Inputs;
            if(inputs!=null) _value.Text=N(inputs[key]);
            else if(part.Analog?.Amplifier!=null) _value.Text=N(FunctionalGraphSession.AmplifierCoefficients(part.Analog.Amplifier)[key]);
        }
        private void ApplyCoefficient()
        {
            if(_coefficient.SelectedItem is not string key) throw new ArgumentException("Choose an actual model coefficient.");
            if(Part().Analog?.GeneralIc!=null) _session.GeneralCoefficient(Id(),key,Number(_value),_attribution.Text);
            else if(Part().Analog?.Amplifier!=null) _session.AmplifierCoefficient(Id(),key,Number(_value),_attribution.Text);
            else _session.PassCoefficient(Id(),key,Number(_value),_attribution.Text);
        }
        private void ApplyTimeline()
        {
            _edges.CommitEdit(DataGridEditingUnit.Cell,true);
            _edges.CommitEdit(DataGridEditingUnit.Row,true);
            var edges=_edgeRows.Select(row=>
            {
                if(!double.TryParse(row.Seconds,NumberStyles.Float,CultureInfo.InvariantCulture,out double time)||!double.IsFinite(time)||
                    !double.TryParse(row.Volts,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                    throw new ArgumentException("Every retained source edge needs finite absolute seconds and EMF volts.");
                return new AssemblyDriveEdge(time,value);
            }).ToArray();
            _session.Source(Id(),Number(_sourceInitial),edges,Number(_series),_attribution.Text);
        }
        private void ApplyGeometry()
        {
            var anchor=new IsolatedPackagePoint(Number(_geometry[0]),Number(_geometry[1]),Number(_geometry[2]));
            var end=new IsolatedPackagePoint(Number(_geometry[3]),Number(_geometry[4]),Number(_geometry[5]));
            _session.PinGeometry(Id(),Pin(),anchor,end,Number(_geometry[6]),_attribution.Text);
        }
    }
}
