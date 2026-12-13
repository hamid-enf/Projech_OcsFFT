using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class RgbLedEditorWindow : Window
    {
        private readonly PartTemplate _template;
        private readonly PartValue _initial;
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontFamily=new System.Windows.Media.FontFamily("Consolas")};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly Button _accept=new Button {Content="Use reviewed four-pin RGB model",IsEnabled=false,Margin=new Thickness(4)};
        private readonly Button _export=new Button {Content="Export preview CSV",IsEnabled=false,Margin=new Thickness(4)};
        private PartValue _staged;
        private RgbLedCharacteristic _preview;
        public PartValue ConfiguredValue { get; private set; }
        public RgbLedEditorWindow(PartTemplate template,PartValue initial=null)
        {
            if(template==null||!RgbLedModel.IsDefinition(template.Definition.Value)) throw new ArgumentException("Choose an explicit four-pin RGB definition.");
            _template=template; _initial=initial??template.NewValue();
            if(_initial.Junction?.Rgb==null||_initial.Junction.Rgb.CommonAnode!=(template.Definition.Value=="led.rgb.common-anode.educational"))
                throw new ArgumentException("RGB values do not match the selected common-terminal topology.");
            Title="Four-pin RGB electrical configuration"; Width=1100; Height=800; MinWidth=850; MinHeight=600;
            var root=new Grid {Margin=new Thickness(12)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var heading=new TextBlock {Text=_initial.Junction.Rgb.Describe()+" Physical order along the package axis: R / COM / G / B, 2.54 mm adjacent pitch. This definition fixes the common-terminal polarity; choose the other definition to change it.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,12)};
            root.Children.Add(heading);
            var body=new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(340)});
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var form=new StackPanel {Margin=new Thickness(0,0,12,0)};
            AddChannel(form,"red",_initial.Primary,_initial.Source,_initial.SeriesResistance);
            AddChannel(form,"green",_initial.Junction.Rgb.GreenSaturation,_initial.Junction.Rgb.GreenEmission,_initial.Junction.Rgb.GreenResistance);
            AddChannel(form,"blue",_initial.Junction.Rgb.BlueSaturation,_initial.Junction.Rgb.BlueEmission,_initial.Junction.Rgb.BlueResistance);
            Add(form,"maximum","Imposed junction curve maximum [V]",3.5);
            Add(form,"temperature","Preview temperature [K]; not a calibrated temperature fit",300);
            form.Children.Add(new TextBlock {Text="Separate ideal preview fixture only. Three independently imposed forward drives and three external resistors; these controls never add bench equipment, advance time or set a circuit operating point.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,5)});
            foreach(string channel in new[]{"red","green","blue"})
            {
                Add(form,channel+".drive",channel+" fixture forward drive [V]",5);
                Add(form,channel+".load",channel+" external resistor [ohm]",330);
            }
            body.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            Grid.SetColumn(_report,1); body.Children.Add(_report); Grid.SetRow(body,1); root.Children.Add(body);
            var actions=new WrapPanel();
            var review=new Button {Content="Review all three electrical laws",Margin=new Thickness(4)};
            var cancel=new Button {Content="Cancel · no values changed",IsCancel=true,Margin=new Thickness(4)};
            actions.Children.Add(review); actions.Children.Add(_accept); actions.Children.Add(_export); actions.Children.Add(cancel);
            Grid.SetRow(actions,2); root.Children.Add(actions); Grid.SetRow(_status,3); root.Children.Add(_status); Content=root;
            review.Click+=(s,e)=>Review();
            _accept.Click+=(s,e)=> { if(_staged==null) return; ConfiguredValue=_staged; DialogResult=true; };
            _export.Click+=(s,e)=>Export();
            foreach(var field in _fields.Values) field.TextChanged+=(s,e)=>InvalidateReview();
            _report.Text=DiscretePartSelection.Describe(template);
            _status.Text="Review every channel before accepting. No red-only preview and no invented optical calibration.";
        }
        private void AddChannel(StackPanel form,string channel,ParameterSpec saturation,ParameterSpec emission,ParameterSpec resistance)
        {
            form.Children.Add(new TextBlock {Text=channel.ToUpperInvariant()+" JUNCTION",FontWeight=FontWeights.Bold,Margin=new Thickness(0,12,0,4)});
            Add(form,channel+".is","Saturation current [A]",saturation.Typ);
            Add(form,channel+".n","Emission coefficient",emission.Typ);
            Add(form,channel+".rs","Intrinsic series resistance [ohm]",resistance.Typ);
        }
        private void Add(StackPanel form,string key,string label,double value)
        {
            form.Children.Add(new TextBlock {Text=label,TextWrapping=TextWrapping.Wrap});
            var box=new TextBox {Text=value.ToString("G17",CultureInfo.InvariantCulture),MaxLength=50,Margin=new Thickness(0,3,0,8)};
            _fields.Add(key,box); form.Children.Add(box);
        }
        private double Number(string key)
        {
            if(!double.TryParse(_fields[key].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Finite invariant numeric value required for "+key);
            return value;
        }
        private ParameterSpec Coefficient(string channel,string suffix,ParameterSpec original)
        {
            double value=Number(channel+"."+suffix);
            if(suffix=="is"&&(value<=0||value>1)||suffix=="n"&&(value<.1||value>10)||suffix=="rs"&&(value<0||value>1e9))
                throw new ArgumentException("Numerical coefficient guards: 0 < Is ≤ 1 A, 0.1 ≤ n ≤ 10, 0 ≤ Rs ≤ 1e9 ohm; not device ratings.");
            if(value==original.Typ) return original;
            return ParameterSpec.Exact(original.Name,original.Unit,value,new Provenance(SourceKind.UserDefined,"Explicit RGB channel editor; no manufacturer calibration"));
        }
        private void InvalidateReview()
        {
            _staged=null; _preview=null; _accept.IsEnabled=false; _export.IsEnabled=false; _report.Clear();
            _status.Text="Inputs changed. Review all three channels again; the previous preview cannot be accepted or exported.";
        }
        private void Review()
        {
            InvalidateReview();
            try
            {
                var old=_initial.Junction; var rgb=old.Rgb;
                var configured=new RgbLedModel(rgb.CommonAnode,
                    Coefficient("green","is",rgb.GreenSaturation),Coefficient("green","n",rgb.GreenEmission),Coefficient("green","rs",rgb.GreenResistance),
                    Coefficient("blue","is",rgb.BlueSaturation),Coefficient("blue","n",rgb.BlueEmission),Coefficient("blue","rs",rgb.BlueResistance));
                var extension=new JunctionExtension(old.BreakdownVoltage,old.BreakdownCurrent,old.BreakdownSlope,old.BreakdownTemperatureCoefficient,
                    old.Photocurrent,old.MinimumVoltage,old.MaximumVoltage,old.Basis,rgb:configured);
                var value=new PartValue(Coefficient("red","is",_initial.Primary),Coefficient("red","n",_initial.Source),Coefficient("red","rs",_initial.SeriesResistance),junction:extension);
                var drive=new double[3]; var load=new double[3];
                for(int i=0;i<3;i++) { string name=RgbLedModel.ColorPin(i); drive[i]=Number(name+".drive"); load[i]=Number(name+".load"); }
                var preview=RgbLedCharacteristic.Create(value,Number("maximum"),Number("temperature"),drive,load);
                var text=new StringBuilder(DiscretePartSelection.Describe(_template)); text.AppendLine(); text.AppendLine(preview.Describe());
                var biases=new double[3];
                for(int i=0;i<3;i++) biases[i]=preview.LoadPoints[i].JunctionVolts;
                var tangent=RgbIncrementalNetwork.AtBias(value,biases,preview.TemperatureKelvin);
                text.AppendLine(tangent.Describe());
                double sign=configured.CommonAnode?-1:1;
                var perturbation=new[]{.001*sign,0,.001*sign,.001*sign};
                text.AppendLine("SEPARATE FIXTURE: first-order 1 mV forward-drive perturbation, external color resistors included");
                foreach(var terminal in tangent.ApplyWithSeriesResistors(perturbation,load))
                    text.Append(terminal.Pin).Append(" current entering = ").Append(terminal.CurrentEnteringAmps.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" A");
                text.AppendLine("ATTRIBUTED COEFFICIENTS USED ABOVE");
                foreach(var parameter in new[]{value.Primary,value.Source,value.SeriesResistance,configured.GreenSaturation,configured.GreenEmission,configured.GreenResistance,configured.BlueSaturation,configured.BlueEmission,configured.BlueResistance})
                    text.Append(parameter.Name).Append(" = ").Append(parameter.Typ.ToString("G17",CultureInfo.InvariantCulture)).Append(' ').AppendLine(parameter.Unit);
                _report.Text=text.ToString(); _staged=value; _preview=preview; _accept.IsEnabled=true; _export.IsEnabled=true;
                _status.Text="All three laws and fixture roots reviewed numerically. This is not execution of the bench circuit or verification of hardware ratings.";
            }
            catch(ArgumentException ex) { _status.Text="RGB values refused: "+ex.Message; }
            catch(InvalidOperationException ex) { _status.Text="RGB preview unavailable: "+ex.Message; }
        }
        private void Export()
        {
            if(_preview==null) return;
            var dialog=new Microsoft.Win32.SaveFileDialog {Title="Export separate RGB fixture preview",Filter="CSV (*.csv)|*.csv",FileName="rgb-constitutive-preview.csv"};
            if(dialog.ShowDialog(this)!=true) return;
            try { File.WriteAllText(dialog.FileName,_preview.ToCsv(),new UTF8Encoding(false)); _status.Text="Preview CSV saved. It contains model/ideal-fixture values, not accepted bench samples."; }
            catch(IOException ex) { _status.Text="Could not save preview: "+ex.Message; }
            catch(UnauthorizedAccessException ex) { _status.Text="Could not save preview: "+ex.Message; }
        }
    }
}
