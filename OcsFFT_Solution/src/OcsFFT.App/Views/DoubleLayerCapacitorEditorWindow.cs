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
    internal sealed class DoubleLayerCapacitorEditorWindow : Window
    {
        private readonly PartTemplate _template;
        private readonly PartValue _initial;
        private readonly Dictionary<string,TextBox> _inputs=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly Dictionary<string,TextBox> _equivalent=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly TextBox _maximumVoltage=new TextBox {Text="10",Margin=new Thickness(5)};
        private readonly TextBox _rmsVoltage=new TextBox {Text="1",Margin=new Thickness(5)};
        private readonly TextBox _report=new TextBox();
        private readonly TextBlock _status=new TextBlock();
        private readonly Button _accept=new Button();
        private readonly DataGrid _voltageGrid=new DataGrid();
        private readonly DataGrid _frequencyGrid=new DataGrid();
        private readonly DataGrid _turnGrid=new DataGrid();
        private readonly DataGrid _relaxationGrid=new DataGrid();
        private readonly DoubleLayerCapacitorDrawing _drawing=new DoubleLayerCapacitorDrawing();
        private DoubleLayerCapacitorCharacteristic _review;
        private PartValue _reviewed;
        public PartValue ConfiguredValue { get; private set; }
        public DoubleLayerCapacitorEditorWindow(PartTemplate template,PartValue initial)
        {
            _template=template??throw new ArgumentNullException(nameof(template));
            _initial=initial??throw new ArgumentNullException(nameof(initial));
            if(!DoubleLayerCapacitorModel.Supports(template.Definition.Value)||initial.SourceDefinition!=null)
                throw new ArgumentException("Double-layer-capacitor editor needs a supported unsourced double-layer capacitor.");
            var model=initial.Passive?.DoubleLayer??DoubleLayerCapacitorModel.Educational(template.Definition.Value);
            var passive=initial.Passive??PassiveModel.Estimated(template);
            Title="Physical double-layer construction · "+template.TechnologyName;
            Width=1160;
            Height=840;
            MinWidth=880;
            MinHeight=600;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var footer=new StackPanel();
            var actions=new WrapPanel();
            var review=new Button {Content="Review construction, C, ESR and leakage",Margin=new Thickness(5)};
            _accept.Content="Accept reviewed physical double-layer capacitor";
            _accept.IsEnabled=false;
            _accept.Margin=new Thickness(5);
            var exportVoltage=new Button {Content="Export main field curve",Margin=new Thickness(5)};
            var exportFrequency=new Button {Content="Export conditional AC loss",Margin=new Thickness(5)};
            actions.Children.Add(review);
            actions.Children.Add(_accept);
            actions.Children.Add(exportVoltage);
            actions.Children.Add(exportFrequency);
            var exportDesign=new Button {Content="Export independent designs",Margin=new Thickness(5)};
            var exportRelaxation=new Button {Content="Export isolated relaxation",Margin=new Thickness(5)};
            actions.Children.Add(exportDesign);
            actions.Children.Add(exportRelaxation);
            exportDesign.Click+=(s,e)=>ExportAuxiliary(false);
            exportRelaxation.Click+=(s,e)=>ExportAuxiliary(true);
            actions.Children.Add(new Button {Content="Cancel",IsCancel=true,Margin=new Thickness(5)});
            footer.Children.Add(actions);
            _status.TextWrapping=TextWrapping.Wrap;
            _status.Margin=new Thickness(5);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var note=new TextBlock
            {
                Text="Two carbon/electrolyte double-layer interfaces per cell, with matched cells in series in the two-cell module. The same retained geometry/material inputs determine aggregate solver C, ESR and internal leakage under stated low-frequency transport approximations. Preview voltages are imposed internally, not accepted terminal data. Conversion from a legacy fixed equivalent requires explicit review and does not refit a manufacturer part.",
                TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(5,0,5,12)
            };
            DockPanel.SetDock(note,Dock.Top);
            root.Children.Add(note);
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(355)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var form=new StackPanel();
            foreach(string key in DoubleLayerCapacitorModel.Keys)
            {
                var input=Field(form,Label(key)+" ["+DoubleLayerCapacitorModel.Unit(key)+"]",model[key].Typ);
                _inputs.Add(key,input);
                input.TextChanged+=(s,e)=>InvalidateReview();
            }
            var parasitics=new StackPanel();
            foreach(string key in new[] {"seriesL","parallelC","absorptionR","absorptionC"})
            {
                var p=passive[key];
                var input=Field(parasitics,key+" ["+p.Unit+"]",p.Typ);
                _equivalent.Add(key,input);
                input.TextChanged+=(s,e)=>InvalidateReview();
            }
            parasitics.Children.Add(new TextBlock
            {
                Text="Lead inductance, terminal shunt capacitance and absorption remain explicit independent equivalent branches. Internal double-layer leakage is geometry-owned and is not edited here. Absorption needs both R and C nonzero, or both zero. No dielectric loss spectrum or contact material is extracted from the illustrated roll.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)
            });
            form.Children.Add(new Expander {Header="Separate terminal / dielectric equivalent",Content=parasitics,Margin=new Thickness(5,10,5,5)});
            form.Children.Add(new TextBlock {Text="Imposed internal field-curve maximum [V]",Margin=new Thickness(5,12,5,2)});
            form.Children.Add(_maximumVoltage);
            form.Children.Add(new TextBlock {Text="Imposed main-capacitive AC voltage [Vrms]",Margin=new Thickness(5,8,5,2)});
            form.Children.Add(_rmsVoltage);
            form.Children.Add(new TextBlock
            {
                Text="These voltage settings are preview stimuli, not safe-operating ratings. The double-layer model is a linear reference-temperature effective construction. Any legacy nonlinear or ambient C law is explicitly removed on explicit double-layer conversion and reported for acceptance.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,12,5,5)
            });
            _maximumVoltage.TextChanged+=(s,e)=>InvalidateReview();
            _rmsVoltage.TextChanged+=(s,e)=>InvalidateReview();
            grid.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,12,0)});
            var tabs=new TabControl();
            _report.IsReadOnly=true;
            _report.AcceptsReturn=true;
            _report.TextWrapping=TextWrapping.Wrap;
            _report.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            ConfigureGrid(_voltageGrid);
            ConfigureGrid(_frequencyGrid);
            ConfigureGrid(_turnGrid);
            ConfigureGrid(_relaxationGrid);
            tabs.Items.Add(new TabItem {Header="Physical law / explicit limits",Content=_report});
            tabs.Items.Add(new TabItem {Header="Effective double-layer construction",Content=_drawing});
            tabs.Items.Add(new TabItem {Header="Imposed field / energy",Content=_voltageGrid});
            tabs.Items.Add(new TabItem {Header="Conditional main AC loss",Content=_frequencyGrid});
            tabs.Items.Add(new TabItem {Header="Independent complete-turn designs",Content=_turnGrid});
            tabs.Items.Add(new TabItem {Header="Isolated aggregate C / internal leakage only",Content=_relaxationGrid});
            Grid.SetColumn(tabs,1);
            grid.Children.Add(tabs);
            root.Children.Add(grid);
            Content=root;
            review.Click+=(s,e)=>Review();
            _accept.Click+=(s,e)=>Accept();
            exportVoltage.Click+=(s,e)=>Export(false);
            exportFrequency.Click+=(s,e)=>Export(true);
            _status.Text=initial.Passive?.DoubleLayer==null?"Legacy fixed equivalent is unchanged until explicit review/acceptance; cancel preserves it.":"Review physical inputs before acceptance. No circuit time is advanced by this editor.";
        }
        private static TextBox Field(Panel panel,string title,double value)
        {
            panel.Children.Add(new TextBlock {Text=title,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,7,5,2)});
            var input=new TextBox {Text=N(value),Margin=new Thickness(5,1,5,2)};
            panel.Children.Add(input);
            return input;
        }
        private static void ConfigureGrid(DataGrid grid)
        {
            grid.IsReadOnly=true;
            grid.AutoGenerateColumns=true;
            grid.CanUserAddRows=false;
            grid.CanUserDeleteRows=false;
        }
        private static double Number(TextBox input,string name)
        {
            if(!double.TryParse(input.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Finite invariant-culture number required: "+name);
            return value;
        }
        private void InvalidateReview()
        {
            _review=null;
            _reviewed=null;
            _accept.IsEnabled=false;
            _voltageGrid.ItemsSource=null;
            _frequencyGrid.ItemsSource=null;
            _turnGrid.ItemsSource=null;
            _relaxationGrid.ItemsSource=null;
            _drawing.Geometry=null;
            _report.Text="Inputs changed. Review again before acceptance or export.";
            _status.Text="Unreviewed inputs are not applied to the circuit.";
        }
        private void Review()
        {
            InvalidateReview();
            try
            {
                var original=_initial.Passive?.DoubleLayer??DoubleLayerCapacitorModel.Educational(_template.Definition.Value);
                var provenance=new Provenance(SourceKind.UserDefined,"Explicit reviewed double-layer/transport geometry and material settings; no manufacturer qualification");
                var inputs=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
                foreach(string key in DoubleLayerCapacitorModel.Keys)
                    inputs.Add(key,WoundInductorModel.Replacement(original[key],Number(_inputs[key],key),provenance));
                var model=new DoubleLayerCapacitorModel(original.Definition,inputs);
                var source=_initial.Passive??PassiveModel.Estimated(_template);
                var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
                foreach(string key in PassiveModel.Keys)
                    parameters.Add(key,_equivalent.TryGetValue(key,out var field)?WoundInductorModel.Replacement(source[key],Number(field,key),provenance):source[key]);
                var baseModel=new PassiveModel(source.Kind,source.Technology,false,parameters,leakageAcrossPrimary:source.LeakageAcrossPrimary);
                var passive=model.BindPassive(baseModel,_template.Footprint);
                var value=new PartValue(model.Primary(),passive:passive);
                var characteristic=DoubleLayerCapacitorCharacteristic.Create(_template,value,Number(_maximumVoltage,"internal maximum voltage"),Number(_rmsVoltage,"internal RMS voltage"));
                _review=characteristic;
                _reviewed=value;
                _drawing.Geometry=characteristic.Geometry;
                _voltageGrid.ItemsSource=characteristic.VoltagePoints;
                _frequencyGrid.ItemsSource=characteristic.FrequencyPoints;
                _turnGrid.ItemsSource=characteristic.Designs;
                _relaxationGrid.ItemsSource=characteristic.RelaxationPoints;
                _report.Text=characteristic.Report;
                if(_initial.Passive?.DoubleLayer==null)
                    _report.Text+="\nEXPLICIT CONVERSION CHANGE: independent nominal C/ESR/leakage and any legacy ambient/nonlinear laws are replaced by the reviewed double-layer construction. Leakage is moved across the internal main field. This is not a fit to old values; acceptance acknowledges the reviewed replacement.";
                _accept.IsEnabled=true;
                _status.Text="Effective construction, package fit, derived C/ESR/internal leakage and declared transport RC budget reviewed; no solved circuit data was replaced by preview values.";
            }
            catch(ArgumentException ex) { _status.Text="Review refused: "+ex.Message; }
            catch(InvalidOperationException ex) { _status.Text="Model boundary: "+ex.Message; }
        }
        private void Accept()
        {
            if(_review==null||_reviewed==null)
            {
                _status.Text="Review the current inputs first.";
                return;
            }
            ConfiguredValue=_reviewed;
            DialogResult=true;
        }
        private void Export(bool frequency)
        {
            if(_review==null)
            {
                _status.Text="Review current settings before export.";
                return;
            }
            var file=new Microsoft.Win32.SaveFileDialog {Filter="CSV (*.csv)|*.csv",FileName=frequency?"double-layer-capacitor-conditional-ac.csv":"double-layer-capacitor-imposed-field.csv"};
            if(file.ShowDialog(this)!=true) return;
            try
            {
                File.WriteAllText(file.FileName,frequency?_review.FrequencyCsv():_review.VoltageCsv(),new UTF8Encoding(false));
                _status.Text="Conditional model data exported with imposed-stimulus distinction; not accepted circuit evidence.";
            }
            catch(IOException ex) { _status.Text="Export failed: "+ex.Message; }
            catch(UnauthorizedAccessException ex) { _status.Text="Export denied: "+ex.Message; }
        }
        private void ExportAuxiliary(bool relaxation)
        {
            if(_review==null)
            {
                _status.Text="Review current construction before exporting conditional data.";
                return;
            }
            var file=new Microsoft.Win32.SaveFileDialog {Filter="CSV (*.csv)|*.csv",FileName=relaxation?"double-layer-isolated-relaxation.csv":"double-layer-independent-designs.csv"};
            if(file.ShowDialog(this)!=true) return;
            try
            {
                string csv=relaxation?_review.IsolatedRelaxationCsv():_review.IndependentDesignCsv();
                File.WriteAllText(file.FileName,csv,new UTF8Encoding(false));
                _status.Text=relaxation?"Isolated analytic relaxation exported; not connected-run energy/work evidence.":"Independent construction designs exported, including explicit refusals; not a tolerance simulation.";
            }
            catch(IOException ex) { _status.Text="Export failed: "+ex.Message; }
            catch(UnauthorizedAccessException ex) { _status.Text="Export denied: "+ex.Message; }
        }
        private static string Label(string key)
        {
            switch(key)
            {
                case "turns": return "Complete collector turns per matched cell";
                case "mandrelRadius": return "Inner collector radius";
                case "activeWidth": return "Axial active carbon/collector width";
                case "collectorThickness": return "Each metal collector thickness";
                case "carbonThickness": return "Carbon coating thickness on each collector face";
                case "separatorThickness": return "Ionic separator thickness";
                case "surfaceEnhancement": return "Supplied accessible carbon area enhancement";
                case "interfacialLength": return "Effective double-layer charge-separation length";
                case "relativePermittivity": return "Effective reference interfacial permittivity";
                case "ionicResistivity": return "Effective electrolyte resistivity (not leakage)";
                case "tortuosity": return "Effective ionic path multiplier";
                case "conductingFraction": return "Effective conducting cross-section fraction";
                case "metalResistivity": return "Reference collector metal resistivity";
                case "contactResistance": return "Total contact resistance per cell";
                case "leakageConductancePerArea": return "Effective irreversible leakage conductance per area";
                case "maximumFrequency": return "Declared uniform transport use ceiling";
                default: return key;
            }
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
