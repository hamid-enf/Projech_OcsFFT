using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private LabStarterProject _starterOrigin;
        private string _documentTitle="Circuit Laboratory";

        private LabProject SnapshotBenchDocument()
        {
            // Serialization/inspection owns a document copy, never a mutable
            // alias to the live editor or worker-owned transient session.
            // VH-01: the FromJson(ToJson()) tail that used to enforce this
            // with a full document round-trip is gone — the graph is cloned
            // below and the loader's content checks run explicitly. Parameter
            // records are shared by design: replaced wholesale, never mutated
            // in place.
            var project=new LabProject
            {
                Title=_documentTitle,
                AppVersion=typeof(CircuitLabWindow).Assembly.GetName().Version?.ToString()??"",
                Graph=_graph.Clone(), // VH-01: was a shared alias; the JSON tail that closed it is gone
                PhysicalParts=_physicalParts.Clone(),
                PhysicalSettings=_physicalSettings.Prune(_graph),
                AmbientCelsius=_ambientCelsius,
                ProbeLoading=_probeMode.ToString(),
                BreadboardSeats=_breadboardSeats.Clone(),
                Breadboards=_breadboards.Clone(),
                DcSupply=_dcSupply.Clone(),
                Generator=_generator.Clone(),
                Scope=_scope.Clone(),
                InstrumentLayout=_scene.InstrumentLayout.Clone(),
                WireRoutes=_wireRoutes.Clone(),
                AutomaticCableMode=_scene.AutomaticCableMode
            };
            foreach(var pair in _placements) project.Placements.Set(pair.Key,pair.Value);
            foreach(var id in _values.Ids)
            {
                PartValue value;
                if(_values.TryGet(id,out value)) project.Values.Set(id,value);
            }
            // VH-01: the JSON round-trip tail is gone. The two things it did
            // are now explicit: the graph was cloned in the assembly above
            // (it used to be a shared alias), and the loader's content
            // checks run on the assembled document under the same refusal
            // contract the old Ok gate had.
            string refusal=project.ContentRefusalDetail();
            if(refusal!=null) throw new InvalidOperationException("Current project snapshot was refused: "+refusal);
            return project;
        }

        private static string StarterGuideText(LabStarterCircuit guide)
        {
            var text=new StringBuilder();
            text.AppendLine(guide.Title);
            text.AppendLine();
            text.AppendLine(guide.Purpose);
            text.AppendLine();
            text.AppendLine("IDEAL EXPLANATORY REFERENCE (not loaded-network pass bounds)");
            text.AppendLine(guide.IdealReference);
            text.AppendLine();
            text.AppendLine("OWNER CHECKS — not yet executed by the agent");
            for(int i=0;i<guide.OwnerChecks.Count;i++)
                text.Append(i+1).Append(". ").AppendLine(guide.OwnerChecks[i]);
            text.AppendLine();
            text.AppendLine("EXPLICIT START SETTINGS");
            text.Append("Engine ceiling: ").Append(guide.MaximumStepSeconds.ToString("G9",CultureInfo.InvariantCulture)).AppendLine(" s");
            text.Append("Timed record: ").Append(guide.RecordSeconds.ToString("G9",CultureInfo.InvariantCulture)).AppendLine(" s");
            text.Append("Playback: ").Append(guide.PlaybackRate.ToString("G9",CultureInfo.InvariantCulture)).AppendLine(" physical s / wall s");
            text.Append("Scope: ").Append(guide.SecondsPerDivision.ToString("G9",CultureInfo.InvariantCulture)).AppendLine(" s/div, Roll, CH1=input, CH2=output");
            text.AppendLine("Unenergized C/L, ambient 25 C, physical lumped bench model. Nothing runs until Play/analysis is explicitly requested.");
            text.AppendLine();
            text.AppendLine(guide.Limitation);
            return text.ToString();
        }

        private void OnStarterCircuits(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            var window=new Window
            {
                Owner=this,
                Title="Explicit starter circuits · combined owner checks, not certified results",
                Width=1040,
                Height=720,
                MinWidth=760,
                MinHeight=480,
                WindowStartupLocation=WindowStartupLocation.CenterOwner
            };
            window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
            var layout=new Grid {Margin=new Thickness(12)};
            layout.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            layout.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            layout.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(300)});
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var warning=new TextBlock
            {
                Text="Loading replaces the workspace only after confirmation. Save existing work first. Startup remains empty. These are editable physical projects, not executed test reports.",
                TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(0,0,0,12)
            };
            Grid.SetColumnSpan(warning,2);
            layout.Children.Add(warning);
            var choices=new ListBox {ItemsSource=LabStarterCircuits.All,Margin=new Thickness(0,0,12,0)};
            Grid.SetRow(choices,1);
            layout.Children.Add(choices);
            var guideText=new TextBox
            {
                IsReadOnly=true,
                TextWrapping=TextWrapping.Wrap,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                Padding=new Thickness(10)
            };
            Grid.SetRow(guideText,1);
            Grid.SetColumn(guideText,1);
            layout.Children.Add(guideText);
            choices.SelectionChanged+=(s,args)=>
            {
                var guide=choices.SelectedItem as LabStarterCircuit;
                guideText.Text=guide==null?"Select a circuit.":StarterGuideText(guide);
            };
            choices.SelectedIndex=0;
            var buttons=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
            var load=new Button {Content="Replace workspace with selected circuit",Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,8,0)};
            var cancel=new Button {Content="Close without changes",Padding=new Thickness(12,6,12,6),IsCancel=true};
            cancel.Click+=(s,args)=>window.Close();
            load.Click+=(s,args)=>
            {
                var guide=choices.SelectedItem as LabStarterCircuit;
                if(guide==null) return;
                if(_runtimeBusy)
                {
                    guideText.Text="Wait for the current accepted-step boundary, Pause, and try again. No workspace was replaced.";
                    return;
                }
                if(MessageBox.Show(window,"Replace the current workspace and reset its trajectory? Unsaved edits will be lost. This does not run or validate the circuit.",
                    "Load explicit starter",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
                OnRuntimePause(sender,e);
                if(_runtimeBusy)
                {
                    guideText.Text="Pause requested. Wait for the accepted-step boundary, then select Load again; no workspace was replaced.";
                    return;
                }
                try
                {
                    // Finish all placement/connection validation before the
                    // live window adopts the newly allocated document.
                    var starter=LabStarterProjectBuilder.Create(guide.Kind);
                    AdoptProject(starter.Project);
                    _starterOrigin=starter;
                    ApplyStarterTransport(guide);
                    ResultBox.Text=StarterGuideText(guide)+"\n\nORIGINAL WIRING MANIFEST\n"+string.Join("\n",starter.Wiring);
                    StatusLine.Text=string.IsNullOrEmpty(_passiveCompilationFailure)
                        ?"Loaded explicit starter: "+guide.Title+". Not running; no test result claimed."
                        :"Starter document loaded but network compilation refused: "+_passiveCompilationFailure;
                    if(!string.IsNullOrEmpty(_passiveCompilationFailure)) ResultBox.Text+="\n\nCOMPILATION REFUSED: "+_passiveCompilationFailure;
                    LabLog(LabLogLevel.Info,"starter.loaded",guide.Kind.ToString());
                    window.Close();
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
                {
                    LabLogException(ex);
                    guideText.Text="Starter load refused: "+ex.Message+"\nNo simulation was started. If adoption had begun, inspect the workspace before continuing.";
                }
            };
            buttons.Children.Add(load);
            buttons.Children.Add(cancel);
            Grid.SetRow(buttons,2);
            Grid.SetColumnSpan(buttons,2);
            layout.Children.Add(buttons);
            window.Content=layout;
            window.ShowDialog();
        }

        private void ApplyStarterTransport(LabStarterCircuit guide)
        {
            RuntimeUnenergizedCheck.IsChecked=true;
            RuntimeRecordMode.IsChecked=true;
            RuntimeIdealNetworkCheck.IsChecked=false;
            RuntimeEngineStepUnit.SelectedIndex=0;
            RuntimeEngineStepBox.Text=guide.MaximumStepSeconds.ToString("G17",CultureInfo.InvariantCulture);
            RuntimeDurationUnit.SelectedIndex=0;
            RuntimeDurationBox.Text=guide.RecordSeconds.ToString("G17",CultureInfo.InvariantCulture);
            RuntimeRateBox.Text=guide.PlaybackRate.ToString("G17",CultureInfo.InvariantCulture);
            RuntimeAmbientBox.Text="25";
            RuntimeStepBox.Text="1";
            RuntimeStepUnit.SelectedIndex=guide.RecordSeconds<.001?2:guide.RecordSeconds<.1?1:0;
            _scope.Invalidate();
            ShowScopeSettings();
            RenderScopeFrame();
        }

        private void OnInspectBenchConnections(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            if(_runtimeBusy)
            {
                StatusLine.Text="Pause and wait for the accepted-step boundary before taking a document inspection snapshot.";
                return;
            }
            try
            {
                var report=BenchConnectionInspection.Inspect(SnapshotBenchDocument());
                ResultBox.Text=report.ToText();
                StatusLine.Text=report.Summary;
                ShowBenchInspectionText("Current bench connections · static inspection only",report.ToText()+"\n\n"+LaunchInspectionText());
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text="Connection inspection refused: "+ex.Message;
                StatusLine.Text="Connection snapshot failed; no clean report inferred.";
            }
        }

        private void ShowBenchInspectionText(string title,string text)
        {
            var view=new TextBox
            {
                Text=text,
                IsReadOnly=true,
                TextWrapping=TextWrapping.Wrap,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                Margin=new Thickness(12)
            };
            var window=new Window
            {
                Owner=this,
                Title=title,
                Width=920,
                Height=680,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Content=view
            };
            window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
            window.ShowDialog();
        }

        private void OnExportBenchCheckBundle(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            if(_runtimeBusy)
            {
                StatusLine.Text="Pause and wait for the accepted-step boundary before exporting a bench-check bundle.";
                return;
            }
            string temporary=null;
            try
            {
                var document=SnapshotBenchDocument();
                var report=BenchConnectionInspection.Inspect(document);
                var notes=new SortedDictionary<string,string>(StringComparer.Ordinal);
                foreach(var note in BenchCheckBundle.Create(document,report,_starterOrigin,TransportInspectionText(),CaptureElectricalPresentationBundle()))
                    notes.Add(note.Key,note.Value);
                foreach(var note in CurrentPartLibraryEvidence()) notes.Add(note.Key,note.Value);
                foreach(var note in PinnedObservationEvidence()) notes.Add(note.Key,note.Value);
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export editable bench and owner-check context · not a pass certificate",
                    Filter="Bench check bundle (*.zip)|*.zip",
                    DefaultExt=".zip",
                    AddExtension=true,
                    FileName="bench-owner-check.zip"
                };
                if(dialog.ShowDialog(this)!=true) return;
                temporary=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dialog.FileName)),".bench-check-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var archive=new ZipArchive(stream,ZipArchiveMode.Create))
                {
                    foreach(var entry in notes)
                    {
                        using(var writer=new StreamWriter(archive.CreateEntry(entry.Key).Open(),new UTF8Encoding(false)))
                            writer.Write(entry.Value);
                    }
                }
                File.Move(temporary,dialog.FileName,true);
                temporary=null;
                StatusLine.Text="Exported current editable bench, connection inspection and owner-check context. Optional bounded electrical display observations included; no raw scope waveform, logs or executed pass/fail results.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Bench check export refused: "+ex.Message;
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

        private string LaunchInspectionText()
        {
            var text=new StringBuilder();
            text.AppendLine("READ-ONLY LAUNCH CONTEXT — no plan creation, solve, state advance or accuracy guarantee");
            try
            {
                double requested=RuntimeSeconds(RuntimeEngineStepBox.Text,RuntimeEngineStepUnit.SelectedIndex);
                double duration=RuntimeSeconds(RuntimeDurationBox.Text,RuntimeDurationUnit.SelectedIndex);
                double rate=RuntimeNumber(RuntimeRateBox.Text);
                double ambient=RuntimeNumber(RuntimeAmbientBox.Text);
                if(requested<=0||duration<=0||rate<=0||ambient<=-273.15||ambient>2000)
                    throw new ArgumentException("Positive engine ceiling, duration and pacing, with ambient above absolute zero and at most 2000 C, are required.");
                var clock=BenchClockSelection.Resolve(requested,_generator,_dcSupply,_scope,_resistorThermalBindings);
                text.AppendLine(clock.Description);
                text.Append("Effective ceiling under current source/receiver/thermal clock constraints: ")
                    .Append(clock.InternalStepSeconds.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" s");
                text.AppendLine("This is an integration ceiling, not measured frontend bandwidth or guaranteed accepted step size. Later constraints/rejections may require smaller steps.");
                bool timed=RuntimeRecordMode.IsChecked==true;
                if(timed)
                {
                    double minimum=Math.Ceiling(duration/clock.InternalStepSeconds);
                    text.Append("Timed record minimum steps at this ceiling: ")
                        .Append(double.IsFinite(minimum)?minimum.ToString("G9",CultureInfo.InvariantCulture):"unrepresentably large").AppendLine();
                    text.Append("Requested playback wall-time target: ")
                        .Append((duration/rate).ToString("G9",CultureInfo.InvariantCulture)).AppendLine(" s; CPU may fall behind without skipping physics.");
                    if(minimum>1e8) text.AppendLine("WARNING: more than 100 million minimum steps; no interactive completion promise.");
                }
                else text.AppendLine("Continuous Play: record-duration field is not an automatic stop. History is bounded, not an unlimited waveform archive.");
                double window=10*_scope.Settings.SecondsPerDivision;
                double needed=Math.Ceiling(window/clock.InternalStepSeconds)+2;
                text.Append("Ten-division scope window requests at least ")
                    .Append(needed.ToString("G9",CultureInfo.InvariantCulture)).AppendLine(" raw endpoints at this ceiling (before smaller accepted steps).");
                if(needed>20001)
                {
                    if(_scope.Settings.Mode==ScopeTriggerMode.Roll)
                        text.AppendLine("WARNING: Roll permits partial raw coverage. A complete ten-division raw window is not promised; retained-history summaries are a separate view.");
                    else text.AppendLine("WARNING: this non-Roll window exceeds the transport's 20,001 sample ceiling and will be refused unless settings change.");
                }
                text.AppendLine("Actual retained capacity can be lower under per-sample inventory budgets. This inspection does not reserve memory, certify full capture coverage, or acknowledge trigger crossings.");
                if(ambient!=_ambientCelsius)
                    text.AppendLine("WARNING: ambient edit differs from the compiled document ambient. Starting a new trajectory recompiles; exported document retains its applied ambient.");
                if(RuntimeIdealNetworkCheck.IsChecked==true)
                    text.AppendLine("Explicit ideal-lumped GHz contract selected: not calibrated RF breadboard fidelity. Component validity still applies.");
                text.Append("Current compilation status: ")
                    .AppendLine(string.IsNullOrEmpty(_passiveCompilationFailure)?"no refusal recorded (not proof of successful execution)":_passiveCompilationFailure);
                text.AppendLine("The original starter settings are historical hints only. Current edited UI/source settings govern a new run, while a paused trajectory has its own captured initial-state/fidelity/history contract.");
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is FormatException||ex is OverflowException)
            {
                text.Append("LAUNCH SETTINGS REFUSED BY READ-ONLY INSPECTION: ").AppendLine(ex.Message);
                text.AppendLine("No clean launch or convergence result is inferred. Correct the front-panel fields before Play.");
            }
            return text.ToString();
        }

        private string TransportInspectionText()
        {
            var text=new StringBuilder();
            text.AppendLine("UI SETTINGS AT DOCUMENT SNAPSHOT — not necessarily the settings of an older accepted run/frame");
            text.Append("Engine max text: ").Append(RuntimeEngineStepBox.Text).Append(" / unit index ").AppendLine(RuntimeEngineStepUnit.SelectedIndex.ToString(CultureInfo.InvariantCulture));
            text.Append("Record duration text: ").Append(RuntimeDurationBox.Text).Append(" / unit index ").AppendLine(RuntimeDurationUnit.SelectedIndex.ToString(CultureInfo.InvariantCulture));
            text.Append("Timed record: ").AppendLine((RuntimeRecordMode.IsChecked==true).ToString());
            text.Append("Unenergized C/L: ").AppendLine((RuntimeUnenergizedCheck.IsChecked==true).ToString());
            text.Append("Ideal lumped contract: ").AppendLine((RuntimeIdealNetworkCheck.IsChecked==true).ToString());
            text.Append("Physical s / wall s text: ").AppendLine(RuntimeRateBox.Text);
            text.Append("Ambient edit text: ").AppendLine(RuntimeAmbientBox.Text);
            text.Append("Last visible clock: ").AppendLine(RuntimeClockText.Text);
            text.Append("Network compilation refusal: ").AppendLine(string.IsNullOrEmpty(_passiveCompilationFailure)?"none recorded (not proof of execution)":_passiveCompilationFailure);
            text.AppendLine("Time unit indices: 0=s, 1=ms, 2=us, 3=ns, 4=ps, 5=fs. Display unit selection does not set source frequency or physical playback rate.");
            var frame=_scope.LastFrame;
            if(frame==null) text.AppendLine("No current scope frame.");
            else
            {
                text.AppendLine("LAST CAPTURE METADATA ONLY — frame can precede current edits; no samples are bundled");
                text.Append("Status: ").AppendLine(frame.Status);
                text.Append("Has data: ").Append(frame.Ok).Append(" / history summary: ").Append(frame.IsHistorySummary).Append(" / triggered: ").AppendLine(frame.Triggered.ToString());
                text.Append("Traces: ").Append(frame.Traces.Count).Append(" / raw time count: ").AppendLine(frame.TimeSpan.Length.ToString(CultureInfo.InvariantCulture));
            }
            text.AppendLine();
            text.AppendLine(LaunchInspectionText());
            text.AppendLine(ElectricalVisualContextText());
            return text.ToString();
        }
    }
}
