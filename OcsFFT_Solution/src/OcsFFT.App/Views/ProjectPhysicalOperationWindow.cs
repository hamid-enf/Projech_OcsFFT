using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ProjectPhysicalOperationWindow : Window
    {
        private readonly ProjectPhysicalEditSession _session;
        private LabProject _project;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _control=new ComboBox {Margin=new Thickness(4),DisplayMemberPath="Label"};
        private readonly TextBox _csDriver=Input("physical.cs");
        private readonly TextBox _clockDriver=Input("physical.clock");
        private readonly TextBox _dataDriver=Input("physical.data");
        private readonly TextBox _logicVolts=Input("4.9");
        private readonly TextBox _halfPeriod=Input("0.00001");
        private readonly TextBox _frames=Editor();
        private readonly TextBox _constant=Input("0");
        private readonly TextBox _before=Input("0");
        private readonly TextBox _during=Input("1");
        private readonly TextBox _on=Input("0.0001");
        private readonly TextBox _off=Input("0.0005");
        private readonly TextBox _ramp=Input("0");
        private readonly TextBox _attribution=Input("Explicit user-entered external operating boundary; not manufacturer data");
        private readonly TextBox _schedule=Editor();
        private readonly TextBox _commands=Editor();
        private readonly TextBox _report=Editor(true);
        private readonly TextBox _length=Input("0.012");
        private readonly TextBox _width=Input("0.005");
        private readonly TextBox _height=Input("0.005");
        private readonly TextBox _bodyMaterial=Input("Explicit user-defined insulating body");
        private readonly TextBox _leadMaterial=Input("Explicit user-defined conductive leads");
        private readonly TextBox _coefficient=Input("value");
        private readonly TextBox _coefficientValue=Input("1");
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(6),TextWrapping=TextWrapping.Wrap};
        private readonly Slider _position=new Slider {Minimum=0,Maximum=1,TickFrequency=.05,IsSnapToTickEnabled=false,Margin=new Thickness(8)};
        private readonly ComboBox _winding=new ComboBox {Margin=new Thickness(4)};
        private readonly Dictionary<string,ComponentInstanceId> _identities=new Dictionary<string,ComponentInstanceId>(StringComparer.Ordinal);
        private bool _loading;
        public LabProject ResultProject { get; private set; }
        public ProjectPhysicalOperationWindow(LabProject project,ComponentInstanceId selected=default(ComponentInstanceId))
        {
            _project=ProjectPhysicalEdits.Copy(project);
            _session=new ProjectPhysicalEditSession(_project);
            Title="MAIN physical controls · actual retained construction";
            Width=1120;
            Height=800;
            MinWidth=800;
            MinHeight=520;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            var transport=new StackPanel {Orientation=Orientation.Horizontal};
            AddButton(transport,"Undo complete operation",()=>Restore(_session.Undo()));
            AddButton(transport,"Redo complete operation",()=>Restore(_session.Redo()));
            AddButton(transport,"Adopt staged main document",()=> {
                ResultProject=_session.Snapshot();
                DialogResult=true;
            });
            var scroll=new ScrollViewer {Content=transport,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
            DockPanel.SetDock(scroll,Dock.Top);
            root.Children.Add(scroll);
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(370)});
            root.Children.Add(grid);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual body / actuator",Content=_preview});
            tabs.Items.Add(new TabItem {Header="Operating meaning / limitations",Content=_report});
            tabs.Items.Add(new TabItem {Header="Boundary edge timeline",Content=_schedule});
            tabs.Items.Add(new TabItem {Header="Mechanical contact commands",Content=_commands});
            tabs.Items.Add(new TabItem {Header="Digital IC source frames",Content=_frames});
            _frames.Text="# start_s,hex_command,decimal_data\n0.0001,11,32\n0.0007,11,224";
            grid.Children.Add(tabs);
            var settings=new StackPanel {Margin=new Thickness(6)};
            var settingsScroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Grid.SetColumn(settingsScroll,1);
            grid.Children.Add(settingsScroll);
            Heading(settings,"Actual MAIN component");
            settings.Children.Add(_component);
            foreach(var id in _project.PhysicalParts.Ids)
            {
                var part=_project.PhysicalParts.Require(id);
                string label=id.Value+" | "+part.Name;
                _identities.Add(label,id);
            }
            _component.ItemsSource=_identities.Keys.ToArray();
            _component.SelectionChanged+=(s,e)=>Guard(LoadComponent);
            Heading(settings,"Separate DIP breakout carrier");
            AddButton(settings,"Attach 2.54 mm DIP breakout",()=>Apply("Attach explicit DIP breakout",p=>PhysicalCarrierPlacement.Attach(p,Selected())));
            AddButton(settings,"Remove breakout (detach seats first)",()=>Apply("Remove explicit DIP breakout",p=>PhysicalCarrierPlacement.Remove(p,Selected())));
            AddButton(settings,"Show device-to-header pin map",()=> {
                var part=_project.PhysicalParts.Require(Selected());
                _report.Text=part.Carrier?.PinMap()??"Original package terminals; no DIP carrier attached.";
            });
            AddButton(settings,"Review existing library mounting routes",()=>
                _report.Text=AnalogMountInventory.Inspect(new AnalogCatalog().Entries).Describe());
            AddButton(settings,"Review selected retained body clearance",()=>
                _report.Text=PhysicalRetainedClearance.Inspect(_project,Selected(),PhysicalRetainedMotion.Pose(_project,Selected())).Describe());
            Heading(settings,"Explicit mechanical position");
            settings.Children.Add(_position);
            AddButton(settings,"Retain manual wiper position",()=>Apply("Manual physical actuator",p=>ProjectPhysicalOperation.SetConstant(p,Selected(),"position",_position.Value)));
            Heading(settings,"External physical boundary");
            settings.Children.Add(_control);
            _control.SelectionChanged+=(s,e)=>Guard(LoadBoundary);
            Field(settings,"Constant in stated SI unit",_constant);
            AddButton(settings,"Retain constant boundary",()=>Apply("Constant external physical boundary",p=>ProjectPhysicalOperation.SetConstant(p,Selected(),Control().Key,Number(_constant.Text))));
            Field(settings,"Before",_before);
            Field(settings,"During",_during);
            Field(settings,"On time (s)",_on);
            Field(settings,"Off time (s)",_off);
            Field(settings,"Linear edge ramp (s)",_ramp);
            Field(settings,"User attribution",_attribution);
            AddButton(settings,"Retain pulse / finite motion ramp",RetainPulse);
            AddButton(settings,"Retain explicit boundary edge timeline",RetainTimeline);
            AddButton(settings,"Review candidate boundary timeline",()=> {
                var drive=ProjectPhysicalSchedule.Timeline(_schedule.Text,_attribution.Text);
                _report.Text=ProjectPhysicalSchedule.Review(drive,_project.PhysicalSettings.Duration,Control().Unit);
            });
            AddButton(settings,"Save displayed schedule text…",()=>SaveText("physical-boundary.csv",_schedule.Text));
            AddButton(settings,"Load candidate schedule text…",()=>LoadText(_schedule));
            Heading(settings,"Actual mechanical contact operation");
            settings.Children.Add(new TextBlock {Text="Only retained manual switches accept these commands. Relay coils, semiconductor gates and digital ICs must be driven through actual circuit terminals.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            AddButton(settings,"Retain explicit contact command plan",()=>Apply("Actual switch contact commands",p=>ProjectPhysicalOperation.SetSwitchPlan(p,Selected(),ProjectPhysicalSchedule.SwitchCommands(_commands.Text))));
            Heading(settings,"Transformer external connection");
            settings.Children.Add(_winding);
            AddButton(settings,"Reverse selected actual winding connections",()=> {
                if(_winding.SelectedItem is not int winding) throw new ArgumentException("Choose an actual retained transformer winding.");
                Apply("Reverse actual winding terminals",p=>ProjectPhysicalOperation.ReverseWinding(p,Selected(),winding-1));
            });
            Heading(settings,"Independent digital IC serial operation");
            Field(settings,"Existing CS voltage driver ID",_csDriver);
            Field(settings,"Existing SCLK voltage driver ID",_clockDriver);
            Field(settings,"Existing SDI voltage driver ID",_dataDriver);
            Field(settings,"Logic source EMF (V relative to VSS)",_logicVolts);
            Field(settings,"Clock half-period (s)",_halfPeriod);
            AddButton(settings,"Review actual serial source program",()=>_report.Text=DigitalProgram(_project).Describe(_project));
            AddButton(settings,"Retain actual serial driver timelines",()=>Apply("Actual serial source frame program",p=>DigitalProgram(p).Apply(p)));
            Heading(settings,"Independent primitive physical body");
            Field(settings,"Length (m)",_length);
            Field(settings,"Width (m)",_width);
            Field(settings,"Height (m)",_height);
            Field(settings,"Body material description",_bodyMaterial);
            Field(settings,"Lead material description",_leadMaterial);
            AddButton(settings,"Retain independent primitive geometry",()=>Apply("Independent body/lead construction",p=>ProjectPhysicalGeometryEdits.PrimitiveBody(p,Selected(),Number(_length.Text),Number(_width.Text),Number(_height.Text),_bodyMaterial.Text.Trim(),_leadMaterial.Text.Trim(),_attribution.Text.Trim())));
            AddButton(settings,"Review actual physical terminal ledger",()=>_report.Text=ProjectPhysicalGeometryEdits.Describe(_project,Selected()));
            AddButton(settings,"Export actual physical endpoints…",()=>SaveText("main-physical-endpoints.csv",ProjectPhysicalGeometryEdits.Csv(_project)));
            Heading(settings,"Attributed law coefficient");
            Field(settings,"Exact retained key",_coefficient);
            Field(settings,"Value in retained unit",_coefficientValue);
            AddButton(settings,"Retain explicitly attributed coefficient",()=>Apply("Retained constitutive coefficient",p=>ProjectPhysicalOperation.Coefficient(p,Selected(),_coefficient.Text.Trim(),Number(_coefficientValue.Text),_attribution.Text.Trim())));
            _component.SelectedItem=_identities.FirstOrDefault(p=>p.Value==selected).Key;
            if(_component.SelectedIndex<0&&_identities.Count>0) _component.SelectedIndex=0;
            if(_identities.Count==0) _status.Text="No retained physical component exists in this document. Place or explicitly import a physical construction first.";
        }
        private ComponentInstanceId Selected()
        {
            if(_component.SelectedItem is not string key||!_identities.TryGetValue(key,out var id)) throw new ArgumentException("Select an actual retained main component.");
            return id;
        }
        private ProjectPhysicalControl Control()
        {
            return _control.SelectedItem as ProjectPhysicalControl??throw new ArgumentException("Selected construction has no such external physical boundary. Wire its actual electrical terminals instead.");
        }
        private void LoadComponent()
        {
            if(_loading) return;
            _loading=true;
            try
            {
                var part=_project.PhysicalParts.Require(Selected());
                var c=part.Construction();
                _report.Text=ProjectPhysicalOperation.Describe(part);
                _length.Text=N(c.Length);
                _width.Text=N(c.Width);
                _height.Text=N(c.Height);
                _bodyMaterial.Text=c.BodyMaterial;
                _leadMaterial.Text=c.LeadMaterial;
                _control.ItemsSource=ProjectPhysicalOperation.Controls(part).Where(p=>p.Key!="position").ToArray();
                _control.SelectedIndex=0;
                _position.IsEnabled=c.Analog?.Potentiometer!=null;
                if(c.Analog?.Potentiometer!=null) _position.Value=c.Analog.Potentiometer.Position;
                _commands.Text=c.Analog?.Switch==null?"# This device has no manual switch actuation plan.":ProjectPhysicalSchedule.ExportCommands(c.Analog.Switch.Plan);
                _winding.ItemsSource=c.Analog?.Transformer==null?Array.Empty<int>():Enumerable.Range(1,c.Analog.Transformer.WindingCount).ToArray();
                _winding.SelectedIndex=0;
                _preview.SetAssembly(BreakoutCarrierVisual.Wrap(_project.PhysicalParts.Require(Selected()),PhysicalAssemblyVisual.Body(c,null,null,false)),_project.PhysicalParts.Require(Selected()).Span,"Actual independently retained body/actuator. This preview is the construction at its declared operating boundary, not a solved electrical response or a manufacturer CAD certificate.");
                _status.Text="Edits are staged and undoable; closing without Adopt cancels these staged changes.";
            }
            finally { _loading=false; }
            LoadBoundary();
        }
        private void LoadBoundary()
        {
            if(_loading||_control.SelectedItem is not ProjectPhysicalControl control) return;
            var c=_project.PhysicalParts.Require(Selected()).Construction();
            var drive=control.Key=="environment"?c.Environment:c.Drive;
            _constant.Text=N(drive.At(0));
            _before.Text=N(drive.Before);
            _during.Text=N(drive.During);
            _on.Text=N(drive.On);
            _off.Text=N(drive.Off);
            _ramp.Text=N(drive.RampSeconds);
            _schedule.Text=ProjectPhysicalSchedule.Export(drive);
            _attribution.Text=drive.Evidence.Reference;
        }
        private ProjectPhysicalDigitalProgram DigitalProgram(LabProject project)
        {
            return ProjectPhysicalDigitalProgram.Create(project,Selected(),new ComponentInstanceId(_csDriver.Text.Trim()),new ComponentInstanceId(_clockDriver.Text.Trim()),new ComponentInstanceId(_dataDriver.Text.Trim()),Number(_logicVolts.Text),Number(_halfPeriod.Text),_frames.Text);
        }
        private void RetainPulse()
        {
            var drive=ProjectPhysicalSchedule.Pulse(Number(_before.Text),Number(_during.Text),Number(_on.Text),Number(_off.Text),Number(_ramp.Text),_attribution.Text.Trim());
            string key=Control().Key;
            Apply("Explicit physical boundary pulse / motion",p=>ProjectPhysicalOperation.SetBoundary(p,Selected(),key,drive));
        }
        private void RetainTimeline()
        {
            var drive=ProjectPhysicalSchedule.Timeline(_schedule.Text,_attribution.Text.Trim());
            string key=Control().Key;
            Apply("Explicit physical boundary timeline",p=>ProjectPhysicalOperation.SetBoundary(p,Selected(),key,drive));
        }
        private void Apply(string label,Func<LabProject,LabProject> edit)
        {
            _session.Apply(label,edit);
            Restore(_session.Snapshot());
            _status.Text=label+" staged. Complete prior accepted electrical history is invalidated on adoption; no fake live response was published.";
        }
        private void Restore(LabProject project)
        {
            _project=project;
            LoadComponent();
        }
        private static TextBox Input(string value)
        {
            return new TextBox {Text=value,Margin=new Thickness(4),MinWidth=100};
        }
        private static TextBox Editor(bool readOnly=false)
        {
            return new TextBox {IsReadOnly=readOnly,AcceptsReturn=true,AcceptsTab=true,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontFamily=new FontFamily("Consolas"),Margin=new Thickness(4)};
        }
        private static void Heading(Panel panel,string text)
        {
            panel.Children.Add(new TextBlock {Text=text,FontWeight=FontWeights.Bold,Margin=new Thickness(4,12,4,4),TextWrapping=TextWrapping.Wrap});
        }
        private static void Field(Panel panel,string label,TextBox value)
        {
            panel.Children.Add(new TextBlock {Text=label,Margin=new Thickness(4,4,4,0),TextWrapping=TextWrapping.Wrap});
            panel.Children.Add(value);
        }
        private void AddButton(Panel panel,string text,Action action)
        {
            var button=new Button {Content=text,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try { action(); }
            catch(Exception ex) { _status.Text="Operation refused: "+ex.Message; }
        }
        private void SaveText(string name,string content)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="Plain schedule (*.csv)|*.csv|Text (*.txt)|*.txt"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,content);
        }
        private void LoadText(TextBox target)
        {
            var dialog=new Microsoft.Win32.OpenFileDialog {Filter="Plain schedule (*.csv;*.txt)|*.csv;*.txt"};
            if(dialog.ShowDialog(this)!=true) return;
            if(new FileInfo(dialog.FileName).Length>131072) throw new ArgumentException("Physical schedule exceeds bounded text budget.");
            target.Text=File.ReadAllText(dialog.FileName);
            _status.Text="Candidate text loaded only; validate and retain explicitly before adoption.";
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI value required.");
            return value;
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
