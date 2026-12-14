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
    internal sealed class WoundInductorEditorWindow : Window
    {
        private readonly PartTemplate _template;
        private readonly PartValue _initial;
        private readonly Dictionary<string,TextBox> _settings=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly Dictionary<string,TextBox> _parasitics=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly TextBox _current=new TextBox();
        private readonly TextBox _ambient=new TextBox();
        private readonly TextBox _report=new TextBox();
        private readonly TextBlock _status=new TextBlock();
        private readonly Button _accept=new Button();
        private readonly DataGrid _curve=new DataGrid();
        private readonly DataGrid _designs=new DataGrid();
        private readonly WoundInductorDrawing _drawing=new WoundInductorDrawing();
        private WoundInductorCharacteristic _characteristic;
        private PartValue _reviewed;
        public PartValue ConfiguredValue { get; private set; }
        public WoundInductorEditorWindow(PartTemplate template,PartValue initial,double ambient)
        {
            _template=template??throw new ArgumentNullException(nameof(template));
            _initial=initial??throw new ArgumentNullException(nameof(initial));
            if(!WoundInductorModel.Supports(template.Definition.Value)||initial.SourceDefinition!=null)
                throw new ArgumentException("Physical winding configuration needs a supported unsourced single-winding definition.");
            var model=initial.Passive?.Winding??WoundInductorModel.Educational(template.Definition.Value);
            var passive=initial.Passive??PassiveModel.Estimated(template);
            Title="Physical winding · "+template.TechnologyName;
            Width=1160;
            Height=850;
            MinWidth=900;
            MinHeight=600;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var footer=new StackPanel();
            var buttons=new WrapPanel();
            var review=new Button {Content="Review geometry, L and conductor loss",Margin=new Thickness(5)};
            _accept.Content="Accept reviewed physical winding";
            _accept.Margin=new Thickness(5);
            _accept.IsEnabled=false;
            var export=new Button {Content="Export imposed current curve",Margin=new Thickness(5)};
            var turns=new Button {Content="Export integer turn designs",Margin=new Thickness(5)};
            buttons.Children.Add(review);
            buttons.Children.Add(_accept);
            buttons.Children.Add(export);
            buttons.Children.Add(turns);
            buttons.Children.Add(new Button {Content="Cancel",IsCancel=true,Margin=new Thickness(5)});
            footer.Children.Add(buttons);
            _status.TextWrapping=TextWrapping.Wrap;
            _status.Margin=new Thickness(5);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var note=new TextBlock
            {
                Text="Actual turn inventory and conductor/core dimensions drive both scene geometry and the solver's reference L/DCR. The field law is explicitly approximate; this is not an electromagnetic extraction or manufacturer part. Settings are static during a run. Review is required before replacement of any legacy independent nominal value.",
                TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(5,0,5,12)
            };
            DockPanel.SetDock(note,Dock.Top);
            root.Children.Add(note);
            var columns=new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(360)});
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var form=new StackPanel();
            foreach(string key in WoundInductorModel.Keys)
            {
                bool inactive=model.IsToroid?key=="windingLength":
                    key=="coreInnerRadius"||key=="coreHeight"||model.Law==WoundInductorKind.LongAirSolenoid&&(key=="coreOuterRadius"||key=="effectivePermeability");
                if(inactive) continue;
                var box=Field(form,Label(key)+" ["+WoundInductorModel.Unit(key)+"]",model[key].Typ);
                if(model.IsToroid&&key=="windingRadius")
                {
                    box.IsReadOnly=true;
                    box.ToolTip="Derived from the two core radii during review; this is not an independent fitting coefficient.";
                }
                _settings.Add(key,box);
                box.TextChanged+=(s,e)=>InvalidateReview();
            }
            var parasiticPanel=new StackPanel();
            foreach(string key in new[] {"parallelC","parallelR"})
            {
                var p=passive[key];
                var box=Field(parasiticPanel,key+" ["+p.Unit+"]",p.Typ);
                box.TextChanged+=(s,e)=>InvalidateReview();
                _parasitics.Add(key,box);
            }
            parasiticPanel.Children.Add(new TextBlock
            {
                Text="Core-loss shunt resistance and terminal capacitance remain independent equivalent coefficients, not extracted from the drawing. Zero disables a branch. DCR is geometry-owned and is not independently editable. Existing reversible saturation and L ambient-law coefficients are retained and reported, not refitted from geometry.",
                TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(5)
            });
            form.Children.Add(new Expander {Header="Separate equivalent parasitics",Content=parasiticPanel,Margin=new Thickness(5,10,5,5)});
            form.Children.Add(new TextBlock {Text="Imposed internal current curve maximum [A]",Margin=new Thickness(5,12,5,2)});
            _current.Text=N(Math.Min(.05,passive.NonlinearStorage?.MaximumAbsoluteState.Typ??.05));
            _current.Margin=new Thickness(5);
            _current.TextChanged+=(s,e)=>InvalidateReview();
            form.Children.Add(_current);
            form.Children.Add(new TextBlock {Text="Imposed magnetic/conductor ambient preview [C]",Margin=new Thickness(5,8,5,2)});
            _ambient.Text=N(ambient);
            _ambient.Margin=new Thickness(5);
            _ambient.TextChanged+=(s,e)=>InvalidateReview();
            form.Children.Add(_ambient);
            form.Children.Add(new TextBlock
            {
                Text="Conductor resistivity is retained at 25 C and adjusted to the imposed ambient with its explicit alpha and temperature interval. Preview I^2R is not self-heating or permissible current. Any extra internal termination allowance is explicitly reported as conductor reserve beyond the drawn paths.",
                TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(5,12,5,5)
            });
            columns.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,12,0)});
            var tabs=new TabControl();
            _report.IsReadOnly=true;
            _report.AcceptsReturn=true;
            _report.TextWrapping=TextWrapping.Wrap;
            _report.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            ConfigureGrid(_curve);
            ConfigureGrid(_designs);
            tabs.Items.Add(new TabItem {Header="Actual model / limits",Content=_report});
            tabs.Items.Add(new TabItem {Header="Physical winding preview",Content=_drawing});
            tabs.Items.Add(new TabItem {Header="Flux / energy / reference loss",Content=_curve});
            tabs.Items.Add(new TabItem {Header="Legal integer turn designs",Content=_designs});
            Grid.SetColumn(tabs,1);
            columns.Children.Add(tabs);
            root.Children.Add(columns);
            Content=root;
            review.Click+=(s,e)=>Review();
            export.Click+=(s,e)=>Export(false);
            turns.Click+=(s,e)=>Export(true);
            _accept.Click+=(s,e)=>Accept();
            _status.Text=initial.Passive?.Winding==null
                ?"Legacy independent nominal retained until explicit acceptance. Review will propose geometry-derived L and DCR; cancel leaves it unchanged."
                :"Edit physical inputs, then review the real geometry and conditional electrical characteristic before acceptance.";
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
        private static double Number(TextBox field,string label)
        {
            if(!double.TryParse(field.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double result)||!double.IsFinite(result))
                throw new ArgumentException("Finite invariant-culture numeric input required: "+label);
            return result;
        }
        private void InvalidateReview()
        {
            _reviewed=null;
            _characteristic=null;
            _accept.IsEnabled=false;
            _curve.ItemsSource=null;
            _designs.ItemsSource=null;
            _drawing.Geometry=null;
            _report.Text="Settings changed; previous review is no longer valid.";
            _status.Text="Unreviewed settings are not applied to the circuit.";
        }
        private void Review()
        {
            InvalidateReview();
            try
            {
                var original=_initial.Passive?.Winding??WoundInductorModel.Educational(_template.Definition.Value);
                var provenance=new Provenance(SourceKind.UserDefined,"Explicit reviewed static winding geometry/material setting; not manufacturer qualified");
                var inputs=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
                foreach(string key in WoundInductorModel.Keys)
                {
                    double inputValue=_settings.TryGetValue(key,out var field)?Number(field,key):original[key].Typ;
                    inputs.Add(key,WoundInductorModel.Replacement(original[key],inputValue,provenance));
                }
                if(original.IsToroid)
                {
                    double mean=.5*(inputs["coreInnerRadius"].Typ+inputs["coreOuterRadius"].Typ);
                    inputs["windingRadius"]=WoundInductorModel.Replacement(original["windingRadius"],mean,provenance);
                    _settings["windingRadius"].Text=N(mean);
                }
                var model=new WoundInductorModel(original.Definition,original.Law,inputs);
                var source=_initial.Passive??PassiveModel.Estimated(_template);
                var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
                foreach(string key in PassiveModel.Keys)
                {
                    var p=source[key];
                    parameters.Add(key,_parasitics.TryGetValue(key,out var field)?WoundInductorModel.Replacement(p,Number(field,key),provenance):p);
                }
                var storage=model.Law==WoundInductorKind.LongAirSolenoid?null:source.NonlinearStorage;
                var baseModel=new PassiveModel(source.Kind,source.Technology,false,parameters,temperature:source.Temperature,nonlinearStorage:storage);
                var passive=model.BindPassive(baseModel,_template.Footprint);
                var value=new PartValue(model.Primary(),passive:passive);
                var characteristic=WoundInductorCharacteristic.Create(_template,value,Number(_ambient,"ambient"),Number(_current,"maximum imposed current"));
                _characteristic=characteristic;
                _reviewed=value;
                _curve.ItemsSource=characteristic.Points;
                _designs.ItemsSource=characteristic.TurnDesigns;
                _drawing.Geometry=characteristic.Geometry;
                string saturationNote=storage==null?"No reversible saturation law attached.":"Retained saturation knee "+N(storage.Knee.Typ)+" A; residual fraction "+N(storage.ResidualFraction.Typ);
                if(model.Law==WoundInductorKind.LongAirSolenoid&&source.NonlinearStorage!=null)
                    saturationNote+=" Physical air-coil conversion explicitly removes the legacy ferromagnetic saturation law; acceptance acknowledges this reviewed change.";
                _report.Text=characteristic.Report+"\n"+saturationNote;
                _accept.IsEnabled=true;
                _status.Text="Geometry, physical turn packing, termination allowance, derived reference L/DCR and imposed-current characteristic reviewed. No circuit trajectory was advanced.";
            }
            catch(ArgumentException ex) { _status.Text="Review refused: "+ex.Message; }
            catch(InvalidOperationException ex) { _status.Text="Model boundary: "+ex.Message; }
        }
        private void Accept()
        {
            if(_reviewed==null||_characteristic==null)
            {
                _status.Text="Review the current settings first.";
                return;
            }
            ConfiguredValue=_reviewed;
            DialogResult=true;
        }
        private void Export(bool turns)
        {
            if(_characteristic==null)
            {
                _status.Text="Review current settings before export.";
                return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Filter="CSV (*.csv)|*.csv",
                FileName=turns?"winding-integer-designs.csv":"winding-imposed-current.csv"
            };
            if(dialog.ShowDialog(this)!=true) return;
            try
            {
                File.WriteAllText(dialog.FileName,turns?_characteristic.TurnsCsv():_characteristic.ToCsv(),new UTF8Encoding(false));
                _status.Text="Reviewed conditional design data exported; not accepted circuit evidence.";
            }
            catch(IOException ex) { _status.Text="Export failed: "+ex.Message; }
            catch(UnauthorizedAccessException ex) { _status.Text="Export denied: "+ex.Message; }
        }
        private static string Label(string key)
        {
            switch(key)
            {
                case "turns": return "Complete physical turn count";
                case "effectivePermeability": return "Explicit effective low-field relative permeability";
                case "resistivity": return "Bare conductor resistivity at 25 C";
                case "resistivityAlpha": return "Conductor resistivity temperature coefficient";
                case "copperMinimumCelsius": return "Conductor ambient-law minimum temperature";
                case "copperMaximumCelsius": return "Conductor ambient-law maximum temperature";
                case "internalLeadLength": return "Total internal termination + reserve conductor length";
                case "conductorDiameter": return "Bare conducting metal diameter";
                case "insulatedDiameter": return "Insulated outside wire diameter";
                case "windingRadius": return "Winding centerline radius / toroid mean radius";
                case "windingLength": return "Axial winding span";
                case "coreInnerRadius": return "Core inner radius";
                case "coreOuterRadius": return "Core outer / rod radius";
                case "coreHeight": return "Rectangular toroid core height";
                default: return key;
            }
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
