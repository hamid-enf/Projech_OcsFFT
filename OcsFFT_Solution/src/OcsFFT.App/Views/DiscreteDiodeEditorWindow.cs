using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DiscreteDiodeEditorWindow : Window
    {
        private readonly PartTemplate _template;
        private readonly PartValue _initial;
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly TextBox _report=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly Button _accept=new Button {Content="Use configured junction values",IsEnabled=false,Margin=new Thickness(4)};
        private PartValue _staged;
        public PartValue ConfiguredValue { get; private set; }
        public DiscreteDiodeEditorWindow(PartTemplate template)
        {
            if(template==null||!template.IsDiode||RgbLedModel.IsDefinition(template.Definition.Value)) throw new ArgumentException("Choose a supported diode/LED template.");
            _template=template;
            _initial=template.NewValue();
            Title="Configure forward junction · "+template.TechnologyName;
            Width=1000; Height=740; MinWidth=800; MinHeight=560;
            var root=new Grid {Margin=new Thickness(12)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var heading=new TextBlock {Text=_initial.Junction!=null?_initial.Junction.Describe():"FORWARD ELECTRICAL MODEL ONLY · pin 1 anode, pin 2 cathode. Body/lens is a generic physical illustration, not a manufacturer ordering code. Reverse avalanche, switching recovery, charge and calibrated optical output are not inferred.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,12)};
            root.Children.Add(heading);
            var body=new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(320)});
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var form=new StackPanel {Margin=new Thickness(0,0,12,0)};
            Add(form,"is","Saturation current Is [A]",_initial.Primary.Typ);
            Add(form,"n","Emission coefficient n [dimensionless]",_initial.Source.Typ);
            Add(form,"rs","Series resistance Rs [ohm]",_initial.SeriesResistance.Typ);
            Add(form,"maximum","Preview maximum terminal voltage [V]",template.Definition.Value.StartsWith("led.",StringComparison.Ordinal)?2.5:1);
            form.Children.Add(new TextBlock {Text="The preview calls the implemented junction law at 300 K over fixed DC voltage points. It is not a transient waveform, datasheet curve fit, operating-range verification or a promise that the chosen values model a commercial part. Changed coefficients retain UserDefined provenance.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,0)});
            if(_initial.Junction!=null)
            {
                var extension=_initial.Junction;
                Add(form,"bv","Reverse knee BV [V]; 0 disables breakdown",extension.BreakdownVoltage.Typ);
                Add(form,"ibv","Reverse knee current [A]",extension.BreakdownCurrent.Typ);
                Add(form,"slope","Reverse exponential scale [V]",extension.BreakdownSlope.Typ);
                Add(form,"bvtemp","Breakdown temperature coefficient [V/K]",extension.BreakdownTemperatureCoefficient.Typ);
                Add(form,"photo","Imposed cathode-to-anode photocurrent [A]",extension.Photocurrent.Typ);
                Add(form,"vmin","Minimum valid terminal voltage [V]",extension.MinimumVoltage.Typ);
                Add(form,"vmax","Maximum valid terminal voltage [V]",extension.MaximumVoltage.Typ);
            }
            body.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            Grid.SetColumn(_report,1); body.Children.Add(_report);
            Grid.SetRow(body,1); root.Children.Add(body);
            var actions=new WrapPanel();
            var review=new Button {Content="Optional numeric I(V) preview",Margin=new Thickness(4)};
            var cancel=new Button {Content="Cancel · no component placed",IsCancel=true,Margin=new Thickness(4)};
            actions.Children.Add(review); actions.Children.Add(_accept); actions.Children.Add(cancel);
            Grid.SetRow(actions,2); root.Children.Add(actions);
            Grid.SetRow(_status,3); root.Children.Add(_status);
            Content=root;
            review.Click+=(s,e)=>Review(true);
            _accept.Click+=(s,e)=>
            {
                Review(false);
                if(_staged==null) return;
                ConfiguredValue=_staged;
                DialogResult=true;
            };
            foreach(var field in _fields.Values) field.TextChanged+=(s,e)=>
            {
                Review(false);
            };
            _report.Text=DiscretePartSelection.Describe(template);
            Review(false);
        }
        private void Add(StackPanel form,string key,string label,double initial)
        {
            form.Children.Add(new TextBlock {Text=label,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0)});
            var box=new TextBox {Text=initial.ToString("G17",CultureInfo.InvariantCulture),MaxLength=50,Margin=new Thickness(0,3,0,8)};
            _fields.Add(key,box); form.Children.Add(box);
        }
        private double Number(string key)
        {
            if(!double.TryParse(_fields[key].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Finite invariant numeric input required: "+key);
            return value;
        }
        private static ParameterSpec Parameter(ParameterSpec original,double value)
        {
            if(value==original.Typ) return original;
            return ParameterSpec.Exact(original.Name,original.Unit,value,
                new Provenance(SourceKind.UserDefined,"Explicit diode-family editor; not manufacturer calibrated"));
        }
        private void Review(bool preview)
        {
            _staged=null;
            _accept.IsEnabled=false;
            try
            {
                double saturation=Number("is"),emission=Number("n"),resistance=Number("rs"),maximum=preview?Number("maximum"):0;
                if(saturation<=0||saturation>1||emission<.1||emission>10||resistance<0||resistance>1e9)
                    throw new ArgumentException("Editor numerical guard: 0 < Is ≤ 1 A, 0.1 ≤ n ≤ 10, 0 ≤ Rs ≤ 1e9 ohm. These are numerical guards, not device ratings.");
                if(preview&&_initial.Junction?.Depletion==null&&(maximum<=0||maximum>5)) throw new ArgumentException("Choose an explicit positive preview end ≤ 5 V; preview range is not validated device operation.");
                JunctionExtension extension=_initial.Junction;
                if(extension!=null)
                    extension=new JunctionExtension(Parameter(extension.BreakdownVoltage,Number("bv")),Parameter(extension.BreakdownCurrent,Number("ibv")),
                        Parameter(extension.BreakdownSlope,Number("slope")),Parameter(extension.BreakdownTemperatureCoefficient,Number("bvtemp")),
                        Parameter(extension.Photocurrent,Number("photo")),Parameter(extension.MinimumVoltage,Number("vmin")),Parameter(extension.MaximumVoltage,Number("vmax")),extension.Basis,extension.SymmetricBreakdown,extension.Depletion,extension.Rgb,extension.Diffusion,extension.Pin,extension.Illumination);
                var value=new PartValue(Parameter(_initial.Primary,saturation),Parameter(_initial.Source,emission),Parameter(_initial.SeriesResistance,resistance),junction:extension);
                var model=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,300,extension:value.Junction);
                var text=new StringBuilder();
                text.AppendLine(DiscretePartSelection.Describe(_template));
                if(value.Junction!=null) text.AppendLine(value.Junction.Describe());
                text.AppendLine();
                if(preview)
                {
                text.AppendLine("IMPLEMENTED NUMERIC DC LAW AT 300 K — NOT ACCEPTED CIRCUIT DATA");
                double minimum=value.Junction?.Depletion!=null?value.Junction.MinimumVoltage.Typ:value.Junction?.HasBreakdown==true?Math.Max(value.Junction.MinimumVoltage.Typ,-value.Junction.BreakdownVoltage.Typ*1.2):0;
                if(value.Junction?.Depletion!=null) maximum=0;
                if(value.Junction?.SymmetricBreakdown==true) maximum=Math.Min(value.Junction.MaximumVoltage.Typ,value.Junction.BreakdownVoltage.Typ*1.2);
                if(value.Junction!=null) maximum=Math.Min(maximum,value.Junction.MaximumVoltage.Typ);
                text.AppendLine("terminal_V\tcurrent_A\tdI_dV_S");
                for(int i=0;i<=20;i++)
                {
                    double voltage=minimum+(maximum-minimum)*i/20;
                    model.CheckValidity(voltage);
                    double conductance;
                    double current=model.Current(voltage,out conductance);
                    if(!double.IsFinite(current)||!double.IsFinite(conductance)) throw new ArgumentException("Chosen law produced nonfinite preview values; no successful review.");
                    text.Append(voltage.ToString("G9",CultureInfo.InvariantCulture)).Append('\t');
                    text.Append(current.ToString("G9",CultureInfo.InvariantCulture)).Append('\t');
                    text.AppendLine(conductance.ToString("G9",CultureInfo.InvariantCulture));
                }
                text.AppendLine("The core law includes its documented exponential linearization/numerical limiting and series-resistance solve. These points are not manufacturer measurements, recovery or a new solver trajectory; reverse knee is present only when explicitly configured. Temperature law outside 300 K remains the existing generic junction model, not a per-part calibration.");
                }
                _report.Text=text.ToString();
                _staged=value;
                _accept.IsEnabled=true;
                _status.Text=preview?"Optional numeric preview ready. Nothing has been placed yet.":"Parameters valid. Continue directly; numeric preview is optional, not a placement prerequisite.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is OverflowException)
            {
                if(preview)
                {
                    Review(false);
                    _status.Text="Optional preview unavailable: "+ex.Message+" Parameter validation remains independent.";
                }
                else
                {
                    _report.Clear();
                    _status.Text="Invalid junction settings: "+ex.Message;
                }
            }
        }
    }
}
