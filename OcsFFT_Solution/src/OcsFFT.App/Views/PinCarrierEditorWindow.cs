using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PinCarrierEditorWindow : Window
    {
        private readonly PartValue _initial;
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly TextBox _description=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly DataGrid _grid=new DataGrid {IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,CanUserDeleteRows=false};
        private readonly Button _accept=new Button {Content="Accept reviewed PIN carrier model",IsEnabled=false,Margin=new Thickness(5)};
        private PartValue _reviewed;
        private PinCarrierCharacteristic _characteristic;
        public PartValue ConfiguredValue { get; private set; }
        public PinCarrierEditorWindow(PartValue initial)
        {
            _initial=initial??throw new ArgumentNullException(nameof(initial));
            if(initial.Junction?.Pin==null) throw new ArgumentException("Explicit independent PIN carrier coefficients are required.");
            Title="PIN intrinsic-region charge control · explicit educational model";
            Width=1160; Height=840; MinWidth=860; MinHeight=580;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var footer=new StackPanel();
            var buttons=new WrapPanel();
            var review=new Button {Content="Review coefficients and coupled AC",Margin=new Thickness(5)};
            var export=new Button {Content="Export reviewed coupled AC CSV",Margin=new Thickness(5)};
            buttons.Children.Add(review); buttons.Children.Add(_accept); buttons.Children.Add(export);
            buttons.Children.Add(new Button {Content="Cancel",IsCancel=true,Margin=new Thickness(5)});
            footer.Children.Add(buttons); footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom); root.Children.Add(footer);
            var note=new TextBlock
            {
                Text="Independent carrier lifetime and charge-dependent intrinsic conductivity, not a renamed PN Q(V) capacitor. Every coefficient is explicit. The uniform-population low-field approximation is not spatial transport, avalanche, self-heating, calibrated trr/Qrr or a manufacturer device. Preview applies an imposed DC bias; placement and accepted simulation time are unchanged until normal Apply/placement succeeds.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,0,5,12)
            };
            DockPanel.SetDock(note,Dock.Top); root.Children.Add(note);
            var layout=new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(340)});
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var form=new StackPanel();
            Add(form,"n","Junction-potential coefficient n [dimensionless]",initial.Source.Typ);
            foreach(var parameter in initial.Junction.Pin.Parameters) Add(form,parameter.Name,Label(parameter),parameter.Typ);
            Add(form,"bias","Imposed preview DC voltage [V]",.5);
            Add(form,"temperature","Electrical model temperature [K]",300);
            Add(form,"startFrequency","Preview minimum frequency [Hz]",100);
            Add(form,"endFrequency","Preview maximum frequency [Hz]",1e7);
            form.Children.Add(new TextBlock {Text="Is is inactive in this independent PIN law. Qeq, lifetime and the potential coefficient n are explicit instead. Hidden diode Rs must stay exactly zero; RcPIN and bulk R(Q) are the implemented series terms. WiPIN is an electrical intrinsic-layer coefficient, not the ceramic body's outer length.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,12,5,5)});
            layout.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,12,0)});
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual law and review",Content=_description});
            tabs.Items.Add(new TabItem {Header="Coupled carrier AC",Content=_grid});
            Grid.SetColumn(tabs,1); layout.Children.Add(tabs); root.Children.Add(layout); Content=root;
            review.Click+=(s,e)=>Review();
            export.Click+=(s,e)=>Export();
            _accept.Click+=(s,e)=>
            {
                if(_reviewed==null) return;
                ConfiguredValue=_reviewed; DialogResult=true;
            };
            Review();
        }
        private static string Label(ParameterSpec p)
        {
            string title=p.Name switch
            {
                "tauPIN"=>"Independent recombination lifetime",
                "WiPIN"=>"Effective intrinsic-region width",
                "muPIN"=>"Sum of effective electron/hole mobilities",
                "QeqPIN"=>"Charge scale of junction potential",
                "QcutPIN"=>"Explicit reverse-extraction cutoff charge",
                "QscalePIN"=>"Numerical state normalization charge",
                "QmaxPIN"=>"Maximum supported accepted carrier charge",
                "RcPIN"=>"Contact series resistance",
                "GseedPIN"=>"Forward injection seed conductance",
                "GleakPIN"=>"Parallel ohmic leakage conductance",
                "VminPIN"=>"Minimum supported terminal voltage",
                "VmaxPIN"=>"Maximum supported terminal voltage",
                "EmaxPIN"=>"Maximum supported intrinsic-region field estimate",
                "FmaxPIN"=>"Maximum model excitation frequency",
                _=>p.Name
            };
            return title+" ["+p.Unit+"]";
        }
        private void Add(Panel parent,string key,string label,double value)
        {
            parent.Children.Add(new TextBlock {Text=label,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,7,5,3)});
            var field=new TextBox {Text=value.ToString("G17",CultureInfo.InvariantCulture),MaxLength=64,Margin=new Thickness(5,0,5,3)};
            field.TextChanged+=(s,e)=>InvalidateReview();
            _fields.Add(key,field); parent.Children.Add(field);
        }
        private void InvalidateReview()
        {
            _reviewed=null; _characteristic=null; _accept.IsEnabled=false;
            _grid.ItemsSource=null;
            _status.Text="Inputs changed. Review again before accepting/exporting; old curves are not the new model.";
        }
        private double Number(string key)
        {
            if(!_fields.TryGetValue(key,out var field)||!double.TryParse(field.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Enter finite invariant SI value for "+key+".");
            return value;
        }
        private ParameterSpec Coefficient(ParameterSpec original)
        {
            double number=Number(original.Name);
            if(number==original.Typ) return original;
            return ParameterSpec.Exact(original.Name,original.Unit,number,new Provenance(SourceKind.UserDefined,"Owner-edited independent PIN carrier model; not manufacturer-calibrated"));
        }
        private void Review()
        {
            InvalidateReview();
            try
            {
                var parameters=new List<ParameterSpec>();
                foreach(var p in _initial.Junction.Pin.Parameters) parameters.Add(Coefficient(p));
                var pin=PinCarrierModel.FromParameters(parameters);
                double emission=Number("n");
                if(emission<.1||emission>10) throw new ArgumentException("PIN junction-potential coefficient n must be within the editor's explicit 0.1 .. 10 numeric guard.");
                var n=emission==_initial.Source.Typ?_initial.Source:ParameterSpec.Exact("n",_initial.Source.Unit,emission,new Provenance(SourceKind.UserDefined,"PIN junction-potential coefficient; no Is fitting"));
                var original=_initial.Junction;
                var low=ParameterSpec.Exact("Vmin","V",pin.MinimumVoltage.Typ,pin.MinimumVoltage.Provenance);
                var high=ParameterSpec.Exact("Vmax","V",pin.MaximumVoltage.Typ,pin.MaximumVoltage.Provenance);
                var extension=new JunctionExtension(original.BreakdownVoltage,original.BreakdownCurrent,original.BreakdownSlope,original.BreakdownTemperatureCoefficient,
                    original.Photocurrent,low,high,original.Basis,pin:pin);
                var candidate=new PartValue(_initial.Primary,n,_initial.SeriesResistance,sourceDefinition:_initial.SourceDefinition,junction:extension);
                var characteristic=PinCarrierCharacteristic.Create(candidate,Number("bias"),Number("temperature"),Number("startFrequency"),Number("endFrequency"));
                var text=new StringBuilder(extension.Describe()); text.AppendLine().AppendLine().AppendLine(characteristic.Describe());
                _description.Text=text.ToString(); _grid.ItemsSource=characteristic.Points;
                _characteristic=characteristic; _reviewed=candidate; _accept.IsEnabled=true;
                _status.Text="Bounded imposed-bias equilibrium and coupled carrier response reviewed. No component placed and no accepted circuit history produced by this preview.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is OverflowException)
            {
                _description.Text="PIN model review refused: "+ex.Message;
                _status.Text="No invalid values accepted and no stateless diode fallback used.";
            }
        }
        private void Export()
        {
            if(_characteristic==null) { _status.Text="Review valid coefficients before exporting."; return; }
            var dialog=new Microsoft.Win32.SaveFileDialog {Title="Export imposed-bias PIN coupled AC",Filter="CSV|*.csv",FileName="pin-imposed-coupled-ac.csv"};
            if(dialog.ShowDialog(this)!=true) return;
            try { File.WriteAllText(dialog.FileName,_characteristic.ToCsv(),new UTF8Encoding(false)); _status.Text="Explicit imposed-bias coupled PIN AC table exported."; }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException) { _status.Text="Export failed: "+ex.Message; }
        }
    }
}
