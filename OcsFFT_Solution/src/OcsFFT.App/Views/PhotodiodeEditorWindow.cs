using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhotodiodeEditorWindow : Window
    {
        private readonly PartTemplate _template;
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly TextBox _spectrum=new TextBox();
        private readonly TextBox _report=new TextBox();
        private readonly DataGrid _points=new DataGrid();
        private readonly DataGrid _spectralRows=new DataGrid();
        private readonly DataGrid _intensityRows=new DataGrid();
        private readonly TextBlock _status=new TextBlock();
        private readonly Button _accept=new Button();
        private readonly CheckBox _storage=new CheckBox();
        private readonly PhotodiodeApertureView _drawing=new PhotodiodeApertureView();
        private PartValue _reviewed;
        private PhotodiodeOperatingMap _map;
        private PhotodiodeIntensitySweep _intensity;
        public PartValue ConfiguredValue { get; private set; }
        public PhotodiodeEditorWindow(PartTemplate template,PartValue initial)
        {
            _template=template??throw new ArgumentNullException(nameof(template));
            if(initial==null) throw new ArgumentNullException(nameof(initial));
            if(template.Definition.Value!=PhotodiodeIlluminationModel.Definition)
                throw new ArgumentException("Photodiode editor requires the supported windowed photodiode definition.");
            var optical=initial.Junction?.Illumination??PhotodiodeIlluminationModel.Educational();
            Title="Windowed photodiode · prescribed spectrum and actual collection aperture";
            Width=1180;
            Height=850;
            MinWidth=900;
            MinHeight=620;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var footer=new StackPanel();
            var actions=new WrapPanel();
            var review=new Button {Content="Review physical settings and DC map",Margin=new Thickness(5)};
            _accept.Content="Accept reviewed photodiode";
            _accept.Margin=new Thickness(5);
            _accept.IsEnabled=false;
            var export=new Button {Content="Export reviewed electrical map",Margin=new Thickness(5)};
            var exportSpectrum=new Button {Content="Export spectral budget",Margin=new Thickness(5)};
            actions.Children.Add(review);
            actions.Children.Add(_accept);
            actions.Children.Add(export);
            actions.Children.Add(exportSpectrum);
            var exportIntensity=new Button {Content="Export intensity response",Margin=new Thickness(5)};
            actions.Children.Add(exportIntensity);
            exportIntensity.Click+=(s,e)=>ExportIntensity();
            actions.Children.Add(new Button {Content="Cancel",IsCancel=true,Margin=new Thickness(5)});
            footer.Children.Add(actions);
            _status.TextWrapping=TextWrapping.Wrap;
            _status.Margin=new Thickness(5);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var note=new TextBlock
            {
                Text="The scene aperture and stationary photocurrent share these physical inputs. Irradiance is W/m2 normal to the beam before the window, not lux or total source power. Preview voltage is imposed, not solved circuit data. Acceptance resets initialization; no moving illumination or calibrated spectrum is claimed.",
                TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(5,0,5,12)
            };
            DockPanel.SetDock(note,Dock.Top);
            root.Children.Add(note);
            var layout=new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(360)});
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var form=new StackPanel();
            Add(form,"area","Active circular area [m2]",optical.ActiveArea.Typ);
            Add(form,"angle","Beam incidence from front normal [rad]",optical.IncidenceAngle.Typ);
            Add(form,"azimuth","Package-relative beam azimuth [rad]",optical.AzimuthAngle.Typ);
            Add(form,"imax","Linear-collection current ceiling [A]",optical.MaximumPhotocurrent.Typ);
            Add(form,"fmax","Electrical model frequency ceiling [Hz]",optical.MaximumFrequency.Typ);
            Add(form,"Is","Dark saturation current [A]",initial.Primary.Typ);
            Add(form,"n","Dark ideality coefficient",initial.Source.Typ);
            Add(form,"Rs","Internal series resistance [ohm]",initial.SeriesResistance.Typ);
            _storage.Content="Attach explicit reverse-only depletion charge";
            _storage.Margin=new Thickness(5,12,5,5);
            _storage.IsChecked=initial.Junction?.Depletion!=null;
            form.Children.Add(_storage);
            var depletion=initial.Junction?.Depletion;
            Add(form,"Cj0","Zero-bias junction capacitance [F]",depletion?.ZeroBiasCapacitance.Typ??20e-12);
            Add(form,"Vj","Junction potential [V]",depletion?.JunctionPotential.Typ??.7);
            Add(form,"M","Depletion grading [dimensionless]",depletion?.Grading.Typ??.5);
            Add(form,"minimum","Minimum terminal voltage [V]",initial.Junction?.MinimumVoltage.Typ??-30);
            Add(form,"maximum","Maximum terminal voltage [V]",initial.Junction?.MaximumVoltage.Typ??2);
            form.Children.Add(new TextBlock
            {
                Text="Spectral rows: wavelength_nm, irradiance_W_per_m2, QE, window_transmission. One row per supplied line, at most 32. Zero irradiance is an explicit dark setting; do not enter a fabricated measured spectrum.",
                TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(5,12,5,5)
            });
            _spectrum.AcceptsReturn=true;
            _spectrum.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            _spectrum.Height=135;
            _spectrum.Margin=new Thickness(5);
            var rows=new StringBuilder();
            foreach(var line in optical.Lines)
                rows.Append(N(line.Wavelength.Typ*1e9)).Append(',').Append(N(line.Irradiance.Typ)).Append(',')
                    .Append(N(line.QuantumEfficiency.Typ)).Append(',').Append(N(line.Transmission.Typ)).AppendLine();
            _spectrum.Text=rows.ToString();
            form.Children.Add(_spectrum);
            Add(form,"previewMin","Imposed DC map minimum [V]",-5);
            Add(form,"previewMax","Imposed DC map maximum [V]",_storage.IsChecked==true?0:.6);
            Add(form,"intensityVoltage","Intensity sweep imposed voltage [V]",0);
            Add(form,"intensityMaximum","Intensity sweep maximum scale",2);
            Add(form,"temperature","Electrical temperature [K]",300);
            layout.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,12,0)});
            var tabs=new TabControl();
            _report.IsReadOnly=true;
            _report.AcceptsReturn=true;
            _report.TextWrapping=TextWrapping.Wrap;
            _report.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            tabs.Items.Add(new TabItem {Header="Physical law and limits",Content=_report});
            tabs.Items.Add(new TabItem {Header="Aperture and direction",Content=_drawing});
            ConfigureGrid(_intensityRows);
            tabs.Items.Add(new TabItem {Header="Stationary intensity response",Content=_intensityRows});
            ConfigureGrid(_points);
            ConfigureGrid(_spectralRows);
            tabs.Items.Add(new TabItem {Header="Imposed DC map",Content=_points});
            tabs.Items.Add(new TabItem {Header="Photon budget and sensitivities",Content=_spectralRows});
            Grid.SetColumn(tabs,1);
            layout.Children.Add(tabs);
            root.Children.Add(layout);
            Content=root;
            _spectrum.TextChanged+=(s,e)=>InvalidateReview();
            _storage.Checked+=(s,e)=>ChangeStorageMode();
            _storage.Unchecked+=(s,e)=>ChangeStorageMode();
            review.Click+=(s,e)=>Review();
            export.Click+=(s,e)=>Export(false);
            exportSpectrum.Click+=(s,e)=>Export(true);
            _accept.Click+=(s,e)=>Accept();
            _status.Text="Review all settings before acceptance. Legacy imposed-current saves are not silently converted: this editor explicitly replaces them with the reviewed spectrum.";
        }
        private void ChangeStorageMode()
        {
            InvalidateReview();
            bool reverse=_storage.IsChecked==true;
            if(reverse)
            {
                _fields["Rs"].Text="0";
                _fields["maximum"].Text="0";
                if(NumberOrDefault("previewMax",0)>0) _fields["previewMax"].Text="0";
                if(NumberOrDefault("intensityVoltage",0)>0) _fields["intensityVoltage"].Text="0";
            }
            else
            {
                _fields["maximum"].Text="2";
                _fields["previewMax"].Text="0.6";
            }
            _fields["Rs"].IsReadOnly=reverse;
            _fields["maximum"].IsReadOnly=reverse;
            foreach(string key in new[] {"Cj0","Vj","M"}) _fields[key].IsEnabled=reverse;
            _status.Text=reverse
                ?"Reverse depletion selected: internal Rs and maximum V explicitly set to zero. Use an external resistor. Review again; optical and DC settings are not yet applied."
                :"Forward photovoltaic mode selected: terminal maximum restored to 2 V and preview maximum to 0.6 V. Internal Rs remains editable. Review again before applying.";
        }
        private double NumberOrDefault(string key,double fallback)
        {
            return double.TryParse(_fields[key].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)&&double.IsFinite(value)?value:fallback;
        }
        private static void ConfigureGrid(DataGrid grid)
        {
            grid.IsReadOnly=true;
            grid.AutoGenerateColumns=true;
            grid.CanUserAddRows=false;
            grid.CanUserDeleteRows=false;
        }
        private void Add(Panel form,string key,string label,double value)
        {
            form.Children.Add(new TextBlock {Text=label,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,7,5,1)});
            var input=new TextBox {Text=N(value),Margin=new Thickness(5,1,5,2)};
            _fields.Add(key,input);
            input.TextChanged+=(s,e)=>InvalidateReview();
            form.Children.Add(input);
        }
        private double Number(string key)
        {
            if(!double.TryParse(_fields[key].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Finite invariant-culture number required: "+key);
            return value;
        }
        private ParameterSpec Input(string name,string unit,double value)
        {
            return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,
                "Explicit reviewed photodiode setting; not manufacturer calibrated or measured merely by acceptance"));
        }
        private void InvalidateReview()
        {
            _reviewed=null;
            _map=null;
            _intensity=null;
            _intensityRows.ItemsSource=null;
            _accept.IsEnabled=false;
            _points.ItemsSource=null;
            _spectralRows.ItemsSource=null;
            _report.Text="Settings changed. Review again before acceptance or export.";
            _drawing.Model=null;
            _status.Text="Unreviewed changes are not applied to the circuit.";
        }
        private List<PhotodiodeSpectralLine> ReadLines()
        {
            var result=new List<PhotodiodeSpectralLine>();
            foreach(string raw in _spectrum.Text.Split(new[] {'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
            {
                if(result.Count>=PhotodiodeIlluminationModel.MaximumLines)
                    throw new ArgumentException("At most 32 supplied spectral lines are supported.");
                var columns=raw.Split(',');
                if(columns.Length!=4) throw new ArgumentException("Every optical row needs exactly four comma-separated numbers.");
                var values=new double[4];
                for(int i=0;i<values.Length;i++)
                    if(!double.TryParse(columns[i].Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out values[i])||!double.IsFinite(values[i]))
                        throw new ArgumentException("Invalid finite number in optical row "+(result.Count+1));
                result.Add(new PhotodiodeSpectralLine(Input("wavelength","m",values[0]*1e-9),Input("irradiance","W/m2",values[1]),
                    Input("quantumEfficiency","1",values[2]),Input("transmission","1",values[3])));
            }
            return result;
        }
        private void Review()
        {
            InvalidateReview();
            try
            {
                var optical=new PhotodiodeIlluminationModel(Input("activeArea","m2",Number("area")),Input("incidenceAngle","rad",Number("angle")),
                    Input("azimuthAngle","rad",Number("azimuth")),Input("maximumPhotocurrent","A",Number("imax")),Input("maximumFrequency","Hz",Number("fmax")),ReadLines());
                optical.ValidatePackage(_template.Definition.Value,_template.Footprint);
                double minimum=Number("minimum");
                double maximum=Number("maximum");
                JunctionDepletionModel depletion=null;
                if(_storage.IsChecked==true)
                    depletion=new JunctionDepletionModel(Input("Cj0","F",Number("Cj0")),Input("Vj","V",Number("Vj")),Input("M","1",Number("M")),
                        Input("VreverseMin","V",minimum),Input("FchargeMax","Hz",Number("fmax")));
                var extension=new JunctionExtension(Input("BV","V",0),Input("IBV","A",0),Input("VbrSlope","V",0),Input("BVtemp","V/K",0),
                    optical.Photocurrent(),Input("Vmin","V",minimum),Input("Vmax","V",maximum),
                    "Explicit stationary spectral photodiode; optical inputs owned by the aperture and supplied spectral lines",depletion:depletion,illumination:optical);
                var value=new PartValue(Input("Is","A",Number("Is")),Input("n","",Number("n")),Input("Rs","ohm",Number("Rs")),junction:extension);
                var map=PhotodiodeOperatingMap.Create(_template,value,Number("temperature"),Number("previewMin"),Number("previewMax"));
                var intensity=PhotodiodeIntensitySweep.Create(_template,value,Number("temperature"),Number("intensityVoltage"),Number("intensityMaximum"));
                _intensity=intensity;
                _intensityRows.ItemsSource=intensity.Points;
                _reviewed=value;
                _map=map;
                _report.Text=map.Describe()+"\n"+intensity.Describe();
                _points.ItemsSource=map.Points;
                _spectralRows.ItemsSource=map.Spectrum;
                _drawing.Footprint=_template.Footprint;
                _drawing.Model=optical;
                _accept.IsEnabled=true;
                _status.Text="Physical aperture, spectral current, explicit validity and imposed DC map reviewed. This is not an accepted circuit solve.";
            }
            catch(ArgumentException ex) { _status.Text="Review refused: "+ex.Message; }
            catch(InvalidOperationException ex) { _status.Text="Model boundary: "+ex.Message; }
        }
        private void Accept()
        {
            if(_reviewed==null||_map==null)
            {
                _status.Text="Review current settings before acceptance.";
                return;
            }
            ConfiguredValue=_reviewed;
            DialogResult=true;
        }
        private void Export(bool spectrum)
        {
            if(_map==null)
            {
                _status.Text="Review the current settings before exporting.";
                return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Filter="CSV (*.csv)|*.csv",
                FileName=spectrum?"photodiode-supplied-spectrum.csv":"photodiode-imposed-dc-map.csv"
            };
            if(dialog.ShowDialog(this)!=true) return;
            try
            {
                File.WriteAllText(dialog.FileName,spectrum?_map.SpectrumCsv():_map.ToCsv(),Encoding.UTF8);
                _status.Text="Reviewed model data exported; this file is not accepted transient evidence.";
            }
            catch(IOException ex) { _status.Text="Export failed: "+ex.Message; }
            catch(UnauthorizedAccessException ex) { _status.Text="Export denied: "+ex.Message; }
        }
        private void ExportIntensity()
        {
            if(_intensity==null)
            {
                _status.Text="Review the current settings before intensity export.";
                return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog {Filter="CSV (*.csv)|*.csv",FileName="photodiode-stationary-intensity.csv"};
            if(dialog.ShowDialog(this)!=true) return;
            try
            {
                File.WriteAllText(dialog.FileName,_intensity.ToCsv(),Encoding.UTF8);
                _status.Text="Conditional stationary intensity response exported, not accepted history.";
            }
            catch(IOException ex) { _status.Text="Export failed: "+ex.Message; }
            catch(UnauthorizedAccessException ex) { _status.Text="Export denied: "+ex.Message; }
        }
        private static string N(double value)
        {
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
    }
}
