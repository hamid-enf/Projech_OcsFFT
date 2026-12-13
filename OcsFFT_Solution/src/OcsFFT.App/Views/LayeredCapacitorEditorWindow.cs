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
    internal sealed class LayeredCapacitorEditorWindow : Window
    {
        private readonly PartTemplate _template;
        private readonly PartValue _initial;
        private readonly Dictionary<string,TextBox> _inputs=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly Dictionary<string,TextBox> _equivalent=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly TextBox _ambient;
        private readonly TextBox _maximum;
        private readonly TextBox _bias;
        private readonly TextBox _rms;
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly DataGrid _voltage=new DataGrid();
        private readonly DataGrid _ac=new DataGrid();
        private readonly DataGrid _designs=new DataGrid();
        private readonly LayeredCapacitorDrawing _drawing=new LayeredCapacitorDrawing();
        private readonly Button _accept=new Button {Content="Accept reviewed construction",IsEnabled=false,Margin=new Thickness(5)};
        private LayeredCapacitorCharacteristic _review;
        private PartValue _reviewed;
        public PartValue ConfiguredValue { get; private set; }
        public LayeredCapacitorEditorWindow(PartTemplate template,PartValue initial,double ambient)
        {
            _template=template??throw new ArgumentNullException(nameof(template));
            _initial=initial??throw new ArgumentNullException(nameof(initial));
            if(!LayeredCapacitorModel.Supports(template.Definition.Value)||initial.SourceDefinition!=null) throw new ArgumentException("Layered editor needs a supported unsourced capacitor.");
            var model=initial.Passive?.Layered??LayeredCapacitorModel.Educational(template.Definition.Value);
            var passive=initial.Passive??PassiveModel.Estimated(template);
            Title="Physical layered capacitor · "+template.TechnologyName;
            Width=1180; Height=820; MinWidth=900; MinHeight=600;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var footer=new StackPanel();
            var buttons=new WrapPanel();
            var review=new Button {Content="Review geometry / material / branches",Margin=new Thickness(5)};
            var voltageExport=new Button {Content="Export imposed field CSV",Margin=new Thickness(5)};
            var acExport=new Button {Content="Export local tangent CSV",Margin=new Thickness(5)};
            buttons.Children.Add(review);
            buttons.Children.Add(_accept);
            buttons.Children.Add(voltageExport);
            buttons.Children.Add(acExport);
            buttons.Children.Add(new Button {Content="Cancel",IsCancel=true,Margin=new Thickness(5)});
            footer.Children.Add(buttons);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(350)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var form=new StackPanel();
            form.Children.Add(new TextBlock {Text="Retained SI construction and material inputs",FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            foreach(string key in model.Keys)
            {
                var input=Field(form,Label(key)+" ["+LayeredCapacitorModel.Unit(key)+"]",model[key].Typ);
                _inputs.Add(key,input);
                input.TextChanged+=(s,e)=>InvalidateReview();
            }
            form.Children.Add(new TextBlock {Text="Independent equivalent branches (not geometry extractions)",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,16,5,4),FontWeight=FontWeights.SemiBold});
            foreach(string key in new[] {"seriesL","parallelC","parallelR","absorptionR","absorptionC"})
            {
                var input=Field(form,key+" ["+passive[key].Unit+"]",passive[key].Typ);
                _equivalent.Add(key,input);
                input.TextChanged+=(s,e)=>InvalidateReview();
            }
            _ambient=Field(form,"Preview ambient [degC]; acceptance does not change bench ambient",ambient);
            _maximum=Field(form,"Imposed symmetric internal-voltage span [V]",1);
            _bias=Field(form,"Imposed internal bias for local AC tangent [V]",0);
            _rms=Field(form,"Infinitesimal tangent probe normalization [Vrms]",.001);
            foreach(var input in new[] {_ambient,_maximum,_bias,_rms}) input.TextChanged+=(s,e)=>InvalidateReview();
            form.Children.Add(new TextBlock
            {
                Text="C0 and sheet/contact ESR are geometry-owned. Class-two knee and maximum voltages follow retained field settings times actual gap thickness. A legacy equivalent is replaced only on explicit acceptance; no manufacturer calibration, safe voltage or thermal equilibrium is inferred.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,14,5,5)
            });
            grid.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,12,0)});
            var tabs=new TabControl();
            Configure(_voltage); Configure(_ac); Configure(_designs);
            tabs.Items.Add(new TabItem {Header="Law / limits / conversion",Content=_report});
            tabs.Items.Add(new TabItem {Header="Actual layer inventory",Content=_drawing});
            tabs.Items.Add(new TabItem {Header="Imposed Q / dQ / energy",Content=_voltage});
            tabs.Items.Add(new TabItem {Header="Local main tangent",Content=_ac});
            tabs.Items.Add(new TabItem {Header="Independent gap designs",Content=_designs});
            Grid.SetColumn(tabs,1);
            grid.Children.Add(tabs);
            root.Children.Add(grid);
            Content=root;
            review.Click+=(s,e)=>Review();
            _accept.Click+=(s,e)=>Accept();
            voltageExport.Click+=(s,e)=>Export(false);
            acExport.Click+=(s,e)=>Export(true);
            _status.Text="No circuit values change until review and explicit acceptance; cancel preserves the existing equivalent.";
        }
        private static void Configure(DataGrid grid)
        {
            grid.IsReadOnly=true; grid.AutoGenerateColumns=true; grid.CanUserAddRows=false; grid.CanUserDeleteRows=false;
        }
        private static TextBox Field(Panel parent,string label,double value)
        {
            parent.Children.Add(new TextBlock {Text=label,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,7,5,2)});
            var input=new TextBox {Text=N(value),Margin=new Thickness(5,1,5,2)};
            parent.Children.Add(input);
            return input;
        }
        private static double Number(TextBox input,string name)
        {
            if(!double.TryParse(input.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant number required: "+name);
            return value;
        }
        private void InvalidateReview()
        {
            _review=null; _reviewed=null; _accept.IsEnabled=false;
            _voltage.ItemsSource=null; _ac.ItemsSource=null; _designs.ItemsSource=null;
            _drawing.Geometry=null;
            _report.Text="Inputs changed; review again before acceptance/export.";
            _status.Text="Unreviewed inputs are not applied to the circuit.";
        }
        private void Review()
        {
            InvalidateReview();
            try
            {
                var original=_initial.Passive?.Layered??LayeredCapacitorModel.Educational(_template.Definition.Value);
                var provenance=new Provenance(SourceKind.UserDefined,"Explicit reviewed layered dielectric/electrode construction and reversible material settings; not manufacturer data");
                var inputs=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
                foreach(string key in original.Keys) inputs.Add(key,WoundInductorModel.Replacement(original[key],Number(_inputs[key],key),provenance));
                var model=new LayeredCapacitorModel(original.Definition,inputs);
                var source=_initial.Passive??PassiveModel.Estimated(_template);
                var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
                foreach(string key in PassiveModel.Keys)
                    parameters.Add(key,_equivalent.TryGetValue(key,out var field)?WoundInductorModel.Replacement(source[key],Number(field,key),provenance):source[key]);
                var baseModel=new PassiveModel(source.Kind,source.Technology,false,parameters,leakageAcrossPrimary:source.LeakageAcrossPrimary);
                var passive=model.BindPassive(baseModel,_template.Footprint);
                var value=new PartValue(model.Primary(),passive:passive);
                var curve=LayeredCapacitorCharacteristic.Create(_template,value,Number(_ambient,"ambient"),Number(_maximum,"voltage span"),Number(_bias,"internal bias"),Number(_rms,"tangent probe"));
                _review=curve; _reviewed=value;
                _drawing.Geometry=curve.Geometry;
                _voltage.ItemsSource=curve.VoltagePoints;
                _ac.ItemsSource=curve.AcPoints;
                _designs.ItemsSource=curve.GapDesigns;
                _report.Text=curve.Report;
                if(_initial.Passive?.Layered==null)
                    _report.Text+="\nEXPLICIT LEGACY CONVERSION: previous independent nominal C/ESR, ambient coefficient and voltage-knee law are replaced by the reviewed construction/material inputs. No fit to the old nominal is inferred. Independent branch fields above are retained unless explicitly edited. Cancel preserves the old part.";
                _accept.IsEnabled=true;
                _status.Text="Layer inventory, package fit, C/ESR ownership, field-derived material law and declared frequency/ambient intervals reviewed; no circuit time advanced.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { _status.Text="Review refused: "+ex.Message; }
        }
        private void Accept()
        {
            if(_review==null||_reviewed==null) { _status.Text="Review current inputs before acceptance."; return; }
            ConfiguredValue=_reviewed;
            DialogResult=true;
        }
        private void Export(bool ac)
        {
            if(_review==null) { _status.Text="Review before exporting conditional material data."; return; }
            var file=new Microsoft.Win32.SaveFileDialog {Filter="CSV (*.csv)|*.csv",FileName=ac?"layered-main-tangent.csv":"layered-imposed-field.csv"};
            if(file.ShowDialog(this)!=true) return;
            try
            {
                File.WriteAllText(file.FileName,ac?_review.AcCsv():_review.VoltageCsv(),new UTF8Encoding(false));
                _status.Text="Conditional imposed-field data exported separately from accepted electrical endpoint evidence.";
            }
            catch(IOException ex) { _status.Text="Export failed: "+ex.Message; }
            catch(UnauthorizedAccessException ex) { _status.Text="Export denied: "+ex.Message; }
        }
        private static string Label(string key)
        {
            switch(key)
            {
                case "gaps": return "Complete parallel dielectric gaps (disc: exactly one)";
                case "dielectricThickness": return "Thickness of each active dielectric gap";
                case "electrodeThickness": return "Conducting thickness of each electrode";
                case "relativePermittivity": return "Reference zero-field relative permittivity";
                case "electrodeResistivity": return "Reference electrode sheet-material resistivity";
                case "contactResistance": return "Total explicit collector/contact resistance";
                case "radius": return "Active disc radius, not coated package radius";
                case "overlapLength": return "Active overlap along collector-current direction";
                case "overlapWidth": return "Active overlap width";
                case "kneeField": return "Differential-permittivity knee field";
                case "maximumField": return "Maximum accepted material-law field, NOT breakdown";
                case "residualFraction": return "High-field differential permittivity fraction";
                case "temperatureCoefficient": return "Imposed ambient relative-permittivity coefficient";
                case "minimumCelsius": return "Minimum supported ambient";
                case "maximumCelsius": return "Maximum supported ambient";
                case "maximumFrequency": return "Declared lumped/sheet-current use ceiling";
                default: return key;
            }
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
