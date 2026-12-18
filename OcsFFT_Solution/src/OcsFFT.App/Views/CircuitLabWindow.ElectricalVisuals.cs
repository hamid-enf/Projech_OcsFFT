using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Solver;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private static event Action ElectricalVisualPreferencesChanged;
        internal static void NotifyElectricalVisualPreferencesChanged()
        {
            ElectricalVisualPreferencesChanged?.Invoke();
        }
        private bool _electricalPreferencesReady;
        private bool _loadingElectricalPreferences;
        private BenchElectricalVisualFrame _lastElectricalVisualFrame;
        private string _electricalVisualRefusal;
        private string _electricalSelectedLead;
        private BenchElectricalVisualLedger _electricalVisualLedger=new BenchElectricalVisualLedger();

        private void InitializeElectricalVisualPreferences()
        {
            _electricalPreferencesReady=true;
            ShowElectricalVisualPreferences();
            ElectricalVisualPreferencesChanged+=OnElectricalVisualPreferencesChanged;
            SystemParameters.StaticPropertyChanged+=OnElectricalSystemPolicyChanged;
            IsVisibleChanged+=(s,e)=>RefreshElectricalVisualPolicy();
            StateChanged+=(s,e)=>RefreshElectricalVisualPolicy();
            Closed+=(s,e)=>
            {
                ElectricalVisualPreferencesChanged-=OnElectricalVisualPreferencesChanged;
                SystemParameters.StaticPropertyChanged-=OnElectricalSystemPolicyChanged;
                _electricalPreferencesReady=false;
                _scene.ResetElectricalVisuals();
                _lastElectricalVisualFrame=null;
            };
            RefreshElectricalVisualPolicy();
        }
        private void OnElectricalSystemPolicyChanged(object sender,System.ComponentModel.PropertyChangedEventArgs e)
        {
            if(!string.IsNullOrEmpty(e.PropertyName)&&e.PropertyName!=nameof(SystemParameters.ClientAreaAnimation)) return;
            if(!_electricalPreferencesReady||Dispatcher.HasShutdownStarted) return;
            if(!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(RefreshElectricalVisualPolicy));
                return;
            }
            RefreshElectricalVisualPolicy();
        }
        private void ShowElectricalVisualPreferences()
        {
            if(!_electricalPreferencesReady) return;
            var settings=CurrentWorkbenchAppearanceSettings;
            settings.RepairStudio();
            _loadingElectricalPreferences=true;
            try
            {
                ElectricalVisualsCheck.IsChecked=settings.ElectricalVisualsEnabled;
                ElectricalMotionCheck.IsChecked=settings.ElectricalMotionEnabled;
                ElectricalCurrentCheck.IsChecked=settings.ElectricalCurrentVisible;
                ElectricalVoltageCheck.IsChecked=settings.ElectricalVoltageVisible;
                ElectricalVoltageReferenceBox.Text=settings.ElectricalVoltageReference.ToString("G9",CultureInfo.InvariantCulture);
                ElectricalCurrentReferenceBox.Text=settings.ElectricalCurrentReference.ToString("G9",CultureInfo.InvariantCulture);
            }
            finally { _loadingElectricalPreferences=false; }
        }
        private void OnElectricalVisualPreferencesChanged()
        {
            if(!_electricalPreferencesReady) return;
            ShowElectricalVisualPreferences();
            RefreshElectricalVisualPolicy();
            if(!CurrentWorkbenchAppearanceSettings.ElectricalVisualsEnabled)
            {
                ResetElectricalVisualFrame("globally disabled",false);
                return;
            }
            // Only use an already published immutable endpoint while a worker
            // owns the session. No visual preference can run/advance a solve.
            if(_dcElectricalVisualSnapshot!=null)
            {
                PublishDcElectricalVisuals();
                return;
            }
            var run=_runtimeLastPublished;
            if(!_runtimeBusy&&_runtimeSession!=null) run=_runtimeSession.Snapshot();
            if(run!=null) PublishElectricalVisualFrame(run);
        }
        private void OnElectricalVisualMasterChanged(object sender,RoutedEventArgs e)
        {
            if(!_electricalPreferencesReady||_loadingElectricalPreferences) return;
            LabLogOperation();
            CurrentWorkbenchAppearanceSettings.ElectricalVisualsEnabled=ElectricalVisualsCheck.IsChecked==true;
            ElectricalVisualPreferencesChanged?.Invoke();
            PersistWorkbenchAppearance("Global electrical overlays updated; solver, clock, acquired data and wiring unchanged.");
        }
        private void OnApplyElectricalVisualPreferences(object sender,RoutedEventArgs e)
        {
            if(!_electricalPreferencesReady||_loadingElectricalPreferences) return;
            LabLogOperation();
            try
            {
                double volts=RuntimeNumber(ElectricalVoltageReferenceBox.Text);
                double amps=RuntimeNumber(ElectricalCurrentReferenceBox.Text);
                if(volts<1e-9||volts>1e9||amps<1e-12||amps>1e6)
                    throw new ArgumentException("Visual references: 1 nV..1 GV and 1 pA..1 MA; these are display mappings, not component ratings or solver tolerances.");
                var settings=CurrentWorkbenchAppearanceSettings;
                settings.ElectricalMotionEnabled=ElectricalMotionCheck.IsChecked==true;
                settings.ElectricalCurrentVisible=ElectricalCurrentCheck.IsChecked==true;
                settings.ElectricalVoltageVisible=ElectricalVoltageCheck.IsChecked==true;
                settings.ElectricalVoltageReference=volts;
                settings.ElectricalCurrentReference=amps;
                ElectricalVisualPreferencesChanged?.Invoke();
                PersistWorkbenchAppearance("Global V/I visual mappings saved. Electrical values, current signs and physical times unchanged.");
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                ElectricalVisualSettingsStatus.Text="Visual settings not applied: "+ex.Message;
            }
        }
        private void RefreshElectricalVisualPolicy()
        {
            if(!_electricalPreferencesReady||_scene==null) return;
            var settings=CurrentWorkbenchAppearanceSettings;
            bool visible=!_studioClosed&&IsVisible&&WindowState!=WindowState.Minimized;
            bool motion=visible&&settings.ElectricalMotionEnabled&&SystemParameters.ClientAreaAnimation;
            // Ambient StudioMotion/StudioDetails are deliberately independent:
            // decorative lighting cannot enable or disable electrical evidence.
            _scene.ConfigureElectricalVisuals(settings.ElectricalVisualsEnabled&&visible,
                settings.ElectricalCurrentVisible,settings.ElectricalVoltageVisible,motion);
            ElectricalVisualSettingsStatus.Text=settings.ElectricalVisualsEnabled
                ?"GLOBAL ON · accepted endpoint V/I · "+(motion?"accepted-time symbolic arrows":"static directions / reduced motion")
                :"GLOBAL OFF · no electrical overlay geometry or visual updates";
            if(settings.ElectricalVisualsEnabled&&visible&&_lastElectricalVisualFrame!=null)
                _scene.SetElectricalVisualFrame(_lastElectricalVisualFrame);
            if(!settings.ElectricalVisualsEnabled&&ElectricalVisualLegend!=null)
                ElectricalVisualLegend.Text="Electrical overlays off · enable globally in Studio / preferences.";
            RefreshElectricalHistoryReadout();
        }
        private void PublishElectricalVisualFrame(TransientResult run)
        {
            // A new transient publication supersedes a retained DC result even
            // while global overlays are off. Re-enabling must not revive DC.
            _dcElectricalVisualSnapshot=null;
            if(!_electricalPreferencesReady||!CurrentWorkbenchAppearanceSettings.ElectricalVisualsEnabled) return;
            try
            {
                var settings=CurrentWorkbenchAppearanceSettings;
                // One visual cycle per accepted simulation second. The phase
                // is locked to the accepted clock — never to the display
                // window — so turning time/div cannot remap marker positions
                // (continuation-16 P4). Speed and direction remain visual
                // scale, never source frequency, electron velocity, charge
                // integration or propagation delay.
                const double period=1.0;
                var frame=BenchElectricalVisualFrame.Create(run,_graph,_breadboards,_values,_passiveTerminalBindings,_dcSupply,_generator,_scope,
                    period,settings.ElectricalVoltageReference,settings.ElectricalCurrentReference);
                string refusal;
                if(!_electricalVisualLedger.Observe(frame,out refusal)) throw new ArgumentException(refusal);
                ObserveElectricalHistory(frame);
                _lastElectricalVisualFrame=frame;
                RefreshElectricalSelectionReadout();
                _electricalVisualRefusal=null;
                ElectricalVisualLegend.Text=frame.Summary;
                if(IsVisible&&WindowState!=WindowState.Minimized)
                {
                    _scene.SetElectricalVisualFrame(frame);
                    ElectricalVisualLegend.Text+=" Mapped geometry "+_scene.ElectricalRenderedItemCount+"; shown markers "+_scene.ElectricalVisibleMarkerCount+"; geometry unavailable "+_scene.ElectricalUnrenderableItemCount+".";
                }
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                // A visual mapping refusal must not fault/advance the physical
                // session or leave old arrows looking like a current endpoint.
                _lastElectricalVisualFrame=null;
                _electricalHistory.Interrupt("Electrical publication withheld: "+ex.Message);
                _scene.ResetElectricalVisuals();
                RefreshElectricalSelectionReadout();
                _electricalVisualRefusal=ex.Message;
                ElectricalVisualLegend.Text="Electrical overlay withheld: "+ex.Message;
                LabLogException(ex);
            }
        }
        private void ResetElectricalVisualFrame(string reason,bool discardStaticPoint=true)
        {
            _lastElectricalVisualFrame=null;
            if(discardStaticPoint)
            {
                _dcElectricalVisualSnapshot=null;
                _electricalVisualEpoch=Guid.NewGuid().ToString("N");
            }
            _electricalVisualLedger=new BenchElectricalVisualLedger();
            ResetElectricalHistory(reason,discardStaticPoint);
            RefreshElectricalSelectionReadout();
            _electricalVisualRefusal=null;
            _scene?.ResetElectricalVisuals();
            if(ElectricalVisualLegend!=null)
                ElectricalVisualLegend.Text="No accepted electrical overlay · "+reason+". Unknown current is not drawn as zero.";
        }
        private void SetElectricalInstrumentSelection(string identity)
        {
            _electricalSelectedLead=null;
            var parts=(identity??"").Split(':');
            if(parts.Length>=3&&int.TryParse(parts[1],out int channel)&&channel>=1&&channel<=4
                &&(parts[0]=="$scope"||parts[0]=="$supply"||parts[0]=="$generator")
                &&(parts[2]=="p"||parts[2]=="n"||parts[2]=="g"))
                _electricalSelectedLead=parts[0]+":"+parts[1]+":"+parts[2];
            RefreshElectricalSelectionReadout();
        }
        private BenchElectricalVisualSelection SelectedElectricalVisual()
        {
            if(_selectedBenchInstrument!=null)
                return BenchElectricalVisualSelection.Find(_lastElectricalVisualFrame,BenchVisualTargetKind.InstrumentLead,_electricalSelectedLead);
            if(!string.IsNullOrEmpty(_selectedJumperId))
                return BenchElectricalVisualSelection.Find(_lastElectricalVisualFrame,BenchVisualTargetKind.Jumper,_selectedJumperId);
            if(!_lastPicked.IsEmpty)
                return BenchElectricalVisualSelection.Find(_lastElectricalVisualFrame,BenchVisualTargetKind.Component,_lastPicked.Value);
            return null;
        }
        private void RefreshElectricalSelectionReadout()
        {
            RefreshDiscreteEvidenceActions();
            RefreshElectricalHistoryReadout();
            if(ElectricalSelectedReadout==null) return;
            var selected=SelectedElectricalVisual();
            if(selected!=null)
            {
                ElectricalSelectedReadout.Text=selected.CompactText();
                var cue=SelectedDiscreteCue(selected);
                if(cue?.ReversePolarizedVoltage==true) ElectricalSelectedReadout.Text+=" · REVERSE POLARIZED CAPACITOR VOLTAGE (no damage model)";
                return;
            }
            bool picked=_selectedBenchInstrument!=null||!string.IsNullOrEmpty(_selectedJumperId)||!_lastPicked.IsEmpty;
            ElectricalSelectedReadout.Text=_lastElectricalVisualFrame==null
                ?"No accepted electrical graphics frame for selection."
                :picked?"Selected target has no mapped electrical graphics item at this endpoint; no value is guessed."
                    :"Select a component, jumper or attached instrument lead for signed accepted V/I in this top area; wire selection does not open the dock.";
        }
        private DiscreteElectricalCue SelectedDiscreteCue(BenchElectricalVisualSelection selected)
        {
            if(selected?.Item.TargetKind!=BenchVisualTargetKind.Component) return null;
            var component=_graph.Component(new ComponentInstanceId(selected.Item.Id));
            if(component==null) return null;
            var template=PartLibrary.Resolve(component,_values);
            if(template==null||template.IsSource) return null;
            return new DiscreteElectricalCue(template,selected.Item,_values.TryGet(component.Id,out var value)?value.Junction:null);
        }
        private void OnInspectSelectedElectricalVisual(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            var selected=SelectedElectricalVisual();
            ShowBenchInspectionText("Selected electrical target · original accepted endpoint",selected==null
                ?"Select a mapped component or jumper after enabling global electrical overlays and publishing a transient endpoint. Unknown quantities are not replaced by zero."
                :selected.ToText()+"\n"+(SelectedDiscreteCue(selected)?.ToText()??"")+SelectedDiscreteSourceReceipt(selected));
        }
        private string SelectedDiscreteSourceReceipt(BenchElectricalVisualSelection selected)
        {
            if(selected?.Item.TargetKind!=BenchVisualTargetKind.Component) return "";
            var owner=new ComponentInstanceId(selected.Item.Id);
            if(!_values.TryGet(owner,out var value)||value.SourceDefinition==null) return "";
            return "\n\nPLACED SOURCE CONTEXT — not an independent authentication or operating-rating pass\n"
                +value.SourceDefinition.Describe(value)
                +"\nCurrent/voltage above comes from the accepted circuit endpoint. Source document metadata and package dimensions do not synthesize missing current, voltage or internal device state.\n";
        }
        private void OnInspectElectricalVisualFrame(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            ShowBenchInspectionText("Electrical graphics · accepted endpoint / explicit visual mapping",ElectricalVisualContextText());
        }
        private void OnExportElectricalVisualFrame(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            string temporary=null;
            try
            {
                // Capture the immutable frame before the file picker opens.
                // A background solver publication cannot alter this archive.
                var pinned=_lastElectricalVisualFrame;
                var files=new System.Collections.Generic.SortedDictionary<string,string>(StringComparer.Ordinal);
                foreach(var entry in BenchElectricalVisualExport.Create(pinned)) files.Add(entry.Key,entry.Value);
                files.Add("visual-preferences-at-export.txt",ElectricalVisualContextText());
                AddElectricalCheckpointExport(files,pinned);
                AddSelectedElectricalHistoryExport(files);
                files.Add("graphics-publications.csv",_electricalVisualLedger.Csv());
                files.Add("graphics-publications.txt",_electricalVisualLedger.OwnerChecks());
                if(_dcElectricalVisualSnapshot!=null&&pinned?.IsStaticOperatingPoint==true)
                    files.Add("original-dc-point-diagnostics.txt",_dcElectricalVisualSnapshot.OriginalPointDiagnostics);
                try
                {
                    files.Add("rendered-electrical-geometry.csv",_scene.ElectricalGeometryCsv(pinned));
                    files.Add("rendered-presentation-diagnostics.txt",_scene.ElectricalPresentationDiagnostics(pinned));
                    files.Add("rendered-presentation-diagnostics.csv",_scene.ElectricalPresentationDiagnosticsCsv(pinned));
                }
                catch(ArgumentException ex) { files.Add("rendered-electrical-geometry-unavailable.txt",ex.Message); }
                files.Add("rendered-geometry-contract.txt","Actual renderer route endpoints, current arrow anchors/directions and voltage-bar endpoints for this exact immutable frame, when retained. Metres are scene geometry, not electron displacement or an electromagnetic field. Missing geometry is explicitly reported; it does not invalidate the separately pinned electrical values. Path starts/ends identify the cached rendered cable/body axis, not inferred connectivity. Up to seven marker/endpoint rows per mapped target; no full mesh or screenshot is captured.");
                var selected=SelectedElectricalVisual();
                if(selected!=null&&ReferenceEquals(selected.Frame,pinned)) files.Add("selected-electrical-target.txt",selected.ToText());
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export one accepted electrical graphics frame · not a waveform",
                    Filter="Electrical graphics frame (*.zip)|*.zip",
                    DefaultExt=".zip",
                    AddExtension=true,
                    FileName="accepted-electrical-graphics.zip"
                };
                if(dialog.ShowDialog(this)!=true) return;
                temporary=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dialog.FileName)),".electrical-graphics-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var archive=new ZipArchive(stream,ZipArchiveMode.Create))
                    foreach(var entry in files)
                        using(var writer=new StreamWriter(archive.CreateEntry(entry.Key).Open(),new UTF8Encoding(false)))
                            writer.Write(entry.Value);
                File.Move(temporary,dialog.FileName,true);
                temporary=null;
                ElectricalVisualSettingsStatus.Text="Exported pinned electrical graphics · "+pinned.ClockLabel+", with mapping/provenance limitations; not raw trajectory samples.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ElectricalVisualSettingsStatus.Text="Electrical graphics export refused: "+ex.Message;
            }
            finally
            {
                if(temporary!=null)
                {
                    try { File.Delete(temporary); }
                    catch(IOException) { }
                    catch(UnauthorizedAccessException) { }
                }
            }
        }
        private string ElectricalVisualContextText()
        {
            var settings=CurrentWorkbenchAppearanceSettings;
            var text=new StringBuilder();
            text.AppendLine("GLOBAL ELECTRICAL GRAPHICS — presentation context, not calibrated field/particle simulation");
            text.Append("Enabled: ").Append(settings.ElectricalVisualsEnabled).Append(" / conventional-current arrows: ")
                .Append(settings.ElectricalCurrentVisible).Append(" / signed voltage bars: ").AppendLine(settings.ElectricalVoltageVisible.ToString());
            text.Append("Accepted-time motion preference: ").AppendLine(settings.ElectricalMotionEnabled.ToString());
            text.Append("Voltage reference: ").Append(settings.ElectricalVoltageReference.ToString("G17",CultureInfo.InvariantCulture))
                .Append(" V / current reference: ").Append(settings.ElectricalCurrentReference.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" A");
            text.AppendLine("Warm/red upward bar = positive terminal A−B; cyan downward bar = negative A−B. Bars float above the body/conductor, not electric field vectors or node voltage to earth.");
            text.AppendLine("Yellow arrows = conventional current, first declared pin to second or jumper start to end. Reverse sign reverses direction. Undetermined current is omitted, not zeroed. Exact zero has no moving arrow.");
            text.AppendLine("Only accepted published physical endpoints update the graphics. No wall-clock timer, interpolation, sub-step reconstruction, propagation/electron speed, RF field or current-density claim. Pause/completion freeze the accepted phase; reset/edits clear it.");
            text.AppendLine("A symbolic cycle spans 2.5 times current scope seconds/div (four cycles in ten divisions). Changing time/div can remap visual phase without changing source frequency or accepted electrical state. Undersampled published frames can alias/strobe; use raw scope data for waveform/frequency claims.");
            text.AppendLine("Coverage: supported placed two-terminal parts and explicit breadboard jumper conductors, up to 256 items. Instrument leads use their actual accepted lead-resistance branch current/drop, not setpoint or earth voltage. Ideal logical wires and individual copper strips do not receive guessed current arrows. Jumper voltage excludes endpoint contacts.");
            text.Append("Current renderer items: ").Append(_scene.ElectricalRenderedItemCount).Append(" / geometry unavailable: ").AppendLine(_scene.ElectricalUnrenderableItemCount.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("Global settings are application preferences, not project electrical fields. Reduced-motion Windows settings leave static direction arrows and signed bars; unrelated ambient studio animation is independent.");
            if(!string.IsNullOrEmpty(_electricalVisualRefusal)) text.Append("Last visual refusal: ").AppendLine(_electricalVisualRefusal);
            text.AppendLine();
            if(_lastElectricalVisualFrame?.IsStaticOperatingPoint==true)
                text.AppendLine("Current graphics source is a detached accepted DC point. The transient graphics-publication ledger is intentionally empty; no time-zero trajectory is invented.");
            text.AppendLine(_electricalVisualLedger.OwnerChecks());
            text.AppendLine(new BenchElectricalVisualAudit(_lastElectricalVisualFrame).ToText());
            text.AppendLine(_lastElectricalVisualFrame==null?"No retained accepted electrical visual frame.":_lastElectricalVisualFrame.ToText());
            return text.ToString();
        }
    }
}
