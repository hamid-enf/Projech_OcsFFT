using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class MechanicalTuningEditorWindow : Window
    {
        private readonly PartTemplate _template;
        private readonly PartValue _initial;
        private readonly MechanicalTuningModel _original;
        private readonly double _ambient;
        private readonly Dictionary<string,TextBox> _geometry=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly Dictionary<string,TextBox> _parasitics=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly TextBox _position=new TextBox {Width=110,Margin=new Thickness(4),MaxLength=40};
        private readonly Slider _travel=new Slider {Minimum=0,Maximum=1,TickFrequency=.05,Width=260,Margin=new Thickness(4)};
        private readonly TextBox _state=new TextBox {Width=110,Margin=new Thickness(4),MaxLength=40};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
        private readonly Canvas _drawing=new Canvas {Width=480,Height=300,Background=new SolidColorBrush(Color.FromRgb(19,29,40)),Margin=new Thickness(4)};
        private readonly CheckBox _acknowledge=new CheckBox {Content="I use this explicit approximate static geometry, not a manufacturer tuning calibration. Applying resets the electrical run.",Margin=new Thickness(4)};
        private readonly CheckBox _storage=new CheckBox {Content="Keep the configured reversible nonlinear storage law",Margin=new Thickness(4)};
        private readonly CheckBox _temperature=new CheckBox {Content="Keep the configured ambient-only coefficient and validity interval",Margin=new Thickness(4)};
        private readonly Button _apply=new Button {Content="Apply geometry and static position",Margin=new Thickness(4),IsEnabled=false};
        private readonly Button _export=new Button {Content="Export conditional sweep CSV",Margin=new Thickness(4),IsEnabled=false};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private PartValue _candidate;
        private MechanicalTuningSweep _sweep;
        private bool _loading;
        public PartValue ConfiguredValue { get; private set; }
        public MechanicalTuningEditorWindow(PartTemplate template,PartValue initial,double ambient)
        {
            if(template==null||initial?.Passive==null||initial.SourceDefinition!=null||!MechanicalTuningModel.Supports(template.Definition.Value))
                throw new ArgumentException("Mechanical editor needs a supported generic physical tuning part, not an imported source equivalent.");
            _template=template; _initial=initial; _ambient=ambient;
            _original=initial.Passive.Tuning??MechanicalTuningModel.Educational(template.Definition.Value);
            _original.ValidateDefinition(template.Definition.Value); _original.ValidatePackage(template.Footprint);
            Title=template.LibraryName+" · static mechanical tuning";
            Width=1160; Height=850; MinWidth=900; MinHeight=650; WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var bottom=new StackPanel(); bottom.Children.Add(_acknowledge);
            var actions=new WrapPanel();
            var calculate=new Button {Content="Review geometry and calculate static sweep",Margin=new Thickness(4)};
            calculate.Click+=(s,e)=>Review(); actions.Children.Add(calculate); actions.Children.Add(_export); actions.Children.Add(_apply);
            actions.Children.Add(new Button {Content="Cancel · leave circuit unchanged",IsCancel=true,Margin=new Thickness(4)});
            bottom.Children.Add(actions); bottom.Children.Add(_status); DockPanel.SetDock(bottom,Dock.Bottom); root.Children.Add(bottom);
            var columns=new Grid(); columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(430)});
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var settings=new StackPanel();
            settings.Children.Add(new TextBlock {Text="STATIC POSITION → ACTUAL SOLVER C/L\nShaft/core motion is prescribed only while configuring. No simulated rotation, motional current or hidden actuator work is introduced.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,12),FontWeight=FontWeights.SemiBold});
            settings.Children.Add(new TextBlock {Text=_original.Kind==ElementKind.Capacitor?"Travel 0 → 1: maximum overlap → minimum overlap (0 → 180°)":"Travel 0 → 1: withdrawn → inserted core (within the declared body)",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            var positionRow=new WrapPanel(); positionRow.Children.Add(_travel); positionRow.Children.Add(_position); settings.Children.Add(positionRow);
            settings.Children.Add(new TextBlock {Text="Imposed INTERNAL state for energy/effort preview ("+(_original.Kind==ElementKind.Capacitor?"V":"A")+")",Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap});
            settings.Children.Add(_state);
            settings.Children.Add(new TextBlock {Text="Fixed circuit ambient: "+ambient.ToString("G6",CultureInfo.InvariantCulture)+" °C. This preview does not solve bias connectivity or heating.",Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap});
            var geometry=new StackPanel();
            foreach(string key in _original.Keys)
            {
                if(key=="position") continue;
                geometry.Children.Add(new TextBlock {Text=ParameterLabel(key)+" ("+MechanicalTuningModel.Unit(key)+")",Margin=new Thickness(4,9,4,2),TextWrapping=TextWrapping.Wrap});
                var box=new TextBox {Text=_original[key].Typ.ToString("G17",CultureInfo.InvariantCulture),Margin=new Thickness(4),MaxLength=60};
                box.TextChanged+=(s,e)=>InvalidateReview(); _geometry.Add(key,box); geometry.Children.Add(box);
            }
            settings.Children.Add(new Expander {Header="Explicit field geometry / material assumptions (SI)",Content=geometry,Margin=new Thickness(4)});
            var parasitics=new StackPanel();
            foreach(string key in PassiveModel.Keys)
            {
                if(key=="tcr"||_original.Kind!=ElementKind.Capacitor&&key.StartsWith("absorption",StringComparison.Ordinal)) continue;
                parasitics.Children.Add(new TextBlock {Text=key+" ("+initial.Passive[key].Unit+")",Margin=new Thickness(4,8,4,2)});
                var box=new TextBox {Text=initial.Passive[key].Typ.ToString("G17",CultureInfo.InvariantCulture),Margin=new Thickness(4),MaxLength=60};
                box.IsReadOnly=_original.Law==MechanicalTuningKind.InsertedCoreInductor&&key=="seriesR";
                if(box.IsReadOnly) box.ToolTip="Derived from conductor geometry/resistivity on review; no independent DCR override.";
                box.TextChanged+=(s,e)=>InvalidateReview(); _parasitics.Add(key,box); parasitics.Children.Add(box);
            }
            settings.Children.Add(new Expander {Header="Explicit ESR/DCR, lead and shunt/absorption branches",Content=parasitics,Margin=new Thickness(4)});
            _storage.IsEnabled=initial.Passive.NonlinearStorage!=null; _storage.IsChecked=_storage.IsEnabled;
            _temperature.IsEnabled=initial.Passive.Temperature!=null; _temperature.IsChecked=_temperature.IsEnabled;
            settings.Children.Add(_storage); settings.Children.Add(_temperature);
            settings.Children.Add(new TextBlock {Text="A saved legacy fixed-value part is converted only after review and Apply. Geometry inputs are deterministic settings, not manufacturer tolerance bounds. Package limits reject plates/core/wire that do not fit; no silent scaling or pin movement.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,12,4,4)});
            columns.Children.Add(new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            var right=new DockPanel();
            var picture=new Viewbox {Child=_drawing,Stretch=Stretch.Uniform,MaxHeight=320}; DockPanel.SetDock(picture,Dock.Top); right.Children.Add(picture);
            right.Children.Add(_report); Grid.SetColumn(right,1); columns.Children.Add(right); root.Children.Add(columns); Content=root;
            _loading=true; _position.Text=_original.Position.ToString("G17",CultureInfo.InvariantCulture); _travel.Value=_original.Position;
            _state.Text=_original.Kind==ElementKind.Capacitor?"1":"0.01"; _loading=false;
            _travel.ValueChanged+=(s,e)=> { if(!_loading) _position.Text=_travel.Value.ToString("G17",CultureInfo.InvariantCulture); };
            _position.TextChanged+=(s,e)=>
            {
                if(!_loading&&double.TryParse(_position.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double p)&&double.IsFinite(p)&&p>=0&&p<=1)
                { _loading=true; _travel.Value=p; _loading=false; }
                InvalidateReview();
            };
            _state.TextChanged+=(s,e)=>InvalidateReview();
            _storage.Checked+=(s,e)=>InvalidateReview(); _storage.Unchecked+=(s,e)=>InvalidateReview();
            _temperature.Checked+=(s,e)=>InvalidateReview(); _temperature.Unchecked+=(s,e)=>InvalidateReview();
            _acknowledge.Checked+=(s,e)=>_apply.IsEnabled=_candidate!=null;
            _acknowledge.Unchecked+=(s,e)=>_apply.IsEnabled=false;
            _apply.Click+=(s,e)=> { if(_candidate==null||_acknowledge.IsChecked!=true) return; ConfiguredValue=_candidate; DialogResult=true; };
            _export.Click+=(s,e)=>Export(); Review();
        }
        private void InvalidateReview()
        {
            if(_loading) return;
            _candidate=null; _sweep=null; _apply.IsEnabled=false; _export.IsEnabled=false; _acknowledge.IsChecked=false;
            _drawing.Children.Clear(); _report.Text="Settings changed. Review explicitly; no stale geometry or curve is presented as current.";
        }
        private static double Number(TextBox box)
        {
            if(!double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Enter explicit finite SI numbers using invariant decimal notation.");
            return value;
        }
        private void Review()
        {
            _candidate=null; _sweep=null; _apply.IsEnabled=false; _export.IsEnabled=false; _acknowledge.IsChecked=false; _drawing.Children.Clear();
            try
            {
                var geometry=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
                foreach(string key in _original.Keys)
                {
                    double number=Number(key=="position"?_position:_geometry[key]); var previous=_original[key];
                    geometry.Add(key,number==previous.Typ?previous:ParameterSpec.Exact(key,previous.Unit,number,
                        new Provenance(SourceKind.UserDefined,"Explicit mechanical tuning setting; no manufacturer calibration")));
                }
                var model=new MechanicalTuningModel(_original.Law,geometry);
                model.ValidatePackage(_template.Footprint);
                var coefficients=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
                foreach(string key in PassiveModel.Keys)
                {
                    var previous=_initial.Passive[key];
                    double number=_original.Law==MechanicalTuningKind.InsertedCoreInductor&&key=="seriesR"?model.WindingResistance().Typ:
                        _parasitics.TryGetValue(key,out var editor)?Number(editor):previous.Typ;
                    coefficients.Add(key,number==previous.Typ?previous:ParameterSpec.Exact(key,previous.Unit,number,new Provenance(SourceKind.UserDefined,"Explicit mechanical part equivalent coefficient")));
                }
                var passive=new PassiveModel(model.Kind,_initial.Passive.Technology,false,coefficients,
                    temperature:_temperature.IsChecked==true?_initial.Passive.Temperature:null,
                    nonlinearStorage:_storage.IsChecked==true?_initial.Passive.NonlinearStorage:null,
                    leakageAcrossPrimary:_initial.Passive.LeakageAcrossPrimary,tuning:model);
                if(model.Law==MechanicalTuningKind.InsertedCoreInductor)
                { _loading=true; _parasitics["seriesR"].Text=model.WindingResistance().Typ.ToString("G17",CultureInfo.InvariantCulture); _loading=false; }
                var candidate=new PartValue(model.Primary(),passive:passive);
                var sweep=MechanicalTuningSweep.Create(_template,candidate,Number(_state),_ambient);
                var graphics=MechanicalTuningGeometry.Create(model,_template.Footprint);
                DrawGeometry(graphics); _report.Text=sweep.Describe()+"\n"+MechanicalTuningSensitivity.Inspect(model,_template.Footprint).Describe(); _candidate=candidate; _sweep=sweep; _export.IsEnabled=true;
                _status.Text="Review complete. Geometry, computed C/L and conditional effort agree on the static position; acknowledge explicitly before Apply.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            { _report.Text="Mechanical configuration withheld: "+ex.Message; _status.Text="No circuit or accepted state changed."; }
        }
        private void Export()
        {
            if(_sweep==null) return;
            var file=new Microsoft.Win32.SaveFileDialog {Title="Export conditional static geometry sweep",Filter="CSV (*.csv)|*.csv",FileName="mechanical-static-sweep.csv"};
            if(file.ShowDialog(this)!=true) return;
            try { File.WriteAllText(file.FileName,_sweep.Csv(),new UTF8Encoding(false)); _status.Text="Conditional sweep exported; not an accepted shaft-motion or electrical history."; }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException) { _status.Text="Export failed: "+ex.Message; }
        }
        private static string ParameterLabel(string key)
        {
            return key switch
            {
                "outerRadius"=>"Electrode outer radius", "hubRadius"=>"Electrode hub/bore radius",
                "plateGap"=>"Surface-to-surface dielectric/air gap", "plateThickness"=>"Metal electrode thickness",
                "relativePermittivity"=>"Uniform relative dielectric permittivity", "activeGaps"=>"Active adjacent electrode gaps (integer)",
                "strayCapacitance"=>"Constant shaft/terminal stray capacitance", "turns"=>"Physical one-layer winding turns (integer, ≤128)",
                "coreArea"=>"Uniform magnetic core cross-section", "effectivePath"=>"Effective total magnetic path (not body length)",
                "fixedAirGap"=>"Fixed equivalent air-return/gap length", "relativePermeability"=>"Effective uniform relative permeability",
                "stroke"=>"Maximum inserted core length", "wireDiameter"=>"Insulated winding outside diameter", "conductorDiameter"=>"Bare metal conductor diameter",
                "conductorResistivity"=>"Conductor resistivity at 25 °C (explicit material assumption)", "additionalLeadLength"=>"Additional conductor/lead length",
                "windingRadius"=>"Wire centreline winding radius", "windingLength"=>"Axial one-layer winding length", _=>key
            };
        }
    }
}
