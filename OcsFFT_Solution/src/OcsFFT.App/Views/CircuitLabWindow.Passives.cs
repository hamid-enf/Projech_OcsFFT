using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnConfigureSelectedPassive(object sender,RoutedEventArgs e)
        { LabLogOperation();
            var component=_graph.Component(_lastPicked); PartValue value;
            var template=component==null?null:PartLibrary.Resolve(component,_values);
            if(template==null||template.IsSource||template.IsDiode||!_values.TryGet(_lastPicked,out value))
            { StatusLine.Text="Select a resistor, capacitor or inductor first."; return; }
            if(_runtimeBusy||_runtimeSession!=null&&!_runtimePaused) { StatusLine.Text="Pause before changing physical tuning or passive coefficients."; return; }
            string potEvidence=null;
            if(value.Potentiometer!=null&&_runtimeLastPublished?.Ok==true&&_runtimeLastPublished.Time?.Length>0)
            {
                try { potEvidence="Retained project track "+value.Potentiometer.Id+"; position "+value.Potentiometer.Position+"; accepted t="+_runtimeLastPublished.Time[_runtimeLastPublished.Time.Length-1]+" s.\n"+Enf.OcsFFT.Core.Lab.Analysis.PotentiometerNetwork.Inspect(component.Id,value.Potentiometer,
                    _graph.NetOf(PinId.Of(component.Id,"A")),_graph.NetOf(PinId.Of(component.Id,"W")),_graph.NetOf(PinId.Of(component.Id,"B")),_runtimeLastPublished).Describe(); }
                catch(ArgumentException ex) { potEvidence="Project endpoint unavailable: "+ex.Message; }
            }
            var configured=ConfigurePassive(ref template,value,true,potEvidence); if(configured==null) return;
            try
            {
                var original=SnapshotBenchDocument();
                var candidate=Enf.OcsFFT.Core.Lab.Editing.ProjectPhysicalEdits.Copy(original);
                candidate.Values.Set(_lastPicked,configured);
                AdoptPhysicalProjectAtomically(candidate,original);
                StatusLine.Text="Passive equivalent updated in document history; the next Play initializes the changed network.";
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                StatusLine.Text="Passive edit refused; original document retained. "+error.Message;
            }
        }
        private PartValue ConfigurePassive(ref PartTemplate template,PartValue initial,bool editing=false,string potentiometerEvidence=null)
        {
            if(PotentiometerModel.Supports(template.Definition.Value))
            {
                var pot=new PotentiometerEditorWindow(template,initial,potentiometerEvidence) {Owner=this};
                pot.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                return pot.ShowDialog()==true?pot.ConfiguredValue:null;
            }
            if(initial.SourceDefinition?.Network!=null)
            {
                MessageBox.Show(this,initial.SourceDefinition.Network.Describe()+"\nNative topology is immutable. Edit and reimport the explicit source definition instead of changing a generic nominal label or adding duplicate parasitics.","Literal source topology",MessageBoxButton.OK,MessageBoxImage.Information);
                return null;
            }
            if(DoubleLayerCapacitorModel.Supports(template.Definition.Value)&&initial.SourceDefinition==null)
            {
                if(_runtimeBusy||_runtimeSession!=null&&!_runtimePaused)
                { StatusLine.Text="Pause before changing double-layer construction."; return null; }
                var doubleLayer=new DoubleLayerCapacitorEditorWindow(template,initial) {Owner=this};
                doubleLayer.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                return doubleLayer.ShowDialog()==true?doubleLayer.ConfiguredValue:null;
            }
            if(OxideCapacitorModel.Supports(template.Definition.Value)&&initial.SourceDefinition==null)
            {
                if(_runtimeBusy||_runtimeSession!=null&&!_runtimePaused)
                { StatusLine.Text="Pause before changing oxide construction."; return null; }
                var oxide=new OxideCapacitorEditorWindow(template,initial) {Owner=this};
                oxide.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                return oxide.ShowDialog()==true?oxide.ConfiguredValue:null;
            }
            if(LayeredCapacitorModel.Supports(template.Definition.Value)&&initial.SourceDefinition==null)
            {
                if(_runtimeBusy||_runtimeSession!=null&&!_runtimePaused)
                { StatusLine.Text="Pause before changing layered capacitor construction."; return null; }
                var layered=new LayeredCapacitorEditorWindow(template,initial,_ambientCelsius) {Owner=this};
                layered.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                return layered.ShowDialog()==true?layered.ConfiguredValue:null;
            }
            if(FilmRollModel.Supports(template.Definition.Value)&&initial.SourceDefinition==null)
            {
                if(_runtimeBusy||_runtimeSession!=null&&!_runtimePaused)
                { StatusLine.Text="Pause before changing physical foil/film geometry."; return null; }
                var film=new FilmRollEditorWindow(template,initial) {Owner=this};
                film.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                return film.ShowDialog()==true?film.ConfiguredValue:null;
            }
            if(ConstructedInductorModel.Supports(template.Definition.Value)&&initial.SourceDefinition==null)
            {
                if(_runtimeBusy||_runtimeSession!=null&&!_runtimePaused)
                { StatusLine.Text="Pause before changing constructed magnetic/conductor geometry."; return null; }
                var construction=new ConstructedInductorEditorWindow(template,initial,_ambientCelsius) {Owner=this};
                construction.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                return construction.ShowDialog()==true?construction.ConfiguredValue:null;
            }
            if(WoundInductorModel.Supports(template.Definition.Value)&&initial.SourceDefinition==null)
            {
                var winding=new WoundInductorEditorWindow(template,initial,_ambientCelsius) {Owner=this};
                winding.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                return winding.ShowDialog()==true?winding.ConfiguredValue:null;
            }
            if(MechanicalTuningModel.Supports(template.Definition.Value)&&initial.SourceDefinition==null)
            {
                if(_runtimeBusy||_runtimeSession!=null&&!_runtimePaused)
                { StatusLine.Text="Pause before opening static mechanical configuration; the editor never drives a moving C/L trajectory."; return null; }
                var tuning=new MechanicalTuningEditorWindow(template,initial,_ambientCelsius) {Owner=this};
                tuning.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                return tuning.ShowDialog()==true?tuning.ConfiguredValue:null;
            }
            if(TransformerPresets.Supports(template.Definition.Value))
            {
                if(_runtimeBusy||_runtimeSession!=null&&!_runtimePaused)
                { StatusLine.Text="Pause before editing the stored transformer construction; a static edit is not a dynamic turns trajectory."; return null; }
                var transformer=new TransformerEditorWindow(template,initial) {Owner=this};
                transformer.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                return transformer.ShowDialog()==true?transformer.ConfiguredValue:null;
            }
            if(MagneticAssemblyModel.IsDefinition(template.Definition.Value))
            {
                var magnetic=new MagneticAssemblyEditorWindow(template,initial) {Owner=this};
                magnetic.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                return magnetic.ShowDialog()==true?magnetic.ConfiguredValue:null;
            }
            var selected=template; bool firstLoad=true;
            var dialog=new Window {Owner=this,Title="Configure "+template.LibraryName+" · Circuit Laboratory",Width=650,Height=760,
                MinWidth=560,MinHeight=600,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Background=new SolidColorBrush(Color.FromRgb(23,33,44)),Foreground=Brushes.Gainsboro};
            var root=new DockPanel {Margin=new Thickness(18)}; dialog.Content=root;
            var buttons=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            DockPanel.SetDock(buttons,Dock.Bottom); root.Children.Add(buttons);
            var cancel=new Button {Content="Cancel",MinWidth=85,Margin=new Thickness(5)};
            var ok=new Button {Content=editing?"Apply model":"OK · place",MinWidth=110,Margin=new Thickness(5),IsDefault=true};
            buttons.Children.Add(cancel); buttons.Children.Add(ok); cancel.Click+=(s,e)=>dialog.DialogResult=false;
            var scroll=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto}; root.Children.Add(scroll);
            var stack=new StackPanel(); scroll.Content=stack;
            Action<string> label=text=>stack.Children.Add(new TextBlock {Text=text,Margin=new Thickness(0,9,0,5),TextWrapping=TextWrapping.Wrap});
            label("PHYSICAL TECHNOLOGY / PACKAGE");
            var technologies=new ComboBox {DisplayMemberPath="TechnologyName"}; stack.Children.Add(technologies);
            foreach(var candidate in PartLibrary.All)
                if(!candidate.IsSource&&!candidate.IsDiode&&candidate.Kind==template.Kind&&candidate.Definition.Value!="resistor.jumper.ideal") technologies.Items.Add(candidate);
            technologies.SelectedItem=template; technologies.IsEnabled=false;
            label(editing?"Package changes require replacing the part so that pin identity, polarity and seating are not silently remapped.":"Physical model chosen in the family browser; cancel to choose another. Ceramic disc: non-polarized. Aluminium electrolytic: pin 1 positive, pin 2 negative. Axial inductor: non-polarized finite winding resistance / estimated loss model.");
            var importSource=new Button {Content="Import local capacitor numeric model (package stays generic)…",Margin=new Thickness(0,7,0,4)};
            stack.Children.Add(importSource);
            var preview=new Canvas {Height=145,Background=new SolidColorBrush(Color.FromRgb(15,23,31)),Margin=new Thickness(0,12,0,0)}; stack.Children.Add(preview);
            var geometry=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,5)}; stack.Children.Add(geometry);
            var ideal=new CheckBox {Content="Explicit ideal R / C / L (all parasitics disabled)",Margin=new Thickness(0,10,0,5)}; stack.Children.Add(ideal);
            ideal.IsChecked=initial.Passive!=null&&initial.Passive.Ideal;
            label("Nominal value (SI units: Ω, F or H)"); var nominal=new TextBox(); stack.Children.Add(nominal);
            var fields=new StackPanel(); stack.Children.Add(fields);
            var editors=new Dictionary<string,TextBox>();
            var thermalEnabled=new CheckBox {Content="Resistor self-heating (one thermal mass)",IsChecked=!editing||initial.Passive?.Thermal!=null,Margin=new Thickness(0,12,0,5)}; stack.Children.Add(thermalEnabled);
            var thermalFields=new StackPanel(); stack.Children.Add(thermalFields);
            var theta=new TextBox(); var heatCapacity=new TextBox(); var maximumTemperature=new TextBox();
            foreach(var row in new[]{new {Title="Thermal resistance to ambient (K/W)",Box=theta},new {Title="Thermal capacity (J/K)",Box=heatCapacity},new {Title="Model temperature ceiling (°C) — not a damage prediction",Box=maximumTemperature}})
            { thermalFields.Children.Add(new TextBlock {Text=row.Title,Margin=new Thickness(0,8,0,4),TextWrapping=TextWrapping.Wrap}); thermalFields.Children.Add(row.Box); }
            Action enableThermal=()=> { thermalEnabled.IsEnabled=ideal.IsChecked!=true; thermalFields.IsEnabled=thermalEnabled.IsChecked==true&&ideal.IsChecked!=true; };
            thermalEnabled.Checked+=(s,e)=>enableThermal(); thermalEnabled.Unchecked+=(s,e)=>enableThermal();
            ideal.Checked+=(s,e)=>enableThermal(); ideal.Unchecked+=(s,e)=>enableThermal();
            ResistorThermalModel displayedThermal=null;
            var temperatureEnabled=new CheckBox {Content="Ambient temperature law for nominal C / L (linear about 25 °C)",Margin=new Thickness(0,12,0,5)}; stack.Children.Add(temperatureEnabled);
            var temperatureFields=new StackPanel(); stack.Children.Add(temperatureFields);
            var tempCoefficient=new TextBox(); var tempMinimum=new TextBox(); var tempMaximum=new TextBox();
            foreach(var row in new[]{new {Title="C/L temperature coefficient (1/K; 100 ppm/K = 0.0001)",Box=tempCoefficient},new {Title="Minimum valid ambient (°C)",Box=tempMinimum},new {Title="Maximum valid ambient (°C)",Box=tempMaximum}})
            { temperatureFields.Children.Add(new TextBlock {Text=row.Title,Margin=new Thickness(0,8,0,4),TextWrapping=TextWrapping.Wrap}); temperatureFields.Children.Add(row.Box); }
            Action enableTemperature=()=> { temperatureEnabled.IsEnabled=ideal.IsChecked!=true; temperatureFields.IsEnabled=temperatureEnabled.IsChecked==true&&ideal.IsChecked!=true; };
            temperatureEnabled.Checked+=(s,e)=>enableTemperature(); temperatureEnabled.Unchecked+=(s,e)=>enableTemperature();
            ideal.Checked+=(s,e)=>enableTemperature(); ideal.Unchecked+=(s,e)=>enableTemperature();
            PassiveTemperatureModel displayedTemperature=null;
            var storageEnabled=new CheckBox {Content="Nonlinear reversible storage: dielectric bias / magnetic saturation",Margin=new Thickness(0,12,0,5)}; stack.Children.Add(storageEnabled);
            var storageFields=new StackPanel(); stack.Children.Add(storageFields);
            var storageKnee=new TextBox(); var storageFloor=new TextBox(); var storageMaximum=new TextBox();
            var kneeLabel=new TextBlock {Margin=new Thickness(0,8,0,4)}; storageFields.Children.Add(kneeLabel); storageFields.Children.Add(storageKnee);
            storageFields.Children.Add(new TextBlock {Text="Residual differential C/L fraction (0.0001..1)",Margin=new Thickness(0,8,0,4)}); storageFields.Children.Add(storageFloor);
            var maximumLabel=new TextBlock {Margin=new Thickness(0,8,0,4)}; storageFields.Children.Add(maximumLabel); storageFields.Children.Add(storageMaximum);
            var previewStorage=new Button {Content="Preview declared curve (nominal at 25 °C)",Margin=new Thickness(0,8,0,4)}; storageFields.Children.Add(previewStorage);
            var storageTable=new TextBlock {TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas")}; storageFields.Children.Add(storageTable);
            NonlinearStorageModel displayedStorage=null;
            Func<NonlinearStorageModel> readStorage=()=>
            {
                string unit=selected.Kind==ElementKind.Capacitor?"V":"A";
                Func<string,string,TextBox,ParameterSpec,ParameterSpec> coefficient=(name,u,box,previous)=>
                {
                    double v=RuntimeNumber(box.Text); return previous!=null&&previous.Typ==v?previous:ParameterSpec.Exact(name,u,v,
                        new Provenance(SourceKind.UserDefined,"Explicit illustrative reversible nonlinear storage curve; not a manufacturer fit"));
                };
                return new NonlinearStorageModel(selected.Kind,coefficient("knee",unit,storageKnee,displayedStorage?.Knee),
                    coefficient("residualFraction","1",storageFloor,displayedStorage?.ResidualFraction),coefficient("maximumAbsoluteState",unit,storageMaximum,displayedStorage?.MaximumAbsoluteState));
            };
            previewStorage.Click+=(s,e)=>
            {
                try
                {
                    var law=readStorage(); double value=RuntimeNumber(nominal.Text);
                    var table=new System.Text.StringBuilder("Reversible, symmetric around zero; not calibrated.\n");
                    foreach(double x in new[]{0.0,law.Knee.Typ,Math.Min(2*law.Knee.Typ,law.MaximumAbsoluteState.Typ),law.MaximumAbsoluteState.Typ})
                        table.Append("|x| ").Append(x.ToString("G5",CultureInfo.InvariantCulture)).Append(" · differential/nominal ")
                            .Append(law.Differential(1,x).ToString("G5",CultureInfo.InvariantCulture)).Append(" · energy ")
                            .Append(law.Energy(value,x).ToString("G5",CultureInfo.InvariantCulture)).AppendLine(" J");
                    storageTable.Text=table.ToString();
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { LabLogException(ex); storageTable.Text=ex.Message; }
            };
            Action enableStorage=()=> { storageEnabled.IsEnabled=ideal.IsChecked!=true; storageFields.IsEnabled=storageEnabled.IsChecked==true&&ideal.IsChecked!=true; };
            storageEnabled.Checked+=(s,e)=>enableStorage(); storageEnabled.Unchecked+=(s,e)=>enableStorage();
            ideal.Checked+=(s,e)=>enableStorage(); ideal.Unchecked+=(s,e)=>enableStorage();
            var explanation=new TextBlock {Text="NONIDEAL DEFAULT · Educational estimates, not manufacturer-calibrated parts. Series R/L, parallel C/leakage R and one RC absorption branch are solved in DC, AC and the shared transient clock. TCR is linear about 25 °C. Resistor self-heating, when enabled, uses solved power and one thermal mass on the shared clock; electrical DC/AC analyses remain ambient-temperature analyses. No aging law is implemented. Thermal parameters are mounting-dependent estimates; the ceiling stops unsupported extrapolation, not simulated damage. Zero disables a parasitic branch. Inductor parallel R is a linear loss fit, NOT nonlinear core loss. Optional C/L temperature law scales only nominal C or L at the fixed ambient; explicit validity limits refuse extrapolation. It does not heat C/L or alter ESR, leakage, absorption or core-loss branches. Generic technologies have no automatic temperature law. Optional nonlinear storage uses differential X(x)=X0*[f+(1-f)/(1+(x/knee)^2)], integrated as charge Q(V) or flux(I), with correct field energy. It is an explicit symmetric reversible example, not a calibrated ceramic/core model. Backward Euler only; AC uses local tangents at the configured-source DC operating point. No hysteresis, remanence, nonlinear loss, dielectric aging or breakdown is implemented.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,14,0,6),Foreground=Brushes.LightSteelBlue}; stack.Children.Add(explanation);
            var error=new TextBlock {Foreground=Brushes.Salmon,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)}; stack.Children.Add(error);
            PassiveModel displayedModel=null;
            Action load=()=>
            {
                selected=(PartTemplate)technologies.SelectedItem; var model=firstLoad&&initial.Passive!=null?initial.Passive:PassiveModel.Estimated(selected);
                displayedModel=model;
                importSource.Visibility=selected.Kind==ElementKind.Capacitor?Visibility.Visible:Visibility.Collapsed;
                nominal.Text=(firstLoad?initial.Primary.Typ:selected.Default.Typ).ToString("G17",CultureInfo.InvariantCulture); editors.Clear(); fields.Children.Clear(); preview.Children.Clear();
                var footprint=selected.Footprint;
                DrawPassivePackagePreview(preview,selected);
                geometry.Text=(DiscreteLibraryProfiles.Find(selected.Definition.Value)?.Describe()??(selected.Definition.Value.Contains("electrolytic")?"POLARIZED: pin 1 (+), pin 2 (− stripe). Do not apply reverse DC or unbiased bipolar AC. Breakdown, venting and damage are not simulated.\n":selected.Kind==ElementKind.Capacitor?"NON-POLARIZED DISC: either lead orientation; generic estimated equivalent.\n":selected.Kind==ElementKind.Inductor?"AXIAL WOUND INDUCTOR: either orientation; finite copper resistance and estimated parasitics. No automatic saturation/core-temperature calibration.\n":""))+footprint.PackageId+" · body "+(footprint.BodyLengthM*1000).ToString("G4",CultureInfo.InvariantCulture)+" × "+(footprint.BodyWidthM*1000).ToString("G4",CultureInfo.InvariantCulture)+" × "+(footprint.BodyHeightM*1000).ToString("G4",CultureInfo.InvariantCulture)+" mm · pitch "+(footprint.PinPitchM*1000).ToString("G4",CultureInfo.InvariantCulture)+" mm. Generic package outline, not a manufacturer drawing.";
                foreach(string key in PassiveModel.Keys)
                {
                    if(key.StartsWith("absorption",StringComparison.Ordinal)&&selected.Kind!=ElementKind.Capacitor) continue;
                    if(key=="tcr"&&selected.Kind!=ElementKind.Resistor) continue;
                    string description=key=="seriesR"?"Series resistance / ESR / DCR":key=="seriesL"?"Series lead inductance":key=="parallelC"?"Terminal shunt capacitance":key=="parallelR"?"Parallel leakage / linear loss resistance":key=="absorptionR"?"Dielectric absorption branch resistance":key=="absorptionC"?"Dielectric absorption branch capacitance":"Linear TCR about 25 °C";
                    fields.Children.Add(new TextBlock {Text=description+" ("+model[key].Unit+")",Margin=new Thickness(0,9,0,4)});
                    var box=new TextBox {Text=model[key].Typ.ToString("G17",CultureInfo.InvariantCulture)}; fields.Children.Add(box); editors.Add(key,box);
                }
                displayedThermal=firstLoad&&initial.Passive?.Thermal!=null?initial.Passive.Thermal:ResistorThermalModel.Estimate();
                theta.Text=displayedThermal.Resistance.Typ.ToString("G17",CultureInfo.InvariantCulture);
                heatCapacity.Text=displayedThermal.Capacity.Typ.ToString("G17",CultureInfo.InvariantCulture);
                maximumTemperature.Text=displayedThermal.MaximumCelsius.Typ.ToString("G17",CultureInfo.InvariantCulture);
                thermalEnabled.Visibility=thermalFields.Visibility=selected.Kind==ElementKind.Resistor?Visibility.Visible:Visibility.Collapsed;
                displayedTemperature=model.Temperature;
                temperatureEnabled.IsChecked=displayedTemperature!=null;
                tempCoefficient.Text=(displayedTemperature?.Coefficient.Typ??0).ToString("G17",CultureInfo.InvariantCulture);
                tempMinimum.Text=(displayedTemperature?.MinimumCelsius??-40).ToString("G17",CultureInfo.InvariantCulture);
                tempMaximum.Text=(displayedTemperature?.MaximumCelsius??85).ToString("G17",CultureInfo.InvariantCulture);
                temperatureEnabled.Visibility=temperatureFields.Visibility=selected.Kind==ElementKind.Resistor?Visibility.Collapsed:Visibility.Visible;
                displayedStorage=model.NonlinearStorage; storageEnabled.IsChecked=displayedStorage!=null;
                kneeLabel.Text=selected.Kind==ElementKind.Capacitor?"Voltage knee (V)":"Current knee (A)";
                maximumLabel.Text=selected.Kind==ElementKind.Capacitor?"Maximum |capacitor internal voltage| (V); validity, not breakdown":"Maximum |winding current| (A); validity, not damage";
                storageKnee.Text=(displayedStorage?.Knee.Typ??(selected.Kind==ElementKind.Capacitor?2:.05)).ToString("R",CultureInfo.InvariantCulture);
                storageFloor.Text=(displayedStorage?.ResidualFraction.Typ??.2).ToString("R",CultureInfo.InvariantCulture);
                storageMaximum.Text=(displayedStorage?.MaximumAbsoluteState.Typ??(selected.Kind==ElementKind.Capacitor?20:.5)).ToString("R",CultureInfo.InvariantCulture);
                storageEnabled.Visibility=storageFields.Visibility=selected.Kind==ElementKind.Resistor?Visibility.Collapsed:Visibility.Visible;
                storageTable.Text="Disabled until explicitly selected; form values are illustrative, not technology defaults."; enableStorage();
                enableTemperature();
                enableThermal();
                fields.IsEnabled=ideal.IsChecked!=true; firstLoad=false;
            };
            technologies.SelectionChanged+=(s,e)=>load(); ideal.Checked+=(s,e)=>fields.IsEnabled=false; ideal.Unchecked+=(s,e)=>fields.IsEnabled=true;
            load(); PartValue result=null;
            ok.Click+=(s,e)=>
            {
                try
                {
                    double value=RuntimeNumber(nominal.Text);
                    if(value<0||(selected.Kind!=ElementKind.Resistor&&value==0)) throw new ArgumentException("Nominal R must be nonnegative; C and L must be positive.");
                    var defaults=ideal.IsChecked==true?PassiveModel.Estimated(selected,true):displayedModel.Ideal?PassiveModel.Estimated(selected):displayedModel; var parameters=new Dictionary<string,ParameterSpec>();
                    foreach(string key in PassiveModel.Keys)
                    {
                        var coefficient=defaults[key]; TextBox editor;
                        double number=ideal.IsChecked==true?0:editors.TryGetValue(key,out editor)?RuntimeNumber(editor.Text):coefficient.Typ;
                        // Keep estimate attribution when unchanged. Editing a number is
                        // a user-supplied parameter, never a datasheet calibration.
                        parameters.Add(key,number==coefficient.Typ?coefficient:ParameterSpec.Exact(key,coefficient.Unit,number,
                            new Provenance(SourceKind.UserDefined,"Configured in Circuit Laboratory passive editor")));
                    }
                    ResistorThermalModel thermal=null;
                    if(selected.Kind==ElementKind.Resistor&&thermalEnabled.IsChecked==true&&ideal.IsChecked!=true)
                    {
                        if(value<=0) throw new ArgumentException("A zero-ohm link cannot use this resistor thermal model.");
                        Func<TextBox,ParameterSpec,ParameterSpec> coefficient=(box,old)=>
                        {
                            double number=RuntimeNumber(box.Text);
                            return number==old.Typ?old:ParameterSpec.Exact(old.Name,old.Unit,number,new Provenance(SourceKind.UserDefined,"Configured resistor thermal equivalent"));
                        };
                        thermal=new ResistorThermalModel(coefficient(theta,displayedThermal.Resistance),coefficient(heatCapacity,displayedThermal.Capacity),coefficient(maximumTemperature,displayedThermal.MaximumCelsius));
                        if(_ambientCelsius>thermal.MaximumCelsius.Typ) throw new ArgumentException("Ambient exceeds the thermal model ceiling.");
                    }
                    PassiveTemperatureModel temperature=null;
                    if(selected.Kind!=ElementKind.Resistor&&temperatureEnabled.IsChecked==true&&ideal.IsChecked!=true)
                    {
                        double alpha=RuntimeNumber(tempCoefficient.Text);
                        var coefficient=displayedTemperature!=null&&alpha==displayedTemperature.Coefficient.Typ?displayedTemperature.Coefficient:
                            ParameterSpec.Exact("temperatureCoefficient","1/K",alpha,new Provenance(SourceKind.UserDefined,"Configured ambient-only C/L linear temperature law; not manufacturer calibrated"));
                        temperature=new PassiveTemperatureModel(coefficient,RuntimeNumber(tempMinimum.Text),RuntimeNumber(tempMaximum.Text));
                    }
                    var storage=selected.Kind!=ElementKind.Resistor&&storageEnabled.IsChecked==true&&ideal.IsChecked!=true?readStorage():null;
                    var model=new PassiveModel(selected.Kind,ideal.IsChecked==true?"Explicit ideal":displayedModel.Technology,ideal.IsChecked==true,parameters,thermal,temperature,storage,ideal.IsChecked!=true&&displayedModel.LeakageAcrossPrimary);
                    var primary=value==initial.Primary.Typ?initial.Primary:value==selected.Default.Typ?selected.NewValue().Primary:ParameterSpec.Exact(selected.Symbol,selected.Unit,value,
                        new Provenance(SourceKind.UserDefined,"Configured in Circuit Laboratory passive editor"));
                    if(model.Kind==ElementKind.Resistor&&!model.Ideal&&1+model["tcr"].Typ*(_ambientCelsius-25)<=0)
                        throw new ArgumentException("TCR produces nonpositive resistance at the current ambient temperature.");
                    if(temperature!=null) temperature.AtAmbient(primary,_ambientCelsius); // Refuse invalid ambient before accepting editor.
                    result=new PartValue(primary,null,null,model,initial.SourceDefinition); dialog.DialogResult=true;
                }
                catch(ArgumentException ex) { LabLogException(ex); error.Text=ex.Message; }
            };
            importSource.Click+=(s,e)=>
            {
                var importer=new LocalCapacitorModelWindow {Owner=dialog};
                importer.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                if(importer.ShowDialog()!=true||importer.ImportedValue==null) return;
                initial=importer.ImportedValue;
                ideal.IsChecked=false;
                firstLoad=true;
                load();
                error.Text="Local electrical values staged; source identity is in parameter provenance. Package/ordering-code verification is NOT implied. Apply/place remains explicit.";
            };
            if(dialog.ShowDialog()!=true) return null;
            template=selected; return result;
        }
    }
}
