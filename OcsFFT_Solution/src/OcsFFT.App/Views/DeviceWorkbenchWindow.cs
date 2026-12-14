using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DeviceCoefficientRow
    {
        public string Key { get; set; }
        public string Value { get; set; }
        public string Unit { get; set; }
        public string Meaning { get; set; }
        public string Evidence { get; set; }
    }
    internal sealed partial class DeviceWorkbenchWindow : Window
    {
        private DeviceExperiment _installed;
        private DeviceExperiment _reviewed;
        private DeviceRun _run;
        private CancellationTokenSource _cancellation;
        private readonly ComboBox _family=Choice(Enum.GetValues<DeviceFamily>());
        private readonly ComboBox _polarity=Choice(Enum.GetValues<DevicePolarity>());
        private readonly ComboBox _body=Choice(Enum.GetValues<DeviceBodyStyle>());
        private readonly ObservableCollection<DeviceCoefficientRow> _coefficients=new ObservableCollection<DeviceCoefficientRow>();
        private readonly DataGrid _coefficientGrid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,MinHeight=220};
        private readonly Dictionary<string,TextBox> _fixtureFields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly Dictionary<string,TextBox> _packageFields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly StackPanel _editor=new StackPanel();
        private readonly DevicePackageViewport _viewport=new DevicePackageViewport();
        private readonly DeviceTraceView _trace=new DeviceTraceView();
        private readonly DataGrid _terminalReadout=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly TextBlock _cursorLabel=new TextBlock {Margin=new Thickness(5),TextWrapping=TextWrapping.Wrap};
        private readonly Slider _cursor=new Slider {Minimum=0,Maximum=.001,Margin=new Thickness(5)};
        private readonly Button _solve=new Button {Content="Run connected device circuit",Margin=new Thickness(4),IsEnabled=false};
        private readonly Button _create=new Button {Content="Create educational model + separate body",Margin=new Thickness(4)};
        public DeviceWorkbenchWindow()
        {
            Title="Three-terminal semiconductor physics · educational, isothermal, unsourced";
            Width=1450;
            Height=940;
            MinWidth=1000;
            MinHeight=650;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(10)};
            var banner=Note("BJT: Ebers-Moll and diffusion charge. MOSFET: square-law channel/body diode and charge. IGBT: independent carrier-relaxation macro, not MOSFET alias. No manufacturer part number, SOA, avalanche or self-heating. Isolated connected workbench, not project placement.");
            DockPanel.SetDock(banner,Dock.Top);
            root.Children.Add(banner);
            var selector=new WrapPanel();
            selector.Children.Add(_family);
            selector.Children.Add(_polarity);
            selector.Children.Add(_body);
            selector.Children.Add(_create);
            DockPanel.SetDock(selector,Dock.Top);
            root.Children.Add(selector);
            var footer=new StackPanel();
            var actions=new WrapPanel();
            var review=MakeButton("Review explicit inputs");
            var cancel=MakeButton("Cancel solve");
            var load=MakeButton("Load experiment JSON…");
            var save=MakeButton("Save reviewed JSON…");
            var report=MakeButton("Export report…");
            var terminals=MakeButton("Export accepted terminals CSV…");
            var balances=MakeButton("Export power/residual CSV…");
            var nodes=MakeButton("Export node values CSV…");
            foreach(var button in new[] {review,_solve,cancel,load,save,report,terminals,balances,nodes}) actions.Children.Add(button);
            AddCharacterizationActions(actions);
            footer.Children.Add(actions);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var layout=new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(440)});
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            layout.Children.Add(new ScrollViewer {Content=_editor,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            var tabs=new TabControl {Margin=new Thickness(8,0,0,0)};
            var physical=new DockPanel();
            var clock=new StackPanel();
            clock.Children.Add(_cursorLabel);
            clock.Children.Add(_cursor);
            DockPanel.SetDock(clock,Dock.Bottom);
            physical.Children.Add(clock);
            physical.Children.Add(_viewport);
            tabs.Items.Add(new TabItem {Header="Independent physical package",Content=physical});
            tabs.Items.Add(new TabItem {Header="Accepted trace",Content=_trace});
            tabs.Items.Add(new TabItem {Header="Accepted terminal readout",Content=_terminalReadout});
            tabs.Items.Add(new TabItem {Header="Laws / provenance / residuals",Content=_report});
            Grid.SetColumn(tabs,1);
            layout.Children.Add(tabs);
            root.Children.Add(layout);
            Content=root;
            foreach(var column in new[] {"Key","Value","Unit","Meaning","Evidence"})
                _coefficientGrid.Columns.Add(new DataGridTextColumn {
                    Header=column,Binding=new System.Windows.Data.Binding(column),IsReadOnly=column!="Value",
                    Width=new DataGridLength(column=="Meaning"||column=="Evidence"?220:column=="Key"?185:110)
                });
            _coefficientGrid.CellEditEnding+=(s,e)=>Invalidate();
            _create.Click+=(s,e)=>Create();
            review.Click+=(s,e)=>Review();
            _solve.Click+=async (s,e)=>await SolveAsync();
            cancel.Click+=(s,e)=>_cancellation?.Cancel();
            load.Click+=(s,e)=>Load();
            save.Click+=(s,e)=>Export("device-experiment.json","JSON (*.json)|*.json",()=>DeviceExperimentJson.Write(RequireReview()));
            report.Click+=(s,e)=>Export("device-report.txt","Text (*.txt)|*.txt",()=>_run?.Report()??Describe(RequireReview()));
            terminals.Click+=(s,e)=>Export("device-terminals.csv","CSV (*.csv)|*.csv",()=>RequireRun().TerminalCsv());
            balances.Click+=(s,e)=>Export("device-balances.csv","CSV (*.csv)|*.csv",()=>RequireRun().BalanceCsv());
            nodes.Click+=(s,e)=>Export("device-nodes.csv","CSV (*.csv)|*.csv",()=>RequireRun().NodesCsv());
            _cursor.ValueChanged+=(s,e)=>ShowCursor();
            Closed+=(s,e)=>_cancellation?.Cancel();
            Create();
        }
        private void Create()
        {
            if(_cancellation!=null) return;
            try
            {
                var family=(DeviceFamily)_family.SelectedItem;
                var model=EducationalDevices.Create(family,(DevicePolarity)_polarity.SelectedItem);
                var package=DevicePhysicalPackage.Educational((DeviceBodyStyle)_body.SelectedItem);
                Install(new DeviceExperiment(model,package,DeviceFixtureSettings.Educational(family)));
            }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Model creation refused: "+ex.Message; }
        }
        private void Install(DeviceExperiment experiment)
        {
            Invalidate();
            _installed=experiment;
            _editor.Children.Clear();
            _fixtureFields.Clear();
            _packageFields.Clear();
            _coefficients.Clear();
            _editor.Children.Add(Note("Independent exact model coefficients (SI). Editing creates a UserDefined coefficient; no table hFE is converted into intrinsic transport parameters automatically."));
            foreach(var parameter in experiment.Model.Parameters)
                _coefficients.Add(new DeviceCoefficientRow {
                    Key=parameter.Name,Value=N(parameter.Typ),Unit=parameter.Unit,
                    Meaning=DeviceParameterRules.Find(experiment.Model.Family,parameter.Name).Meaning,Evidence=parameter.Provenance.ToString()
                });
            _coefficientGrid.ItemsSource=_coefficients;
            _editor.Children.Add(_coefficientGrid);
            var physical=new StackPanel();
            var p=experiment.Package;
            _packageFields.Add("width",Field(physical,"Body width [m]",p.WidthMetres));
            _packageFields.Add("depth",Field(physical,"Body depth [m]",p.DepthMetres));
            _packageFields.Add("height",Field(physical,"Body height [m]",p.HeightMetres));
            _packageFields.Add("tabWidth",Field(physical,"Tab width [m]",p.TabWidthMetres));
            _packageFields.Add("tabHeight",Field(physical,"Tab height [m]",p.TabHeightMetres));
            _packageFields.Add("tabThickness",Field(physical,"Tab thickness [m]",p.TabThicknessMetres));
            physical.Children.Add(Note("Body edits do not rescale or remap terminals. Pin endpoints/permutation and isolated/electrical tab binding are explicit in JSON. A smaller body that excludes its pins is refused."));
            _editor.Children.Add(new Expander {Header="Independent body and tab dimensions",Content=physical,Margin=new Thickness(4)});
            var fixture=new StackPanel();
            var f=experiment.Fixture;
            var settings=f.Solve;
            string[] keys={"supply","loadR","controlR","returnR","outputC","bleederR","low","high","on","rise","off","fall","step","duration","residual"};
            double[] values={f.SupplyVolts,f.LoadResistanceOhms,f.ControlResistanceOhms,f.ReturnResistanceOhms,f.OutputCapacitanceFarads,f.OutputBleederOhms,
                f.InputLowVolts,f.InputHighVolts,f.TurnOnSeconds,f.RiseSeconds,f.TurnOffSeconds,f.FallSeconds,settings.MaximumStepSeconds,settings.DurationSeconds,settings.ResidualToleranceAmps};
            for(int i=0;i<keys.Length;i++) _fixtureFields.Add(keys[i],Field(fixture,keys[i]+" [SI]",values[i]));
            fixture.Children.Add(Note("Common-emitter/source circuit: supply through load R to output, drive through control R, return through explicit R to datum. Output has explicit C and parallel bleeder. P-device fixture reverses supply and drive signs. Initial state is DC equilibrium."));
            _editor.Children.Add(new Expander {Header="Explicit connected fixture and time settings",Content=fixture,IsExpanded=true,Margin=new Thickness(4)});
            Review();
        }
    }
}
