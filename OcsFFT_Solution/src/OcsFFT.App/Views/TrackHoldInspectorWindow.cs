using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Microsoft.Win32;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class TrackHoldInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly ComboBox _part=new ComboBox {MinWidth=160,Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {MinWidth=140,Margin=new Thickness(4)};
        private readonly Slider _endpoint=new Slider {Minimum=1,TickFrequency=1,IsSnapToTickEnabled=true,Width=180,Margin=new Thickness(4)};
        private readonly TextBox _frequency=new TextBox {Width=80,Text="1000",Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontFamily=new System.Windows.Media.FontFamily("Consolas"),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TrackHoldTracePlot _plot=new TrackHoldTracePlot();
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private string _csv="";
        public TrackHoldInspectorWindow(PhysicalAssemblyRun run)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            if(run.Samples.Count<2) throw new ArgumentException("Actual noninitial accepted track/hold trajectory required.");
            Title="Actual independent track/hold / hold charge / dielectric memory / physical rail power";
            Width=1280;
            Height=900;
            var root=new DockPanel();
            var controls=new WrapPanel();
            DockPanel.SetDock(controls,Dock.Top);
            root.Children.Add(controls);
            controls.Children.Add(_part);
            foreach(var part in run.Document.Components.Where(p=>p.Analog?.TrackHold!=null)) _part.Items.Add(part.Id);
            if(_part.Items.Count==0) throw new ArgumentException("No independent dielectric track/hold in actual graph.");
            _part.SelectedIndex=0;
            _endpoint.Maximum=run.Samples.Count-1;
            _endpoint.Value=_endpoint.Maximum;
            controls.Children.Add(_endpoint);
            controls.Children.Add(_quantity);
            foreach(var q in Enum.GetValues<TrackHoldQuantity>()) _quantity.Items.Add(q);
            _quantity.SelectedItem=TrackHoldQuantity.HoldVolts;
            Button(controls,"Actual interval / closed package",Interval);
            Button(controls,"Conditional RC scales (explicit 1 kohm)",()=> {var m=Part().Analog.TrackHold;var r=new TrackHoldTimeScales(m,1000,m.V("referenceKelvin"),m.V("maximumStep"));Show(r.Describe(),r.Csv());});
            Button(controls,"Actual all-pin endpoint",()=> {var r=new TrackHoldSnapshot(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Mixed frontend/converter energy",()=> {var r=new TrackHoldCompositeEnergy(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual trace",Trace);
            Button(controls,"Initial inventory (no solve)",()=> {var r=new TrackHoldInitialInventory(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent thermal partition",()=> {var r=new TrackHoldThermalReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Support margins",()=> {var r=new TrackHoldSupportReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent command sampling",()=> {var r=new TrackHoldDecisionReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Interval-used command occupancy",()=> {var r=new TrackHoldOccupancyReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Observed 10 mV acquisition windows",()=> {var r=new TrackHoldAcquisitionReview(_run,Id(),.01);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual loaded ADC apertures",()=> {var adc=_run.Document.Components.Single(p=>p.Analog?.GeneralIc?.Function==Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.ParallelAdc8);var r=new TrackHoldAdcReview(_run,Id(),adc.Id);Show(r.Describe(),r.Csv());});
            Button(controls,"Separate IN-to-OUT admittance sweep",()=> {var r=new TrackHoldResponseSweep(_run,Id(),Index(),"IN","OUT",10,1e6,81);Show(r.Describe(),r.Csv());});
            Button(controls,"Separate sampling-channel law curve",()=> {var m=Part().Analog.TrackHold;var r=new TrackHoldLawCurve(m,m.V("referenceKelvin"),0,m.V("maximumGateVolts"),101);Show(r.Describe(),r.Csv());});
            Button(controls,"All-window work",()=> {var r=new TrackHoldHistory(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Running energy",()=> {var r=new TrackHoldCumulativeReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Whole circuit work",()=> {var r=new TrackHoldNetworkReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Independent H current / droop",()=> {var r=new TrackHoldNodeReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent dielectric equation",()=> {var r=new TrackHoldAbsorptionReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent gate charge",()=> {var r=new TrackHoldGateReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent rail buffer",()=> {var r=new TrackHoldBufferReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent field inventory",()=> {var r=new TrackHoldFieldInventory(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent field identities",()=> {var r=new TrackHoldFieldReview(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"All-six-pin charge/work",()=> {var r=new TrackHoldPortReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual source work",()=> {var r=new TrackHoldSourceReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual topology",()=> {var r=new TrackHoldTopologyReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Fixed package",()=> {var r=new TrackHoldPackageReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Swept lead-axis clearances",()=> {var r=new IcCircuitLeadGeometry(Part().Analog.Package);Show(r.Describe(),r.Csv());});
            Button(controls,"Export fixed six-pin OBJ",()=>Save("track-hold-package.obj","OBJ|*.obj",new IcPackageMesh(Part().Analog.Package).Obj(Part().Pose)));
            Button(controls,"Original scalar evidence",()=> {var r=new TrackHoldEvidenceReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Source/chamber edges",()=> {var r=new TrackHoldClockReview(_run);Show(r.Describe(),r.Csv());});
            controls.Children.Add(new TextBlock {Text="Separate Hz",VerticalAlignment=VerticalAlignment.Center});
            controls.Children.Add(_frequency);
            Button(controls,"Separate differential six-port response",Local);
            Button(controls,"Separate explicit unit-IN loaded response",()=>
            {
                if(!double.TryParse(_frequency.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double hz)) throw new ArgumentException("Separate positive frequency required.");
                var local=new TrackHoldLocalResponse(_run,Id(),Index(),hz);
                var terms=local.Pins.Where(p=>p!="VSS").Select(p=>new GeneralIcLocalTermination(p,10000,p=="IN"?System.Numerics.Complex.One:System.Numerics.Complex.Zero));
                var r=new TrackHoldLoadedResponse(local,terms);
                Show(r.Describe(),r.Csv());
            });
            Button(controls,"Export visible CSV",()=> {if(string.IsNullOrEmpty(_csv)) throw new ArgumentException("Visible review has no CSV.");Save("actual-track-hold-evidence.csv","CSV|*.csv",_csv);});
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual hold/gate/DA trace",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Actual six-pin exterior package",Content=_view});
            var grid=new Grid();
            grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            grid.Children.Add(tabs);
            Grid.SetRow(_report,1);
            grid.Children.Add(_report);
            root.Children.Add(grid);
            Content=root;
            _endpoint.ValueChanged+=(_,__)=>Guard(Interval);
            _part.SelectionChanged+=(_,__)=>Guard(Interval);
            Interval();
            Trace();
        }
        private string Id() => _part.SelectedItem as string??throw new ArgumentException("Choose actual track/hold component.");
        private int Index() => (int)Math.Round(_endpoint.Value);
        private Enf.OcsFFT.Core.Lab.Domain.AssemblyComponent Part() => _run.Document.Components.Single(p=>p.Id==Id());
        private void Interval()
        {
            var r=new TrackHoldInterval(_run,Id(),Index());
            _view.SetAssembly(TrackHoldVisual.Create(Part(),_run,_run.Samples[Index()],true),Part().Span*1.3,
                "Closed six-pin educational package. Sampling gate, dielectric storage and temperature remain numerical evidence below; internal plates are not displayed. OUT draws energy through real supply rail resistors.");
            Show(r.Describe(),new TrackHoldHistory(_run,Id(),Index()-1,Index()).Csv());
        }
        private void Trace()
        {
            var r=new TrackHoldTrace(_run,Id(),(TrackHoldQuantity)_quantity.SelectedItem);
            _plot.Set(r);
            Show(r.Describe(),r.Csv());
        }
        private void Local()
        {
            if(!double.TryParse(_frequency.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double hz)) throw new ArgumentException("Explicit separate response frequency required.");
            var r=new TrackHoldLocalResponse(_run,Id(),Index(),hz);
            Show(r.Describe(),r.Csv());
        }
        private void Show(string text,string csv) {_report.Text=text;_csv=csv;}
        private void Save(string name,string filter,string text)
        {
            var dialog=new SaveFileDialog {FileName=name,Filter=filter};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
        private void Button(Panel panel,string label,Action action)
        {
            var button=new Button {Content=label,Padding=new Thickness(5),Margin=new Thickness(3)};
            button.Click+=(_,__)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception e) {MessageBox.Show(this,e.Message,"Track/hold evidence request refused",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
    }
}
