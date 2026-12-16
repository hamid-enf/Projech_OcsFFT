using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class AssemblyRecipeChoice
    {
        public string Name { get; }
        public Func<PhysicalAssemblyDocument> Create { get; }
        public AssemblyRecipeChoice(string name,Func<PhysicalAssemblyDocument> create) {Name=name;Create=create;}
    }
    internal sealed class PhysicalAssemblyWindow : Window
    {
        private readonly ComboBox _recipes=new ComboBox {DisplayMemberPath="Name",MinWidth=270,Margin=new Thickness(4)};
        private readonly TextBox _search=new TextBox {Width=180,Margin=new Thickness(4)};
        private readonly ComboBox _component=new ComboBox {DisplayMemberPath="Id",Width=150,Margin=new Thickness(4)};
        private readonly ComboBox _pin=new ComboBox {Width=95,Margin=new Thickness(4)};
        private readonly ComboBox _node=new ComboBox {DisplayMemberPath="Id",Width=120,Margin=new Thickness(4)};
        private readonly TextBox _newNode=new TextBox {Text="new-node",Width=110,Margin=new Thickness(4)};
        private readonly TextBox _initial=new TextBox {Text="0",Width=65,Margin=new Thickness(4)};
        private readonly TextBox[] _pose=Enumerable.Range(0,4).Select(i=>new TextBox {Text="0",Width=65,Margin=new Thickness(4)}).ToArray();
        private readonly TextBox _json=new TextBox {AcceptsReturn=true,AcceptsTab=true,FontFamily=new System.Windows.Media.FontFamily("Consolas"),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly DataGrid _history=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,CanUserSortColumns=false,EnableRowVirtualization=true};
        private readonly DataGrid _selected=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false};
        private readonly ComponentAssemblyViewport _viewport=new ComponentAssemblyViewport();
        private readonly CheckBox _cutaway=new CheckBox {Content="Representative internals",IsChecked=false,Margin=new Thickness(4)};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly TextBlock _selection=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly ComboBox _probeKind=new ComboBox {Width=155,Margin=new Thickness(4)};
        private readonly TextBox _probeFirst=new TextBox {Text="regulated",Width=125,Margin=new Thickness(4)};
        private readonly TextBox _probeSecond=new TextBox {Text="0",Width=80,Margin=new Thickness(4)};
        private readonly TextBox _probeThreshold=new TextBox {Text="0",Width=75,Margin=new Thickness(4)};
        private readonly List<Button> _buttons=new List<Button>();
        private readonly List<AssemblyRecipeChoice> _choices=new List<AssemblyRecipeChoice>();
        private PhysicalAssemblyDocument _document;
        private PhysicalAssemblyRun _run;
        private PhysicalAssemblyRun _dielectricRefinementPrior;
        private CancellationTokenSource _worker;
        private bool _installing;
        public PhysicalAssemblyWindow()
        {
            Title="Physical wired assembly · explicit terminals / nodes / coupled states";
            Width=1480;
            Height=960;
            MinWidth=1050;
            MinHeight=720;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            foreach(var variant in AssemblyAnalogVariantLibrary.All.Where(v=>v.Id.StartsWith("switch-body.",StringComparison.Ordinal)||v.Id.StartsWith("transformer.",StringComparison.Ordinal)))
            {
                var captured=variant;
                _choices.Add(new AssemblyRecipeChoice("Wired variant · "+variant.Name,()=>captured.Id.StartsWith("switch-body.",StringComparison.Ordinal)?AssemblyAnalogVariantLibrary.SwitchGraph(captured):AssemblyAnalogVariantLibrary.TransformerGraph(captured)));
            }
            _choices.Add(new AssemblyRecipeChoice("Actual two-stage optical cascade / loaded collector",()=>OpticalCouplerCascade.Create(OpticalCouplerCascadeDesign.Educational())));
            if(!CircuitLabScope.AnalogOnly) _choices.Add(new AssemblyRecipeChoice("Physical track/hold → actually loaded endpoint ADC",()=>TrackHoldAdcFrontEnd.Educational()));
            _choices.Add(new AssemblyRecipeChoice("Thermal generator physically powering actual brush motor",ThermoelectricBridge.GeneratorMotor));
            _choices.Add(new AssemblyRecipeChoice("Two-face passive relaxation / exact-law comparison fixture",ThermoelectricPassiveRelaxation.EducationalGraph));
            _choices.Add(new AssemblyRecipeChoice("Finite amplifier physically loaded by moving-coil speaker",MovingCoilAudioChain.Educational));
            _choices.Add(new AssemblyRecipeChoice("Two unequal cells · actual series pack and passive bleeds",()=>ElectrochemicalCellPair.Educational(ElectrochemicalCellPairTopology.Series)));
            _choices.Add(new AssemblyRecipeChoice("Two unequal cells · actual parallel finite-bus equalization",()=>ElectrochemicalCellPair.Educational(ElectrochemicalCellPairTopology.ParallelFiniteBus)));
            foreach(var experiment in Enum.GetValues<ElectrostaticExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Reciprocal electrostatic actuator/sensor · "+experiment,()=>ElectrostaticRecipes.Create(ElectrostaticDesign.Educational(captured))));
            }
            foreach(var experiment in Enum.GetValues<PiezoelectricExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Reciprocal piezoelectric actuator/sensor · "+experiment,()=>PiezoelectricRecipes.Create(PiezoelectricDesign.Educational(captured))));
            }
            foreach(var experiment in Enum.GetValues<ElectrochemicalCellExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Independent finite-charge electrochemical cell · "+experiment,()=>ElectrochemicalCellRecipes.Create(ElectrochemicalCellDesign.Educational(captured))));
            }
            foreach(var experiment in Enum.GetValues<PhotovoltaicExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Independent finite-carrier photovoltaic · "+experiment,()=>PhotovoltaicRecipes.Create(PhotovoltaicDesign.Educational(captured))));
            }
            foreach(var experiment in Enum.GetValues<ShuntReferenceExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Independent avalanche shunt reference · "+experiment,()=>ShuntReferenceRecipes.Create(ShuntReferenceDesign.Educational(captured))));
            }
            foreach(var experiment in Enum.GetValues<MovingCoilExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Independent moving-coil speaker · "+experiment,()=>MovingCoilRecipes.Create(MovingCoilDesign.Educational(captured))));
            }
            foreach(var experiment in Enum.GetValues<ThermoelectricExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Independent reciprocal two-face thermoelectric · "+experiment,()=>ThermoelectricRecipes.Create(ThermoelectricDesign.Educational(captured))));
            }
            if(!CircuitLabScope.AnalogOnly) foreach(var experiment in Enum.GetValues<WeightedDacExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Independent five-gate weighted DAC · "+experiment,()=>WeightedDacRecipes.Create(WeightedDacDesign.Educational(captured))));
            }
            foreach(var experiment in Enum.GetValues<TrackHoldExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Independent dielectric track/hold · "+experiment,()=>TrackHoldRecipes.Create(TrackHoldDesign.Educational(captured))));
            }
            foreach(var experiment in Enum.GetValues<MuxExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Finite gate-charge analog mux · "+experiment,()=>MuxRecipes.Create(MuxDesign.Educational(captured))));
            }
            foreach(var experiment in Enum.GetValues<OpticalCouplerExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Two-die optical coupler · "+experiment,()=>OpticalCouplerRecipes.Create(OpticalCouplerDesign.Educational(captured))));
            }
            if(!CircuitLabScope.AnalogOnly) foreach(var experiment in Enum.GetValues<DifferentialBusExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Differential shared bus · "+experiment,()=>DifferentialBusRecipes.Create(DifferentialBusDesign.Educational(captured))));
            }
            foreach(var mode in Enum.GetValues<Enf.OcsFFT.Core.Lab.IntegratedCircuits.ChargePumpMode>())
                foreach(var experiment in Enum.GetValues<ChargePumpExperiment>())
                {
                    var capturedMode=mode;
                    var capturedExperiment=experiment;
                    _choices.Add(new AssemblyRecipeChoice("Autonomous charge pump · "+mode+" · "+experiment,()=>ChargePumpRecipes.Create(ChargePumpDesign.Educational(capturedMode,capturedExperiment))));
                }
            foreach(var experiment in Enum.GetValues<MotorDriveExperiment>())
            {
                var captured=experiment;
                _choices.Add(new AssemblyRecipeChoice("Actual motor / shaft experiment · "+experiment,()=>MotorDriveRecipes.Create(MotorDriveDesign.Educational(captured))));
            }
            foreach(var kind in Enum.GetValues<Enf.OcsFFT.Core.Lab.IntegratedCircuits.FunctionalCircuitKind>())
            {
                if(!CircuitLabScope.Includes(kind)) continue;
                var captured=kind;
                _choices.Add(new AssemblyRecipeChoice("Actual external functional circuit · "+kind,()=>FunctionalCircuitRecipes.Create(Enf.OcsFFT.Core.Lab.IntegratedCircuits.FunctionalCircuitDesign.Educational(captured))));
            }
            foreach(var function in Enum.GetValues<Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction>())
            {
                if(!CircuitLabScope.Includes(function)) continue;
                var captured=function;
                _choices.Add(new AssemblyRecipeChoice("Finite-pin educational IC · "+function,()=>GeneralIcRecipes.Wired(captured)));
            }
            if(!CircuitLabScope.AnalogOnly) foreach(var topology in Enum.GetValues<Enf.OcsFFT.Core.Lab.IntegratedCircuits.SwitchedPowerTopology>())
            {
                var captured=topology;
                _choices.Add(new AssemblyRecipeChoice("External discrete power stage · "+topology,()=>SwitchedPowerStageRecipes.Create(Enf.OcsFFT.Core.Lab.IntegratedCircuits.SwitchedPowerStageDesign.Educational(captured))));
            }
            if(!CircuitLabScope.AnalogOnly) _choices.Add(new AssemblyRecipeChoice("Actual boost feedback / shunt fault / external load step",()=>ControlledBoostStageRecipes.Create(Enf.OcsFFT.Core.Lab.IntegratedCircuits.PowerStageControlDesign.Educational())));
            _choices.Add(new AssemblyRecipeChoice("Independent negative adjustable linear regulator",()=>LinearPassRecipes.Wired(Enf.OcsFFT.Core.Lab.IntegratedCircuits.LinearPassPolarity.Negative,true)));
            _choices.Add(new AssemblyRecipeChoice("Compliant relay pressure / thermal feedback",RelayContactRecipes.Wired));
            _choices.Add(new AssemblyRecipeChoice("Explicit optocoupler dielectric / common-mode displacement",DielectricAssemblyRecipes.OptocouplerCommonMode));
            if(!CircuitLabScope.AnalogOnly) _choices.Add(new AssemblyRecipeChoice("Wired digital IC · four SPI frames",AssemblyDigitalFrameProgram.Example));
            foreach(var family in Enum.GetValues<AssemblyAnalogFamily>())
            {
                if(CircuitLabScope.AnalogOnly && (family==AssemblyAnalogFamily.DigitalPotentiometer
                    ||family==AssemblyAnalogFamily.DifferentialTransceiver||family==AssemblyAnalogFamily.WeightedResistorDac)) continue;
                var captured=family;
                _choices.Add(new AssemblyRecipeChoice("Wired analog · "+family,()=>AssemblyAnalogRecipes.Create(captured)));
            }
            _choices.Add(new AssemblyRecipeChoice("Connected connector → regulator → Hall",PhysicalAssemblyRecipes.SupplyConnectorRegulatorHall));
            foreach(var family in Enum.GetValues<InstrumentedFamily>())
            {
                var captured=family;
                _choices.Add(new AssemblyRecipeChoice("Wired "+InstrumentedIdentity.Description(family),()=>PhysicalAssemblyRecipes.Instrumented(captured)));
            }
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var captured=family;
                _choices.Add(new AssemblyRecipeChoice("Wired "+family,()=>PhysicalAssemblyRecipes.Coupled(captured)));
            }
            var root=new DockPanel {Margin=new Thickness(10)};
            var tools=new TabControl {Width=350,Margin=new Thickness(6,0,0,0)};
            DockPanel.SetDock(tools,Dock.Right);
            root.Children.Add(tools);
            var top=new StackPanel();
            top.Children.Add(new TextBlock {Text="Actual editable node graph, not a fixed fixture dispatch. Every physical pin maps explicitly to a node. Representative educational models; NOT manufacturer-qualified parts or the legacy main-document serializer.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            var choice=new WrapPanel();
            choice.Children.Add(new TextBlock {Text="Search recipes",VerticalAlignment=VerticalAlignment.Center});
            choice.Children.Add(_search);
            _recipes.Width=310;
            _recipes.MaxWidth=310;
            choice.Children.Add(_recipes);
            Button(choice,"Install chosen graph",()=>Install((_recipes.SelectedItem as AssemblyRecipeChoice??throw new InvalidOperationException("Choose a recipe.")).Create()));
            tools.Items.Add(new TabItem {Header="Recipes",Content=new ScrollViewer {Content=choice,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
            var wiring=new WrapPanel();
            wiring.Children.Add(new TextBlock {Text="Component / physical pin → node",VerticalAlignment=VerticalAlignment.Center});
            wiring.Children.Add(_component);
            wiring.Children.Add(_pin);
            wiring.Children.Add(_node);
            Button(wiring,"Join terminal",Join);
            wiring.Children.Add(_newNode);
            wiring.Children.Add(_initial);
            Button(wiring,"Split to new node / initial V",Split);
            tools.Items.Add(new TabItem {Header="Wiring",Content=new ScrollViewer {Content=wiring,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
            var placement=new WrapPanel();
            foreach(var pair in new[] {("X m",_pose[0]),("Y m",_pose[1]),("Z m",_pose[2]),("rotation deg",_pose[3])})
            {
                placement.Children.Add(new TextBlock {Text=pair.Item1,VerticalAlignment=VerticalAlignment.Center});
                placement.Children.Add(pair.Item2);
            }
            Button(placement,"Move without rewiring",Move);
            Button(placement,"Add independent part…",Add);
            Button(placement,"Remove selected part",()=>Install(PhysicalAssemblyEdits.Remove(RequireDocument(),RequireComponent().Id)));
            placement.Children.Add(_cutaway);
            tools.Items.Add(new TabItem {Header="Placement",Content=new ScrollViewer {Content=placement,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
            _selection.TextWrapping=TextWrapping.NoWrap;
            _selection.TextTrimming=TextTrimming.CharacterEllipsis;
            _selection.Height=24;
            _selection.SetBinding(FrameworkElement.ToolTipProperty,new System.Windows.Data.Binding("Text") {Source=_selection});
            top.Children.Add(_selection);
            DockPanel.SetDock(top,Dock.Top);
            root.Children.Add(top);
            var bottom=new StackPanel();
            var actions=new StackPanel();
            var transport=new StackPanel {Orientation=Orientation.Horizontal,Height=38};
            bottom.Children.Add(transport);
            Button(actions,"Apply complete graph JSON",Apply);
            Button(actions,"Load assembly…",Load);
            Button(actions,"Save reviewed assembly…",()=>Save("physical-assembly.json",()=>PhysicalAssemblyJson.Write(RequireDocument())));
            Button(actions,"Edit selected analog construction…",()=> {
                var editor=new AssemblyAnalogEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Review accepted analog operating point",()=>_report.Text=AssemblyAnalogOperatingReview.Describe(RequireRun(),Math.Max(0,_history.SelectedIndex))+"\n"+AssemblyAnalogOperatingReview.Extremes(RequireRun()));
            Button(actions,"Design independent external power stage…",()=>
            {
                var editor=new PowerStageDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual switched power stage…",()=>new PowerStageInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Design actual timer / comparator / converter / audio circuits…",()=>
            {
                var editor=new FunctionalCircuitDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Design actual shared-energy pump cascade…",()=>
            {
                var editor=new ChargePumpCascadeWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Design autonomous pump / actual flying capacitor…",()=>
            {
                var editor=new ChargePumpDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual autonomous pump / fixed package…",()=>
            {
                var editor=new ChargePumpEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Design actual shared-energy optical cascade…",()=>
            {
                var editor=new OpticalCouplerCascadeWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Design reciprocal moving-coil speaker…",()=>
            {
                var editor=new MovingCoilDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual voice-coil physics / fixed basket…",()=>
            {
                var editor=new MovingCoilEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Design finite-charge battery / polarization…",()=>
            {
                var editor=new ElectrochemicalCellDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual cell / independent case…",()=>
            {
                var editor=new ElectrochemicalCellEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual charge / chemical work / heat…",()=>new ElectrochemicalCellInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Design reciprocal electrostatic actuator/sensor…",()=>
            {
                var editor=new ElectrostaticDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual independent electrostatic…",()=>
            {
                var editor=new ElectrostaticEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual piezo charge / motion / thermal work…",()=>new ElectrostaticInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Design reciprocal piezoelectric actuator/sensor…",()=>
            {
                var editor=new PiezoelectricDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual independent piezoelectric…",()=>
            {
                var editor=new PiezoelectricEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual piezo charge / motion / thermal work…",()=>new PiezoelectricInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Design optical photovoltaic / photodiode…",()=>
            {
                var editor=new PhotovoltaicDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual photovoltaic / optical program…",()=>
            {
                var editor=new PhotovoltaicEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual photon / carrier / power balance…",()=>new PhotovoltaicInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Design avalanche shunt reference…",()=>
            {
                var editor=new ShuntReferenceDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual avalanche shunt reference…",()=>
            {
                var editor=new ShuntReferenceEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual reference charge / thermal energy…",()=>new ShuntReferenceInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Inspect actual speaker motion / acoustic energy…",()=>new MovingCoilInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Design reciprocal two-face thermoelectric…",()=>
            {
                var editor=new ThermoelectricDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual thermoelectric physics and ceramic package…",()=>
            {
                var editor=new ThermoelectricEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual thermoelectric heat/entropy…",()=>new ThermoelectricInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Design independent finite-gate weighted resistor DAC…",()=>
            {
                var editor=new WeightedDacDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual weighted DAC and fixed package…",()=>
            {
                var editor=new WeightedDacEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual weighted DAC/reference/energy…",()=>new WeightedDacInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Design independent dielectric track/hold…",()=>
            {
                var editor=new TrackHoldDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual track/hold and fixed package…",()=>
            {
                var editor=new TrackHoldEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual track/hold fields and physical power…",()=>new TrackHoldInspectorWindow(RequireRun()) {Owner=this}.ShowDialog());
            Button(actions,"Design finite gate-charge analog multiplexer…",()=>
            {
                var editor=new MuxDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual mux / independent fixed package…",()=>
            {
                var editor=new MuxEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual mux / gate charge / loading…",()=>new MuxInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Design independent two-die optical coupling…",()=>
            {
                var editor=new OpticalCouplerDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual optical coupler / independent package…",()=>
            {
                var editor=new OpticalCouplerEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual optical / two-die energy…",()=>new OpticalCouplerInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Edit independent differential link / package…",()=>
            {
                var editor=new DifferentialLinkEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual differential bus / contention…",()=>new DifferentialBusInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Design independent differential bus…",()=>
            {
                var editor=new DifferentialBusDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual autonomous pump / charge transfer…",()=>new ChargePumpInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Design actual motor / independent shaft load…",()=>
            {
                var editor=new MotorDriveDesignerWindow {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Edit actual motor / load / fixed-moving body…",()=>
            {
                var editor=new BrushMotorEditorWindow(RequireDocument(),RequireComponent().Id) {Owner=this};
                if(editor.ShowDialog()==true) Install(editor.Result);
            });
            Button(actions,"Inspect actual motor / shaft / regeneration…",()=>new BrushMotorInspectorWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Inspect actual functional circuit signals / feedback…",()=>new FunctionalCircuitInspectorWindow(RequireRun()) {Owner=this}.ShowDialog());
            Button(actions,"Inspect actual general IC pins / events / heat…",()=>new PhysicalGeneralIcWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Inspect actual signed linear regulator…",()=>new PhysicalLinearPassWindow(RequireRun()) {Owner=this}.ShowDialog());
            Button(actions,"Power / general IC evidence library…",()=>new IntegratedCircuitLibraryWindow {Owner=this}.ShowDialog());
            Button(actions,"Inspect actual compliant relay contacts…",()=>new PhysicalRelayContactWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Inspect actual dielectric / thermal paths…",()=>new PhysicalDielectricWindow(RequireRun(),_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(actions,"Export analog interval receipts…",()=>Save("assembly-analog-receipts.csv",()=>AssemblyAnalogReceipts.Csv(RequireRun())));
            Button(actions,"Export analog model/package evidence…",()=>Save("assembly-analog-evidence.csv",()=>AssemblyAnalogEvidence.Csv(RequireDocument())));
            Button(actions,"Export independent construction ledger…",()=>Save("assembly-construction-ledger.csv",()=>AssemblyConstructionLedger.Csv(RequireDocument())));
            Button(transport,"Solve actual graph",()=>Start(false));
            Button(transport,"Same graph / half step",()=>Start(true));
            var cancel=new Button {Content="Cancel",Margin=new Thickness(4)};
            cancel.Click+=(s,e)=>_worker?.Cancel();
            transport.Children.Add(cancel);
            Button(actions,"Export node / pin / state CSV…",()=>Save("physical-assembly-history.csv",()=>RequireRun().Csv()));
            Button(actions,"Reconstruct KCL / work",()=>_report.Text=PhysicalAssemblyAudit.Inspect(RequireRun()));
            tools.Items.Add(new TabItem {Header="Tools",Content=new ScrollViewer {Content=actions,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
            var probes=new WrapPanel();
            _probeKind.ItemsSource=Enum.GetValues<AssemblyProbeKind>();
            _probeKind.SelectedItem=AssemblyProbeKind.DifferentialVoltage;
            probes.Children.Add(new TextBlock {Text="Explicit probe",VerticalAlignment=VerticalAlignment.Center});
            probes.Children.Add(_probeKind);
            probes.Children.Add(new TextBlock {Text="node / pin / state / observation",VerticalAlignment=VerticalAlignment.Center});
            probes.Children.Add(_probeFirst);
            probes.Children.Add(new TextBlock {Text="minus node",VerticalAlignment=VerticalAlignment.Center});
            probes.Children.Add(_probeSecond);
            probes.Children.Add(new TextBlock {Text="threshold SI",VerticalAlignment=VerticalAlignment.Center});
            probes.Children.Add(_probeThreshold);
            Button(probes,"Probe statistics / crossing brackets",InspectProbe);
            Button(probes,"Export selected probe…",()=>Save("assembly-probe.csv",()=>Probe().Csv()));
            tools.Items.Add(new TabItem {Header="Probes",Content=new ScrollViewer {Content=probes,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
            _status.TextWrapping=TextWrapping.NoWrap;
            _status.TextTrimming=TextTrimming.CharacterEllipsis;
            _status.Height=24;
            _status.SetBinding(FrameworkElement.ToolTipProperty,new System.Windows.Data.Binding("Text") {Source=_status});
            bottom.Children.Add(_status);
            DockPanel.SetDock(bottom,Dock.Bottom);
            root.Children.Add(bottom);
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(.48,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(6)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(.52,GridUnitType.Star)});
            var editors=new TabControl();
            editors.Items.Add(new TabItem {Header="Full graph / model / package JSON",Content=_json});
            editors.Items.Add(new TabItem {Header="Topology / equations / limits",Content=_report});
            editors.Items.Add(new TabItem {Header="Selected endpoint physical currents",Content=_selected});
            grid.Children.Add(editors);
            var splitter=new GridSplitter {Width=6,HorizontalAlignment=HorizontalAlignment.Stretch};
            Grid.SetColumn(splitter,1);
            grid.Children.Add(splitter);
            var result=new Grid();
            result.RowDefinitions.Add(new RowDefinition {Height=new GridLength(.65,GridUnitType.Star)});
            result.RowDefinitions.Add(new RowDefinition {Height=new GridLength(.35,GridUnitType.Star)});
            result.Children.Add(_viewport);
            Grid.SetRow(_history,1);
            result.Children.Add(_history);
            Grid.SetColumn(result,2);
            grid.Children.Add(result);
            root.Children.Add(grid);
            Content=root;
            _recipes.ItemsSource=_choices;
            _recipes.SelectedIndex=0;
            _search.TextChanged+=(s,e)=>_recipes.ItemsSource=_choices.Where(c=>c.Name.Contains(_search.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
            _component.SelectionChanged+=(s,e)=>SelectComponent();
            _history.SelectionChanged+=(s,e)=>Preview();
            _cutaway.Checked+=(s,e)=>Preview();
            _cutaway.Unchecked+=(s,e)=>Preview();
            _json.TextChanged+=(s,e)=> {
                if(_installing) return;
                _document=null;
                _run=null;
                _dielectricRefinementPrior=null;
                _history.ItemsSource=null;
                _selected.ItemsSource=null;
                _viewport.Clear("Edited graph: old topology, geometry and accepted evidence invalidated.");
                _report.Text="Apply complete graph JSON before further editing or solving.";
                _status.Text="Unreviewed graph JSON. No stale solve or old geometry is retained as matching evidence.";
            };
            Closing+=(s,e)=> {
                if(_worker==null) return;
                _worker.Cancel();
                e.Cancel=true;
                _status.Text="Cancellation requested; close after coupled solve stops.";
            };
            Install(PhysicalAssemblyRecipes.SupplyConnectorRegulatorHall());
        }
        private void Button(Panel panel,string title,Action action)
        {
            if(CircuitLabScope.AnalogOnly && (title.Contains("SPI",StringComparison.OrdinalIgnoreCase)
                ||title.Contains("DAC",StringComparison.OrdinalIgnoreCase)||title.Contains("digital",StringComparison.OrdinalIgnoreCase)
                ||title.Contains("differential bus",StringComparison.OrdinalIgnoreCase))) return;
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(6,3,6,3)};
            if(panel is StackPanel stack&&stack.Orientation==Orientation.Vertical)
                button.Content=new TextBlock {Text=title,TextWrapping=TextWrapping.Wrap};
            button.Click+=(s,e)=>Guard(action);
            _buttons.Add(button);
            panel.Children.Add(button);
        }
        private void Install(PhysicalAssemblyDocument document)
        {
            _installing=true;
            try
            {
                new AssemblyUnknownLayout(document);
                _document=document;
                _run=null;
                _dielectricRefinementPrior=null;
                _json.Text=PhysicalAssemblyJson.Write(document);
                _component.ItemsSource=document.Components;
                _component.SelectedIndex=0;
                _node.ItemsSource=document.Nodes;
                _node.SelectedIndex=0;
                _history.ItemsSource=null;
                _selected.ItemsSource=null;
                _report.Text=PhysicalAssemblyAudit.Topology(document);
                _status.Text="Reviewed arbitrary graph. Source recipes are editable starting documents, not hardwired solver fixtures. Changing any pin/placement invalidates prior results.";
            }
            finally { _installing=false; }
            SelectComponent();
            Preview();
        }
        private PhysicalAssemblyDocument RequireDocument() => _document??throw new InvalidOperationException("Apply a matching complete graph first.");
        private PhysicalAssemblyRun RequireRun() => _run??throw new InvalidOperationException("No matching accepted arbitrary-graph run.");
        private AssemblyComponent RequireComponent() => _component.SelectedItem as AssemblyComponent??throw new InvalidOperationException("Select a stable component identity.");
        private void SelectComponent()
        {
            if(_component.SelectedItem is not AssemblyComponent part) return;
            _pin.ItemsSource=part.PinIds;
            _pin.SelectedIndex=0;
            _pose[0].Text=N(part.Pose.X);
            _pose[1].Text=N(part.Pose.Y);
            _pose[2].Text=N(part.Pose.Z);
            _pose[3].Text=N(part.Pose.Degrees);
            _selection.Text=part.Id+" · "+part.FamilyName+" · "+string.Join(", ",part.PinIds.Select(pin=>pin+" → "+part.Node(pin)));
            Preview();
        }
        private void Join()
        {
            string pin=_pin.SelectedItem as string??throw new InvalidOperationException("Select a physical pin.");
            var node=_node.SelectedItem as AssemblyNode??throw new InvalidOperationException("Select an explicit target node.");
            Install(PhysicalAssemblyEdits.Rewire(RequireDocument(),RequireComponent().Id,pin,node.Id));
        }
        private void Split()
        {
            string pin=_pin.SelectedItem as string??throw new InvalidOperationException("Select a physical pin.");
            Install(PhysicalAssemblyEdits.SplitTerminal(RequireDocument(),RequireComponent().Id,pin,_newNode.Text.Trim(),Number(_initial.Text)));
        }
        private void Move() => Install(PhysicalAssemblyEdits.Move(RequireDocument(),RequireComponent().Id,new AssemblyPose(Number(_pose[0].Text),Number(_pose[1].Text),Number(_pose[2].Text),Number(_pose[3].Text))));
        private void Add()
        {
            var dialog=new AssemblyPartEditorWindow(RequireDocument()) {Owner=this};
            if(dialog.ShowDialog()==true) Install(dialog.Result);
        }
        private void Apply() => Install(PhysicalAssemblyJson.Read(_json.Text));
        private void Start(bool refinement)
        {
            if(_worker!=null) throw new InvalidOperationException("A coupled solve is active.");
            var document=RequireDocument();
            if(document.Components.Any(part=>!CircuitLabScope.Includes(part.Analog)))
                throw new InvalidOperationException(CircuitLabScope.DeferredReason+" Existing records can still be opened and saved.");
            var prior=refinement?RequireRun():null;
            _=SolveAsync(document,prior);
        }
        private async Task SolveAsync(PhysicalAssemblyDocument document,PhysicalAssemblyRun prior)
        {
            _worker=new CancellationTokenSource();
            Busy(true);
            try
            {
                _status.Text="Solving actual electrical nodes and internal physical states together…";
                var token=_worker.Token;
                var run=await Task.Run(()=>PhysicalAssemblyRun.Solve(document,token,prior==null?null:prior.MaximumStep*.5),token);
                _run=run;
                _dielectricRefinementPrior=prior;
                _history.ItemsSource=run.Samples.Select(s=>new {Time_s=s.Seconds,Receipt=s.HasIntervalReceipt,ScaledResidual=s.ResidualNorm,Newton=s.NewtonIterations}).ToArray();
                _history.SelectedIndex=run.Samples.Count-1;
                _report.Text=(prior==null?"":prior.Compare(run)+"\n")+run.Describe()+"\n"+AssemblyAnalogReceipts.Describe(run);
                _status.Text="Accepted numerical network history. No compilation/runtime/manufacturer validation claim; inspect full terminal KCL and method receipts.";
                Preview();
            }
            catch(OperationCanceledException) { _status.Text="Coupled solve cancelled."; }
            catch(Exception ex) { _status.Text="Coupled graph refused: "+ex.Message; }
            finally
            {
                _worker.Dispose();
                _worker=null;
                Busy(false);
            }
        }
        private void Busy(bool busy)
        {
            _json.IsReadOnly=busy;
            _recipes.IsEnabled=!busy;
            _search.IsEnabled=!busy;
            _component.IsEnabled=!busy;
            _node.IsEnabled=!busy;
            _pin.IsEnabled=!busy;
            _probeKind.IsEnabled=!busy;
            _probeFirst.IsEnabled=!busy;
            _probeSecond.IsEnabled=!busy;
            _probeThreshold.IsEnabled=!busy;
            foreach(var button in _buttons) button.IsEnabled=!busy;
        }
        private void Preview()
        {
            if(_installing||_document==null) return;
            PhysicalAssemblySnapshot state=_run!=null&&_history.SelectedIndex>=0?_run.Samples[_history.SelectedIndex]:null;
            string selected=(_component.SelectedItem as AssemblyComponent)?.Id;
            _viewport.SetAssembly(PhysicalAssemblyVisual.Create(_document,_run,state,_cutaway.IsChecked==true,selected),PhysicalAssemblyVisual.Span(_document),"Wires visualize explicit node identities only; crossings are not connections. Routes are illustrative, not a clearance/manufacturing validation. Hybrid next-state graphics may differ from preceding interval current.");
            if(state==null) return;
            var rows=new List<object>();
            foreach(var node in state.NodeVolts) rows.Add(new {Name="node."+node.Key,Value=node.Value,Unit="V"});
            foreach(var pin in state.TerminalCurrents) rows.Add(new {Name="into-device."+pin.Key,Value=pin.Value,Unit="A"});
            foreach(var observation in state.Observations) rows.Add(new {Name=observation.Key,Value=observation.Value.Value,Unit=observation.Value.Unit});
            _selected.ItemsSource=rows;
        }
        private AssemblyProbeSeries Probe()
        {
            var run=RequireRun();
            if(_probeKind.SelectedItem is not AssemblyProbeKind kind) throw new ArgumentException("Choose an explicit probe kind.");
            string component=kind==AssemblyProbeKind.DifferentialVoltage?null:RequireComponent().Id;
            var probe=new AssemblyProbeDefinition("selected-probe",kind,component,_probeFirst.Text.Trim(),_probeSecond.Text.Trim());
            return probe.Extract(run);
        }
        private void InspectProbe()
        {
            var series=Probe();
            _report.Text=series.Describe(Number(_probeThreshold.Text));
            _status.Text="Probe uses actual node differences / into-device pin currents / accepted internal states. Missing initial current is blank; threshold crossings are represented brackets, not localized physical events.";
        }
        private void Load()
        {
            var dialog=new Microsoft.Win32.OpenFileDialog {Filter="Physical assembly JSON (*.json)|*.json"};
            if(dialog.ShowDialog(this)!=true) return;
            if(new FileInfo(dialog.FileName).Length>4194304) throw new ArgumentException("Assembly file exceeds supported byte budget.");
            Install(PhysicalAssemblyJson.Read(File.ReadAllText(dialog.FileName)));
        }
        private void Save(string name,Func<string> content)
        {
            string text=content();
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter=name.EndsWith(".csv",StringComparison.Ordinal)?"CSV (*.csv)|*.csv":"JSON (*.json)|*.json"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
        private void Guard(Action action)
        {
            try { action(); }
            catch(Exception ex) { _status.Text="Refused: "+ex.Message; }
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI number required.");
            return value;
        }
    }
}
