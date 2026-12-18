// =====================================================================
// ENF OcsFFT — App / Views / CircuitLabWindow.xaml.cs
// ---------------------------------------------------------------------
// R297 Phase 1: the laboratory's window.
//
// This is a VIEW. It owns no physics, no connectivity and no solver state:
// every number it shows comes from Core/Lab, and every object in the 3D scene
// comes from the `CircuitGraph` that was loaded. If this file ever computes a
// voltage, that is a defect.
//
// Startup is deliberately empty. Physical starter circuits are explicit
// opt-in documents with owner-check guides, never implicit test results.
//
// Handbook: §15 (3D and schematic are complementary), §28.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Solver;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow : Window
    {
        private CircuitGraph _graph;
        private List<LabElement> _elements;
        private List<DiodeElement> _diodes;
        private LabScene3D _scene;
        private Dictionary<ComponentInstanceId, Placement> _placements;
        private ProbeLoadingMode _probeMode = ProbeLoadingMode.Realistic;
        /// <summary>The probe is a COMPONENT of this circuit, not a view
        /// setting: it has an owner, a tip net and two elements, and when the
        /// mode says "realistic" those elements are in the matrix the solver
        /// sees. A mode that only changes a label would be a lie.</summary>
        private ProbeModel _probe;
        /// <summary>Every structural change goes through the editor, so the
        /// netlist cannot be edited by a path that skips validation.</summary>
        private LabEditor _editor;
        /// <summary>What each part IS. The single source of element values;
        /// the window never writes a number into a ParameterSpec itself.</summary>
        private ValueMap _values = new ValueMap();
        private BreadboardSeatMap _breadboardSeats = new BreadboardSeatMap();
        private BreadboardWorkspace _breadboards = new BreadboardWorkspace();
        private WireRouteMap _wireRoutes = new WireRouteMap();
        private DcPowerSupply _dcSupply = new DcPowerSupply();
        private SignalGenerator _generator = new SignalGenerator();
        private BenchOscilloscope _scope = new BenchOscilloscope();
        private BoardId _activeBoardId = BreadboardWorkspace.MainBoardId;
        private bool _suppressBoardSelection;
        private BreadboardElectricalProfile _breadboardProfile =
            BreadboardElectricalProfile.CreateGenericEstimate();
        private ComponentInstanceId _lastPicked;
        /// <summary>False until the constructor has finished building the
        /// circuit. SelectionChanged handlers run during initialisation, before
        /// the things they depend on exist; this is how they tell.</summary>
        private bool _built;
        private double _ambientCelsius = 25.0;

        private PinId _lastPin;
        private static readonly ComponentInstanceId ProbeOwner = new ComponentInstanceId("probe1");

        // The nets are Core's, not the view's: a view that names its own nets
        // can measure a net the solver never stamped.
        //
        // AND THEY ARE NOT THE FIXTURE'S. They used to be, when the window
        // could only ever hold the built-in RC divider. Once a project can be
        // opened, "mid" is an id the loaded circuit may not contain, and every
        // analysis would refuse with a message about assembly that reads like
        // a solver bug. These ask the circuit instead.
        // NOT static. These read instance fields, and `static` on a getter that
        // touches `this` is CS0120 -- it compiled as a plan and never as code.
        private NetId Vin { get { return _measuredSupply; } }
        private NetId Mid { get { return _measuredNet; } }
        private NetId Gnd { get { return _groundNet; } }

        private NetId _measuredNet;
        private NetId _groundNet;
        private NetId _measuredSupply;
        private bool _restoringProbeMode;

        /// <summary>
        /// Chooses the net to measure: the ground is asked for by its FLAG, and
        /// the measured net is the one with the most pins that is not ground
        /// and not the supply -- which for a divider is the midpoint, for a
        /// series chain is the joint, and for a one-part circuit is the only
        /// candidate. Naming the choice is better than hardcoding "mid" and
        /// failing on every other circuit.
        /// </summary>
        private void ResolveMeasurementNets()
        {
            _groundNet = default(NetId);
            _measuredNet = default(NetId);
            _measuredSupply = default(NetId);

            var referenceGraph=_solverGraph??_graph;
            if(referenceGraph.Ground!=null) _groundNet=referenceGraph.Ground.Id;

            // The supply is the net the voltage source's first pin sits on.
            for (int i = 0; i < _elements.Count; i++)
            {
                if (_elements[i].Kind == ElementKind.VoltageSource)
                {
                    _measuredSupply = _elements[i].NetA;
                    break;
                }
            }

            int best = -1;
            for (int i = 0; i < _graph.Nets.Count; i++)
            {
                Net net = _graph.Nets[i];
                if (net.IsGround||net.Id==_groundNet||net.Id.Value.StartsWith("$pbb.",StringComparison.Ordinal)) continue;
                // Synthetic copper nodes belong to the physical model, not to
                // the user's measurement target picker.
                if (net.Id.Value.StartsWith("$pbb.copper.", StringComparison.Ordinal)) continue;
                if (!_measuredSupply.IsEmpty && net.Id.Equals(_measuredSupply)) continue;
                if (net.Pins.Count > best) { best = net.Pins.Count; _measuredNet = net.Id; }
            }
        }

        public CircuitLabWindow()
        {
            InitializeComponent();
            InitializeLabFeatureAccess();
            InitializeLabDiagnostics();

            _scene = new LabScene3D(LabViewport);
            _scene.SceneWarningsUpdated += warnings =>
            {
                StatusLine.Text = "Scene warning: " + warnings.Count
                    + " component/visual item(s) were omitted; circuit data was not changed.";
                ResultBox.Text = string.Join(Environment.NewLine, warnings);
            };
            InitializeCableGeometryPreview();
            _scene.CableRoutesUpdated += count =>
            {
                _cableShapeCancellation?.Cancel(); _cableShapeCsv=null;
                InvalidateAuthoredBendPreparation();
                CableRoutingNote.Text=count+" raised-route fallback(s) · "+_scene.CableClearanceWarnings+" cable-envelope proximity witness(es)"+(_scene.CableClearanceIncomplete?" · CHECK INCOMPLETE":"")+". Open Cable clearance report for locations; geometry warnings do not establish an electrical short or electrical safety.";
                RefreshElectricalSelectionReadout();
                CableRoutingNote.Visibility=count>0||_scene.CableClearanceWarnings>0||_scene.CableClearanceIncomplete?Visibility.Visible:Visibility.Collapsed;
            };
            InitializeWorkbenchAppearance();
            InitializeElectricalVisualPreferences();
            _scene.FitWorkbench();

            foreach (ProbeLoadingMode m in Enum.GetValues(typeof(ProbeLoadingMode)))
                ProbeModeCombo.Items.Add(m.ToString());
            ProbeModeCombo.SelectedIndex = (int)ProbeLoadingMode.Realistic;

            RefreshPalette();
            LoadEmptyWorkspace();
            UpdateBreadboardProfileFields();

            // Workspace initialization is complete, even with no circuit nets.
            // Probe construction below remains a no-op until a tip net exists.
            _built = true;
            BuildProbe();
            InitializeRuntimeTransport();
            InitializeWorkbenchNavigation();
        }

        /// <summary>
        /// A ×10 passive probe: 10 MΩ ∥ 15 pF, tip on the measured net. The
        /// values carry provenance like every other part, and the report shows
        /// what the load costs, so the number is never hidden from the user.
        ///
        /// Split in two on purpose: the COMPONENT is registered once (adding
        /// it twice throws), while the MODEL is rebuilt whenever the mode
        /// changes. Conflating them is the classic "works until you touch the
        /// combo box" bug.
        /// </summary>
        private void RegisterProbeComponent()
        {
            _graph.AddComponent(ProbeOwner, new ComponentDefinitionId("probe.passive.x10"), "PR1");
            _graph.SetPins(ProbeOwner, new[]
            {
                new PinDefinition("tip", PinElectricalType.Passive, 1),
                new PinDefinition("ref", PinElectricalType.Passive, 2)
            });
            if (_measuredNet.IsEmpty || _groundNet.IsEmpty) return;   // nothing to probe yet
            _graph.Connect(PinId.Of(ProbeOwner, "tip"), _measuredNet);
            _graph.Connect(PinId.Of(ProbeOwner, "ref"), _groundNet);
        }

        /// <summary>The probe's electrical identity in the current mode.</summary>
        private void BuildProbe()
        {
            // A probe without a tip net is not a probe, and ProbeModel is right
            // to refuse one -- that refusal is the model's contract.
            //
            // The WINDOW is what used to violate it: the constructor sets
            // ProbeModeCombo.SelectedIndex BEFORE LoadEmptyWorkspace(), which raises
            // SelectionChanged synchronously, which calls here while
            // _measuredNet is still empty. The user saw a modal dialog
            // ("a probe needs a tip net") during startup, and the app was
            // already unusable before anything was drawn.
            //
            // The fix is ordering, not a softer model: there is simply no probe
            // to build until the circuit has a net to put it on.
            // Physical scope tips already carry their declared R/C inputs. Do
            // not invent a second legacy probe unless it exists in the document.
            if (_measuredNet.IsEmpty || (_scope!=null&&_scope.HasTips&&_graph.Component(ProbeOwner)==null))
            {
                _probe = null;
                UpdateLegacyProbeNote();
                return;
            }

            var prov = new Provenance(SourceKind.Datasheet, "generic ×10 passive probe");
            _probe = new ProbeModel(ProbeOwner, _measuredNet,
                ParameterSpec.Exact("Rin", "ohm", 10e6, prov),
                ParameterSpec.Exact("Cin", "F", 15e-12, prov),
                _probeMode);
            UpdateLegacyProbeNote();
        }

        private void UpdateLegacyProbeNote()
        {
            if(ProbeNote==null) return;
            ProbeNote.Text=_probe==null
                ?"No legacy probe attached. Physical scope channels retain their own declared input R/C, independent of this legacy mode."
                :_probeMode==ProbeLoadingMode.Ideal
                    ?"Legacy probe is ideal: its additional load is zero. Physical scope inputs, if attached, remain modeled."
                    :_probeMode==ProbeLoadingMode.RealisticButExcluded
                        ?"Legacy probe load is reported but excluded. Physical scope inputs, if attached, remain modeled."
                        :"Legacy probe adds 10 Mohm || 15 pF at its declared measurement target, in addition to any physical scope inputs.";
        }

        private void RestoreLegacyProbeMode(string saved)
        {
            ProbeLoadingMode mode;
            if(!Enum.TryParse(saved,false,out mode)||!Enum.IsDefined(typeof(ProbeLoadingMode),mode))
                throw new ArgumentException("Unknown saved legacy probe loading mode.");
            _restoringProbeMode=true;
            try
            {
                _probeMode=mode;
                ProbeModeCombo.SelectedIndex=(int)mode;
            }
            finally { _restoringProbeMode=false; }
        }

        /// <summary>
        /// The elements the solver should see, including the probe's load only
        /// when the mode says it is stamped. Ideal and RealisticButExcluded
        /// both leave the matrix alone -- they differ in what the REPORT says,
        /// which is the distinction step 7 exists to make.
        /// </summary>
        private List<LabElement> ElementsWithProbe()
        {
            var list = new List<LabElement>(_elements);
            if (_probe == null) return list;
            if (_probeMode == ProbeLoadingMode.RealisticButExcluded) return list;
            if (_groundNet.IsEmpty) return list;
            list.AddRange(_probe.LoadElements(_groundNet));
            return list;
        }

        /// <summary>Recompute the probe's report from TWO real operating points:
        /// the circuit as it is, and the circuit with the probe removed.
        /// Static: every input is snapshotted by the caller on the UI thread,
        /// so the two DC solves can run off the dispatcher (VH-03).</summary>
        private static ProbeReport MeasureProbeError(double frequencyHz, ProbeModel probe,
            CircuitGraph graph, List<LabElement> elementsWithProbe, List<LabElement> bareElements,
            List<DiodeElement> diodes, DcPowerSupply supply, NetId measuredNet)
        {
            if (probe == null) return null;
            return MeasureProbeErrorCore(frequencyHz, probe, graph, elementsWithProbe, bareElements, diodes, supply, measuredNet);
        }

        /// <summary>Dispatcher-thread convenience overload: snapshots the
        /// window's current probe configuration, then runs the two DC solves.
        /// Handlers that must not block the UI call the parameterised
        /// overload with snapshots taken before their await instead.</summary>
        private ProbeReport MeasureProbeError(double frequencyHz)
        {
            if (_probe == null) return null;
            return MeasureProbeError(frequencyHz, _probe, _solverGraph ?? _graph, ElementsWithProbe(),
                new List<LabElement>(_elements), _diodes, _dcSupply, _measuredNet);
        }

        private static ProbeReport MeasureProbeErrorCore(double frequencyHz, ProbeModel probe,
            CircuitGraph graph, List<LabElement> elementsWithProbe, List<LabElement> bareElements,
            List<DiodeElement> diodes, DcPowerSupply supply, NetId measuredNet)
        {
            if (probe == null) return null;
            OperatingPointResult stamped;
            OperatingPointResult bare;
            try
            {
                stamped = DcSupplyNetwork.Solve(graph, elementsWithProbe, diodes, supply.Clone());
                bare = DcSupplyNetwork.Solve(graph, bareElements, diodes, supply.Clone());
            }
            catch (Exception)
            {
                return null;
            }
            if (!stamped.Ok || !bare.Ok) return null;
            return ProbeAnalysis.Measure(probe, frequencyHz,
                bare.VoltsAt(measuredNet), stamped.VoltsAt(measuredNet));
        }

        // =================================================================
        // The circuit
        // =================================================================

        /// <summary>
        /// A clean startup workspace: one empty board, unconnected instruments,
        /// no implicit fixture, probe, component values, contacts or wire routes.
        /// Opening a saved project remains a separate explicit operation.
        /// </summary>
        private void LoadEmptyWorkspace()
        {
            _physicalPublicationJournal=null;
            _lastPhysicalDocumentReceipt=null;
            _physicalDocumentRecoveryRequired=false;
            FinishInstrumentMove(true); _selectedBenchInstrument=null;
            // Start with no circuit, contacts, routes or probe component.
            // Example fixtures remain test/example data, never implicit parts.
            _graph = new CircuitGraph();
            _elements = new List<LabElement>();
            _diodes = new List<DiodeElement>();
            _values = new ValueMap();
            _physicalParts=new ProjectPhysicalPartMap();
            _physicalSettings=new ProjectPhysicalSettings();
            _scene.PhysicalParts=_physicalParts;
            _scene.PhysicalPublication=null;
            _probe = null; _lastPicked=default(ComponentInstanceId); _lastPin=default(PinId);
            _placements = new Dictionary<ComponentInstanceId, Placement>();
            _breadboards = BreadboardWorkspace.CreateDefault(_breadboardProfile);
            _breadboardSeats = new BreadboardSeatMap();
            _supplyTipChannel=0; _generatorTipChannel=0; _scopeTipChannel=0;
            InstrumentAttachBanner.Visibility=Visibility.Collapsed;
            _scene.InstrumentLayout=new BenchInstrumentLayout();
            _scope=new BenchOscilloscope(); _scene.Scope=_scope; ShowScopeSettings();
            _generator=new SignalGenerator();
            _scene.Generator=_generator;
            if(GeneratorResistanceBox!=null) ShowGeneratorChannel();
            _dcSupply = new DcPowerSupply();
            _scene.DcSupply = _dcSupply;
            ShowSupplyChannel();
            ResetAuthoredBendHistory();
            ResetJumperGeometryHistory();
            _wireRoutes = new WireRouteMap();
            RestoreAutomaticCableMode(WireRoutingMode.SmoothCurve);
            RefreshWireRouteChoices(default(WireRouteId));
            _activeBoardId = BreadboardWorkspace.MainBoardId;
            RefreshBreadboardChoices(_activeBoardId);
            _editor = new LabEditor(_graph);

            ResolveMeasurementNets();
            RebuildElements();
            ResultBox.Text="";

            try
            {
                _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
                StatusLine.Text = "Empty breadboard ready. Add parts from the component library or open a saved project.";
                SceneNote.Text = "1:1 metres \u00b7 " + _scene.PickableCount
                               + " pickable objects · " + _breadboards.Count + " board(s)";
                _scene.FitWorkbench(_breadboards, _placements);
            }
            catch (InvalidOperationException ex)
            {
                LabLogException(ex);
                StatusLine.Text = ex.Message;
            }

            RefreshGraphLine();
            RefreshNetChoices();
        }

        // =================================================================
        // Analysis: every number below comes from Core
        // =================================================================

        private async void OnRunOperatingPoint(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy) return;
            if(_passiveCompilationFailure.Length>0) { ResultBox.Text="Analysis refused: "+_passiveCompilationFailure; return; }
            InvalidateRuntime("Static analysis selected");
            OnOpenWorkspaceDock(new Button {Tag="report"},e);
            _lastOperatingPointReferenceReport=null;
            var dcGraph=_solverGraph??_graph;
            if (dcGraph.Ground==null)
            {
                ResultBox.Text="No primary numerical voltage datum is available in the compiled circuit.\n\n"
                    +"Place an explicit voltage-reference marker, or connect an instrument return that supplies a datum. "
                    +"A numerical datum does not add an earth bond or connect independent outputs. "
                    +"Additional independent connected domains receive their own local datums; cross-domain common-mode voltages remain unavailable.";
                return;
            }

            // Snapshot every input on the dispatcher; the DC Newton solve and
            // the two probe-error solves are the expensive part and run off
            // the UI thread (VH-03). LabElement/DiodeElement are immutable and
            // the supply is cloned, so the worker shares no mutable state with
            // live editing; everything that touches the window or the scene
            // runs after the await, under the same epoch guard every other
            // async analysis handler uses.
            var dcElements=ElementsWithProbe(); var dcSupply=_dcSupply.Clone();
            var dcDiodes=new List<DiodeElement>(_diodes);
            var storageBindings=_storageBindings;
            var bareElements=new List<LabElement>(_elements);
            var probe=_probe; var measuredNet=_measuredNet;
            int epoch=_runtimeEpoch;
            _passiveEffectBusy=true;
            try
            {
                ResultBox.Text="Solving DC operating point…";
                var outcome=await Task.Run(() =>
                {
                    var op=NonlinearStorageSolver.OperatingPoint(dcGraph,dcElements,dcDiodes,dcSupply,storageBindings);
                    InvalidOperationException validateFailure=null;
                    if(op.Ok)
                    {
                        try { NonlinearStorageSolver.Validate(op.System,op.X,dcElements,storageBindings); }
                        catch(InvalidOperationException ex) { validateFailure=ex; op.Ok=false; op.FailureDetail=ex.Message; }
                    }
                    ProbeReport probeReport=null;
                    if(op.Ok&&probe!=null)
                        probeReport=MeasureProbeError(0.0,probe,dcGraph,new List<LabElement>(dcElements),bareElements,dcDiodes,dcSupply,measuredNet);
                    return (op:op,validateFailure:validateFailure,probeReport:probeReport);
                });
                if(epoch!=_runtimeEpoch) return;
                var op=outcome.op;
                if(outcome.validateFailure!=null) LabLogException(outcome.validateFailure);
                if(op.Ok) { _dcSupply=dcSupply; _scene.DcSupply=_dcSupply; }
                if(!op.Ok) _dcSupply.InvalidateReadbacks();
                RefreshSupplyReadback();
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                UpdatePartObservations(op,dcElements);
                if (!op.Ok)
                {
                    ResultBox.Text = "DC operating point failed.\n\n" + op.FailureDetail;
                    return;
                }
                _lastOperatingPointReferenceReport=new OperatingPointReferenceReport(op,dcGraph);
                ResultBox.Text=_lastOperatingPointReferenceReport.Describe();

                if(_generator.HasTips) ResultBox.Text+="\nGenerator contribution is a static t=0 snapshot. Use generator Run for its time waveform.\n";
                ResultBox.Text+=DescribeMaterialBias(op,dcElements);
                ProbeReport report = outcome.probeReport;
                if (report != null)
                    ResultBox.Text += "\n" + report.Summary + "\n";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text="DC analysis refused: "+ex.Message;
            }
            finally
            {
                _passiveEffectBusy=false;
            }
        }

        private async void OnRunAcFrequency(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy) return;
            if(_passiveCompilationFailure.Length>0) { ResultBox.Text="Analysis refused: "+_passiveCompilationFailure; return; }
            InvalidateRuntime("Static analysis selected");
            OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
            if(RejectGeneratorAc()) return;
            if (RejectSupplyDynamicAnalysis()) return;
            double frequency;
            if (!double.TryParse(FrequencyBox.Text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out frequency)
                || !(frequency > 0.0) || double.IsInfinity(frequency))
            {
                ResultBox.Text = "Enter a finite frequency above 0 Hz.";
                return;
            }
            if (_measuredNet.IsEmpty || _groundNet.IsEmpty)
            {
                ResultBox.Text = "Select a measurable net and mark a ground before AC analysis.";
                return;
            }
            AssemblyFailure failure=default(AssemblyFailure);
            string detail=null;
            List<LabElement> acElements;
            IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitations;
            try { acElements=AcElementsWithMaterialBias(); excitations=AcExcitations(); }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { LabLogException(ex); ResultBox.Text="AC bias refused: "+ex.Message; return; }
            // Snapshot the graph's net table (same pattern as every async
            // analysis handler): the worker must not read a graph a live edit
            // can mutate in place. VH-03: the assembly+solve runs off the UI
            // thread; validation and publishing stay on the dispatcher.
            var acGraph=new CircuitGraph();
            foreach(var net in (_solverGraph??_graph).Nets) acGraph.AddNet(net.Id,net.IsGround);
            var measured=_measuredNet; var ground=_groundNet; var materialNote=_materialAcNote;
            int epoch=_runtimeEpoch;
            _passiveEffectBusy=true;
            try
            {
                ResultBox.Text="Solving AC response at "+Format(frequency)+" Hz…";
                AcPoint? point = await Task.Run(()=>AcAnalysis.AtFrequency(acElements,acGraph,
                    frequency,measured,ground,out failure,out detail,excitations));
                if(epoch!=_runtimeEpoch) return;
                if (!point.HasValue)
                {
                    ResultBox.Text = "AC analysis failed.\n\n" + detail;
                    return;
                }
                AcPoint value = point.Value;
                ResultBox.Text = "AC voltage, v(" + measured + ") - v(" + ground + ")\n"
                    + "  frequency = " + Format(value.FrequencyHz) + " Hz\n"
                    + "  magnitude = " + Format(value.Magnitude) + " V\n"
                    + "  phase = " + Format(value.PhaseDegrees) + " deg\n"
                    + "Uses the configured source amplitudes.\n"+materialNote;
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text="AC analysis refused: "+ex.Message;
            }
            finally
            {
                _passiveEffectBusy=false;
            }
        }

        private async void OnRunAcSweep(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy) return;
            if(_passiveCompilationFailure.Length>0) { ResultBox.Text="Analysis refused: "+_passiveCompilationFailure; return; }
            InvalidateRuntime("Static analysis selected");
            OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
            if(RejectGeneratorAc()) return;
            if (RejectSupplyDynamicAnalysis()) return;
            if (_measuredNet.IsEmpty || _groundNet.IsEmpty)
            {
                ResultBox.Text = "There is nothing to sweep.\n\n"
                    + "This circuit has no measurable net yet: declare a net, give it "
                    + "at least one part, and mark one net as ground.";
                ClearChart();
                return;
            }

            double fStart = ParseOr(FStartBox.Text, 100.0);
            double fStop = ParseOr(FStopBox.Text, 1e5);
            if (!(fStop > fStart))
            {
                ResultBox.Text = "The sweep needs a stop frequency above the start.";
                return;
            }

            AssemblyFailure failure=default(AssemblyFailure); string detail=null;
            List<AcPoint> sweep;
            // SweepVoltage THROWS on an unusable range rather than returning
            // null -- the guard above covers the ordering, this covers the
            // solver refusing the assembled system. VH-03: bias, assembly and
            // the 61 solves run off the UI thread; the snapshot below is taken
            // on the dispatcher first.
            try
            {
                var acElements=AcElementsWithMaterialBias();
                var excitations=AcExcitations();
                var acGraph=new CircuitGraph();
                foreach(var net in (_solverGraph??_graph).Nets) acGraph.AddNet(net.Id,net.IsGround);
                var measured=_measuredNet; var ground=_groundNet; var materialNote=_materialAcNote;
                int epoch=_runtimeEpoch;
                _passiveEffectBusy=true;
                try
                {
                    ResultBox.Text="Sweeping "+Format(fStart)+" Hz … "+Format(fStop)+" Hz…";
                    sweep = await Task.Run(()=>AcAnalysis.SweepVoltage(acElements, acGraph,
                        fStart, fStop, 61, measured, ground, out failure, out detail,excitations));
                    if(epoch!=_runtimeEpoch) return;
                }
                finally
                {
                    _passiveEffectBusy=false;
                }
                if (sweep == null || sweep.Count == 0)
                {
                    ResultBox.Text = "AC sweep produced no points.\n\n" + detail;
                    return;
                }

                AcPoint peak = AcAnalysis.Peak(sweep);
                var sb = new System.Text.StringBuilder();
                sb.Append(materialNote);
                sb.AppendLine("AC voltage sweep, v(" + measured + ") - v(" + ground + "), " + sweep.Count + " points");
                sb.Append("  peak voltage magnitude (V) = ").Append(Format(peak.Magnitude))
                  .Append(" at ").AppendFormat(CultureInfo.InvariantCulture, "{0:F1}", peak.FrequencyHz)
                  .AppendLine(" Hz");
                sb.AppendLine("  f (Hz)        |H|            phase (deg)");
                for (int i = 0; i < sweep.Count; i += Math.Max(1, sweep.Count / 12))
                    sb.AppendFormat(CultureInfo.InvariantCulture,
                        "  {0,-12:F1}  {1,-13:F6}  {2,9:F2}\n",
                        sweep[i].FrequencyHz, sweep[i].Magnitude, sweep[i].PhaseDegrees);
                ResultBox.Text = sb.ToString();
            }
            catch (Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "AC sweep refused.\n\n" + ex.Message;
            }
        }

        /// <summary>
        /// The voltage source to step and the part to observe. Both are asked
        /// of the circuit. A capacitor is preferred because a step is what a
        /// capacitor answers; a resistor is the fallback and the reason is
        /// written down rather than silently plotted.
        /// </summary>
        private bool FindSourceAndObserver(out ComponentInstanceId source,
                                           out ComponentInstanceId observed, out string why)
        {
            source = default(ComponentInstanceId);
            observed = default(ComponentInstanceId);
            why = "";

            for (int i = 0; i < _elements.Count; i++)
            {
                if (_elements[i].Kind == ElementKind.VoltageSource) { source = _elements[i].Owner; break; }
            }
            if (source.IsEmpty)
            {
                why = "This circuit has no voltage source, so there is no step to apply.";
                return false;
            }

            for (int i = 0; i < _elements.Count; i++)
            {
                if (_elements[i].Kind == ElementKind.Capacitor) { observed = _elements[i].Owner; break; }
            }
            if (observed.IsEmpty)
            {
                for (int i = 0; i < _elements.Count; i++)
                {
                    if (_elements[i].Kind == ElementKind.Resistor) { observed = _elements[i].Owner; break; }
                }
            }
            if (observed.IsEmpty)
            {
                why = "This circuit has no capacitor or resistor to observe the step across.";
                return false;
            }
            return true;
        }

        /// <summary>
        /// The circuit's dominant time constant, estimated from its parts.
        /// An estimate is honest here because it only chooses the WINDOW, and
        /// the window is reported: a wrong estimate shows a curve that is
        /// obviously too short or too flat, not a wrong number. NaN when no
        /// pair of parts suggests one.
        /// </summary>
        private double EstimateTauSeconds()
        {
            double r = double.NaN, c = double.NaN, l = double.NaN;
            for (int i = 0; i < _elements.Count; i++)
            {
                LabElement e = _elements[i];
                if (e.Primary == null) continue;
                if (e.Kind == ElementKind.Resistor) r = e.Primary.Typ;
                else if (e.Kind == ElementKind.Capacitor) c = e.Primary.Typ;
                else if (e.Kind == ElementKind.Inductor) l = e.Primary.Typ;
            }
            if (!double.IsNaN(r) && !double.IsNaN(c) && r > 0.0 && c > 0.0) return r * c;
            if (!double.IsNaN(r) && !double.IsNaN(l) && r > 0.0 && l > 0.0) return l / r;
            if (!double.IsNaN(l) && !double.IsNaN(c) && l > 0.0 && c > 0.0)
                return 2.0 * Math.PI * Math.Sqrt(l * c);
            return double.NaN;
        }

        // =================================================================
        // Charting
        // -----------------------------------------------------------------
        // These methods COMPUTE NOTHING. They take a result Core produced and
        // hand its arrays to the project's existing scope control. If a number
        // appears on this chart that is not in the result object, that is a
        // defect in this file.
        // =================================================================

        /// <summary>
        /// Bode magnitude. The X axis carries log10(f) because the chart's
        /// LogDecade tick style is exactly that convention -- putting 1e5 into
        /// a linear axis would label the first and last point and nothing
        /// between, which is a plot nobody can read a corner frequency from.
        /// </summary>
        private void PlotSweep(List<AcPoint> sweep, string title)
        {
            if (sweep == null || sweep.Count < 2) { ClearChart(); return; }

            var logF = new double[sweep.Count];
            var db = new double[sweep.Count];
            for (int i = 0; i < sweep.Count; i++)
            {
                logF[i] = Math.Log10(sweep[i].FrequencyHz);
                db[i] = 20.0 * Math.Log10(Math.Max(sweep[i].Magnitude, 1e-30));
            }

            LabChart.SetAxisStyle("frequency (log)", "|H| (dB)",
                AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            LabChart.SetAxisAutoRange(true, true);
            LabChart.SetLineVisible(0, true);
            for (int line = 1; line < Enf.OcsFFT.App.Controls.NativeScopeChart.LineCount; line++)
                LabChart.SetLineVisible(line, false);
            // Parametric XY: the X array is log10(f), not sample index. Passing
            // it as line data with a sample rate would put the points at the
            // wrong X and the curve would look plausible and be wrong.
            LabChart.SetParametricData(0, logF, db);
            ChartHint.Text = title;
            ChartHint.Visibility = Visibility.Collapsed;
        }

        /// <summary>
        /// The transient of a chosen component, against real time. Time ticks
        /// rather than samples: the user asked what the circuit does, not how
        /// many steps it took.
        /// </summary>
        private void PlotTransient(TransientResult run, ComponentInstanceId probe, string title)
        {
            if (run == null || !run.Ok || run.Time.Length < 2) { ClearChart(); return; }
            double[] volts = run.Voltage(probe);
            if (volts.Length != run.Time.Length) { ClearChart(); return; }

            LabChart.SetAxisStyle("time", "voltage (V)",
                AxisTickStyle.Time, AxisTickStyle.Plain);
            LabChart.SetAxisAutoRange(true, true);
            LabChart.SetLineVisible(0, true);
            for (int line = 1; line < Enf.OcsFFT.App.Controls.NativeScopeChart.LineCount; line++)
                LabChart.SetLineVisible(line, false);
            LabChart.SetParametricData(0, run.Time, volts);
            ChartHint.Text = title;
            ChartHint.Visibility = Visibility.Collapsed;
        }

        private void ClearChart()
        {
            for (int line = 0; line < Enf.OcsFFT.App.Controls.NativeScopeChart.LineCount; line++)
                LabChart.SetLineVisible(line, false);
            ChartHint.Text = "Nothing to plot.";
            ChartHint.Visibility = Visibility.Visible;
        }

        private void OnRunTransient(object sender, RoutedEventArgs e)
        { LabLogOperation();
            _runtimeStepSource=true;
            OnRuntimePlay(sender,e);
        }

        // =================================================================
        // Picking
        // =================================================================

        /// <summary>
        /// A click resolves to a CIRCUIT object through the scene's mesh map.
        /// The window never guesses from coordinates — that is what makes
        /// "clicking the part" mean "selecting the component".
        /// </summary>
        private void OnSceneMouseDown(object sender, MouseButtonEventArgs e)
        {
            Point p = e.GetPosition(LabViewport);
            PickedObject hit = _scene.PickAt(p, new Size(LabViewport.ActualWidth,
                                                         LabViewport.ActualHeight));
            if (!hit.Hit)
            {
                SelectionLine.Text = "Nothing there. Click a part or a pin terminal.";
                return;
            }

            ComponentInstance c = _graph.Component(hit.Component);
            string name = c == null ? hit.Component.Value : c.Reference;
            _lastPicked = hit.Component;
            _lastPin = hit.Pin;
            ShowValue(_lastPicked);
            if (hit.Pin.IsEmpty)
                SelectionLine.Text = "Selected " + name + " (" + hit.Component
                    + "). Arrow keys move it; a pin under the cursor can be wired.";
            else
                SelectionLine.Text = "Selected pin " + hit.Pin + " of " + name
                    + ". Click a net button to wire it.";
        }

        /// <summary>
        /// Moving a part is a placement change and NOTHING else. This is the
        /// definition of done's first claim, made structural: the method has no
        /// access to the graph at all, so it cannot change the circuit even by
        /// accident. The scene is rebuilt because the geometry moved; the
        /// fingerprint is unchanged because the netlist did not.
        /// </summary>
        private void MoveSelectedBy(double dx, double dy)
        {
            if (_lastPicked.IsEmpty) return;
            if(_physicalParts.TryGet(_lastPicked,out _))
            {
                try
                {
                    var moved=PhysicalRetainedMotion.NudgeWorldDirection(SnapshotBenchDocument(),_lastPicked,dx,dy);
                    AdoptPhysicalProjectAtomically(moved);
                    SelectionLine.Text="Moved retained assembly; seated terminals use exact destination holes, no distant snap.";
                }
                catch(Exception error) when(error is ArgumentException||error is InvalidOperationException) { SelectionLine.Text="Move refused; original retained. "+error.Message; }
                return;
            }
            // Use exactly the same insertion review and document publication as
            // a mouse drop. Directly mutating the placement map bypassed undo
            // and left the next physical edit facing a stale journal baseline.
            if (!_placements.TryGetValue(_lastPicked, out var place)) return;
            try
            {
                var original=SnapshotBenchDocument();
                if(ReferenceMarkerPlacement.IsMarker(original.Graph.Component(_lastPicked)))
                {
                    var move=ReferenceMarkerMotion.Nudge(original,_lastPicked,dx,dy);
                    if(!move.ChangesDocument) return;
                    AdoptPhysicalProjectAtomically(move.After(),move.Before());
                    SelectionLine.Text="Moved voltage reference to an exact free aperture; named datum net retained.";
                }
                else if(original.BreadboardSeats.ContainsOwner(_lastPicked))
                {
                    var move=NativeKeyboardMotion.Prepare(original,_lastPicked,dx,dy);
                    if(!move.ChangesDocument) return;
                    AdoptPhysicalProjectAtomically(move.Candidate(),move.Original());
                    SelectionLine.Text=move.Describe();
                }
                else
                {
                    place=WorkbenchLatticeStep.NativeProposal(original,_lastPicked,dx,dy);
                    CommitComponentDrop(_lastPicked,place);
                }
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                SelectionLine.Text="Native nudge refused; original retained. "+error.Message;
            }
        }

        /// <summary>
        /// Draws a wire: moves the selected pin onto a named net through the
        /// editor, then re-proves the invariant. A wiring change DOES change
        /// the answer, and the result box says what changed rather than
        /// leaving the user to guess.
        /// </summary>
        private void WireSelectedPin(string netName)
        {
            if (_lastPin.IsEmpty)
            {
                SelectionLine.Text = "Select a pin terminal first, then the net to wire it to.";
                return;
            }
            if (_editor == null) return;

            NetId existingNet = _graph.NetOf(_lastPin);
            NetId targetNet = new NetId(netName);
            if ((_breadboardSeats.Contains(_lastPin) || IsBreadboardNet(existingNet))
                && !existingNet.Equals(targetNet))
            {
                SelectionLine.Text = "This terminal is seated in a physical breadboard contact. "
                    + "Disconnect it before changing its logical net.";
                return;
            }

            string before = _editor.ConnectivityFingerprint(ElementsWithProbe());
            EditResult wire = _editor.Rewire(_lastPin, targetNet);
            if (wire.Ok) RefreshAfterConnectivityEdit();
            string after = _editor.ConnectivityFingerprint(ElementsWithProbe());

            ResultBox.Text = (wire.Ok ? "Wire accepted.\n" : "Wire refused.\n")
                + wire + "\n\n"
                + "The circuit is " + (before == after ? "unchanged" : "CHANGED")
                + ", and the netlist now reads:\n"
                + NetlistText() + "\n"
                + (_editor.IsClean() ? "No graph errors." : "GRAPH ERRORS:\n" + ProblemsText());
        }

        private string NetlistText()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < _graph.Nets.Count; i++)
            {
                Net net = _graph.Nets[i];
                sb.Append(net.Id).Append(net.IsGround ? " (ground)" : "").Append(": ");
                PinId[] pins = _graph.PinsOn(net.Id);
                for (int p = 0; p < pins.Length; p++)
                {
                    if (p > 0) sb.Append(", ");
                    sb.Append(pins[p]);
                }
                if (pins.Length == 0) sb.Append("(empty)");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        private string ProblemsText()
        {
            var errors = _editor == null ? new List<GraphProblem>() : _editor.Errors();
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < errors.Count; i++)
                sb.Append("- ").Append(errors[i].Detail)
                  .Append(" ").AppendLine(errors[i].Remedy);
            return sb.ToString();
        }

        // =================================================================
        // Camera and probe mode
        // =================================================================

        private void OnSceneKeyDown(object sender, KeyEventArgs e)
        {
            const double step = 2.54e-3;   // one breadboard pitch per press
            switch (e.Key)
            {
                case Key.Left:  MoveSelectedBy(-step, 0); e.Handled = true; break;
                case Key.Right: MoveSelectedBy(step, 0); e.Handled = true; break;
                case Key.Up:    MoveSelectedBy(0, step); e.Handled = true; break;
                case Key.Down:  MoveSelectedBy(0, -step); e.Handled = true; break;
            }
        }

        /// <summary>
        /// Saves the document -- circuit AND board. The placement map is the
        /// half that used to be missing: the netlist round-tripped and the
        /// layout did not, so a saved board came back stacked at the origin.
        /// </summary>
        // H-10: serialization and the durable write run on a worker, not
        // the UI thread. The deep snapshot is taken on the dispatcher BEFORE
        // the await — project.Graph is a live reference — so the file
        // describes exactly the document on screen when Save was confirmed;
        // edits made while the write is in flight are simply not in it.
        private bool _saveInFlight;

        private async void OnSave(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_saveInFlight)
            {
                StatusLine.Text = "A save is already in progress.";
                return;
            }
            var project = new LabProject
            {
                Title = _documentTitle,
                AppVersion = System.Reflection.Assembly.GetExecutingAssembly()
                    .GetName().Version == null ? "" :
                    System.Reflection.Assembly.GetExecutingAssembly()
                    .GetName().Version.ToString(),
                Graph = _graph,
                PhysicalParts=_physicalParts.Clone(),
                PhysicalSettings=_physicalSettings.Prune(_graph),
                ProbeLoading = _probeMode.ToString(),
                AmbientCelsius = _ambientCelsius,
                State = null,
                BreadboardSeats = _breadboardSeats.Clone(),
                Breadboards = _breadboards.Clone(),
                DcSupply = _dcSupply.Clone(),
                Generator = _generator.Clone(),
                Scope = _scope.Clone(),
                InstrumentLayout = _scene.InstrumentLayout.Clone(),
                WireRoutes = _wireRoutes.Clone(),
                AutomaticCableMode=_scene.AutomaticCableMode
            };
            foreach (KeyValuePair<ComponentInstanceId, Placement> pair in _placements)
                project.Placements.Set(pair.Key, pair.Value);
            foreach (ComponentInstanceId id in _values.Ids)
            {
                PartValue value;
                if (_values.TryGet(id, out value)) project.Values.Set(id, value);
            }

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Circuit Lab 3D project (*.ocslab)|*.ocslab|JSON (*.json)|*.json",
                DefaultExt = ".ocslab",
                FileName = "circuit"
            };
            if (dialog.ShowDialog(this) != true) return;
            _saveInFlight = true;

            try
            {
                var graphProblems = project.Validate();
                var graphErrors = new System.Text.StringBuilder();
                for (int i = 0; i < graphProblems.Count; i++)
                {
                    if (string.Equals(graphProblems[i].Severity, "error", StringComparison.Ordinal))
                        graphErrors.AppendLine(graphProblems[i].ToString());
                }
                if (graphErrors.Length > 0)
                {
                    StatusLine.Text = "Save refused: the circuit graph is inconsistent.";
                    ResultBox.Text = "The project was not written. Correct these graph errors first:\n\n"
                        + graphErrors.ToString();
                    return;
                }

                // The snapshot replaces the live references (Graph is
                // shared with the window) before anything leaves the UI
                // thread; StatusLine then reports what was actually written.
                var snapshot = project.Clone();
                string path = dialog.FileName;
                int components = snapshot.Graph.ComponentCount;
                int placements = snapshot.Placements.Count;
                await Task.Run(() => SaveProjectAtomically(path, snapshot.ToJson()));
                StatusLine.Text = "Saved " + components + " parts and "
                    + placements + " placements to " + path;
            }
            catch (System.IO.IOException ex)
            {
                LabLogException(ex);
                ResultBox.Text = "The project could not be written.\n\n" + ex.Message;
            }
            catch (UnauthorizedAccessException ex)
            {
                LabLogException(ex);
                ResultBox.Text = "The project could not be written.\n\n" + ex.Message;
            }
            finally { _saveInFlight = false; }
        }

        /// <summary>
        /// Writes a complete project beside its destination and only then
        /// replaces the destination. A failed/interrupted write therefore
        /// leaves an existing project file intact.
        /// </summary>
        private static void SaveProjectAtomically(string destinationPath, string content)
        {
            if (string.IsNullOrWhiteSpace(destinationPath))
                throw new ArgumentException("A destination path is required.", nameof(destinationPath));
            if (content == null)
                throw new ArgumentNullException(nameof(content));

            string fullPath = System.IO.Path.GetFullPath(destinationPath);
            string directory = System.IO.Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(directory))
                directory = Environment.CurrentDirectory;

            string temporaryPath = System.IO.Path.Combine(directory,
                "." + System.IO.Path.GetFileName(fullPath) + "."
                + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new System.IO.FileStream(temporaryPath,
                    System.IO.FileMode.CreateNew, System.IO.FileAccess.Write,
                    System.IO.FileShare.None, 81920, System.IO.FileOptions.WriteThrough))
                using (var writer = new System.IO.StreamWriter(stream,
                    new System.Text.UTF8Encoding(false)))
                {
                    writer.Write(content);
                    writer.Flush();
                    stream.Flush(true);
                }

                // Both paths are in the same directory/volume. The overwrite
                // operation happens only after the temporary file is complete.
                System.IO.File.Move(temporaryPath, fullPath, true);
            }
            finally
            {
                // Cleanup must never mask the original write/replace exception.
                try
                {
                    if (System.IO.File.Exists(temporaryPath))
                        System.IO.File.Delete(temporaryPath);
                }
                catch (System.IO.IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // H-10: reading and parsing the file run on a worker; AdoptProject
        // stays on the dispatcher because it rebuilds the window's scene.
        private bool _loadInFlight;

        private async void OnOpen(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_loadInFlight)
            {
                StatusLine.Text = "A project load is already in progress.";
                return;
            }
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Circuit Lab 3D project (*.ocslab)|*.ocslab|JSON (*.json)|*.json"
            };
            if (dialog.ShowDialog(this) != true) return;
            _loadInFlight = true;

            try
            {
                string text;
                try
                {
                    text = await Task.Run(() => System.IO.File.ReadAllText(dialog.FileName));
                }
                catch (System.IO.IOException ex)
                {
                    LabLogException(ex);
                    ResultBox.Text = "The project could not be read.\n\n" + ex.Message;
                    return;
                }

                ProjectLoadResult loaded = await Task.Run(() => LabProject.FromJson(text));
                if (!loaded.Ok)
                {
                    // The outcome is REPORTED, not thrown: a corrupt file is an
                    // expected situation, and the reader's own words are better
                    // than "load failed".
                    ResultBox.Text = "The project could not be opened (" + loaded.Outcome + ").\n\n"
                        + loaded.Detail;
                    return;
                }

                AdoptProject(loaded.Project);
            }
            finally { _loadInFlight = false; }
        }

        /// <summary>Replace the window's circuit and board with a loaded one.</summary>
        private void AdoptProject(LabProject project)
        {
            AdoptProject(project,false);
        }
        private void AdoptProject(LabProject project,bool preserveGraphExactly,bool preserveLocalHistory=false)
        {
            _documentTitle=project.Title??"";
            _starterOrigin=null;
            _lastPicked=default(ComponentInstanceId); _lastPin=default(PinId);
            _workbenchConnectingPin=default(PinId); CancelBoardDrag(); _wireBendEditMode=false;
            InlineWireEditor.Visibility=Visibility.Collapsed; CompactWireSelection.Visibility=Visibility.Collapsed;
            SelectionLine.Text="No selection · workspace replaced; select a part, jumper or instrument on this bench.";
            ClearChart();
            if(!preserveLocalHistory)
            {
                ResetAuthoredBendHistory();
                ResetJumperGeometryHistory();
            }
            else
            {
                // Pending checks reference the old scene version. History records
                // retain their own replay guards, but prepared edits are never reused.
                InvalidateAuthoredBendPreparation();
                InvalidateJumperGeometryPreparation();
                InvalidateJumperBatchPreparation();
                CancelJumperRetarget();
                CancelJumperBendDrag(false);
                _jumperHandleWire=null;
                _cableShapeCancellation?.Cancel();
            }
            FinishInstrumentMove(true); _selectedBenchInstrument=null;
            CancelWireToolPath();
            _selectedJumperId = null;
            _workbenchGesture = WorkbenchGesture.None;
            if (LabViewport.IsMouseCaptured) LabViewport.ReleaseMouseCapture();
            _graph = project.Graph;
            _breadboardSeats = project.BreadboardSeats == null
                ? new BreadboardSeatMap() : project.BreadboardSeats.Clone();
            _breadboards = project.Breadboards == null
                ? BreadboardWorkspace.CreateDefault(project.BreadboardProfile)
                : project.Breadboards.Clone();
            _supplyTipChannel=0; _generatorTipChannel=0; _scopeTipChannel=0;
            InstrumentAttachBanner.Visibility=Visibility.Collapsed;
            _scene.InstrumentLayout=(project.InstrumentLayout??new BenchInstrumentLayout()).Clone();
            _scope=project.Scope==null?new BenchOscilloscope():project.Scope.Clone(); _scene.Scope=_scope; ShowScopeSettings();
            _generator=project.Generator==null?new SignalGenerator():project.Generator.Clone();
            _scene.Generator=_generator; ShowGeneratorChannel();
            _dcSupply = project.DcSupply == null ? new DcPowerSupply() : project.DcSupply.Clone();
            _scene.DcSupply = _dcSupply;
            ShowSupplyChannel();
            _wireRoutes = project.WireRoutes == null
                ? new WireRouteMap() : project.WireRoutes.Clone();
            RestoreAutomaticCableMode(project.AutomaticCableMode);
            RefreshWireRouteChoices(default(WireRouteId));
            _activeBoardId = _breadboards.Contains(BreadboardWorkspace.MainBoardId)
                ? BreadboardWorkspace.MainBoardId
                : _breadboards.Boards.Count > 0
                    ? _breadboards.Boards[0].Id : BreadboardWorkspace.MainBoardId;
            _breadboardProfile = _breadboards.MainBoardProfile
                ?? BreadboardElectricalProfile.CreateGenericEstimate();
            RefreshBreadboardChoices(_activeBoardId);
            UpdateBreadboardProfileFields();
            _ambientCelsius = project.AmbientCelsius;
            if (AmbientTemperatureBox != null)
                AmbientTemperatureBox.Text = Format(_ambientCelsius);
            if(RuntimeAmbientBox!=null) RuntimeAmbientBox.Text=Format(_ambientCelsius);
            _editor = new LabEditor(_graph);
            _placements = new Dictionary<ComponentInstanceId, Placement>();

            // The DOCUMENT's values, not the fixture's. This is the line that
            // makes "reopen the board" mean the board and not a lookalike.
            _values = project.Values ?? new ValueMap();
            _physicalParts=(project.PhysicalParts??new ProjectPhysicalPartMap()).Clone();
            _physicalSettings=project.PhysicalSettings??new ProjectPhysicalSettings();
            _scene.PhysicalParts=_physicalParts;
            _scene.PhysicalPublication=null;
            ShowValue(default(ComponentInstanceId));
            RestoreLegacyProbeMode(project.ProbeLoading??"Realistic");
            // Transactional publication, undo and redo must reproduce the
            // exact proposed document. Seeding defaults here would silently
            // add ValueMap entries after the publication plan was frozen,
            // making authoritative readback differ and forcing a rollback.
            // Ordinary project opening may still hydrate legacy missing values.
            if(!preserveGraphExactly) SeedMissingValues();
            RebuildElements();

            // Measurement follows the LOADED circuit, not the fixture's names.
            // And the PROBE is rebuilt against the new nets, because a probe
            // is a Model holding a Tip: leaving the old one in place is a
            // measurement aimed at the previous project's net.
            ResolveMeasurementNets();
            _probe = null;
            if (!_measuredNet.IsEmpty && !_groundNet.IsEmpty)
            {
                BuildProbe();
                // The loaded document may not contain a probe part at all, so
                // it is registered only when its id is free -- re-adding an
                // existing component throws, and a document could legitimately
                // have been saved from this very window with one in it.
                if (!preserveGraphExactly&&_physicalParts.Count==0&&_probe!=null&&_graph.Component(ProbeOwner) == null)
                {
                    _placements[ProbeOwner] = new Placement(0.030, 0.020, 0.003, Math.PI / 2);
                    RegisterProbeComponent();
                }
            }

            List<ComponentInstanceId> unplaced, ghosts;
            project.Placements.Audit(_graph, out unplaced, out ghosts);
            foreach (ComponentInstanceId id in project.Placements.Ids)
            {
                Placement place;
                if (project.Placements.TryGet(id, out place)) _placements[id] = place;
            }

            // A part with no saved position is put on the board at the origin
            // ONLY so the scene can draw it; the status line says how many
            // were invented, because a silently placed part is a layout the
            // user never chose.
            for (int i = 0; i < unplaced.Count; i++)
            {
                if (!_placements.ContainsKey(unplaced[i]))
                    _placements[unplaced[i]] = new Placement(0.0, 0.0, 0.0, 0.0);
            }

            try
            {
                _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
                // In-place publication (including undo, redo and rollback) must
                // not behave like opening a different workspace. Rebuild owns
                // models, not the user's pan, orbit or zoom. Explicit Fit and
                // ordinary project opening still establish a fresh overview.
                if(!preserveLocalHistory)
                    _scene.FitWorkbench(_breadboards, _placements);
                SceneNote.Text = _scene.PickableCount + " pickable objects · "
                    + _breadboards.Count + " board(s)";
            }
            catch (InvalidOperationException ex)
            {
                LabLogException(ex);
                StatusLine.Text = ex.Message;
                // Physical publication callers must see rendering failure so that
                // they can restore the previous authoritative document.
                if(preserveGraphExactly) throw;
                return;
            }

            int legacyIdealBreadboardNets = 0;
            for (int i = 0; i < _graph.Nets.Count; i++)
            {
                Net net = _graph.Nets[i];
                if (net.Id.Value.StartsWith("bb.", StringComparison.Ordinal)
                    && net.Pins.Count > 0)
                    legacyIdealBreadboardNets++;
            }

            StatusLine.Text = "Opened " + _graph.ComponentCount + " parts"
                + (unplaced.Count > 0 ? "; " + unplaced.Count + " had no saved position" : "")
                + (ghosts.Count > 0 ? "; " + ghosts.Count + " placement(s) named parts that are gone" : "")
                + (legacyIdealBreadboardNets > 0
                    ? "; WARNING: " + legacyIdealBreadboardNets
                        + " legacy breadboard net(s) remain ideal until rewired"
                    : "")
                + ".";
            if (legacyIdealBreadboardNets > 0)
            {
                ResultBox.Text = "LEGACY BREADBOARD CONNECTIONS\n"
                    + "This project contains " + legacyIdealBreadboardNets
                    + " old bb.* net(s). Their exact hole positions were not saved, "
                    + "so the old ideal connections are preserved and are NOT "
                    + "being represented as contact/copper resistance. Disconnect "
                    + "and re-seat those terminals to use the v4 physical model.\n";
            }

            if(!preserveGraphExactly)
            {
                _physicalDocumentRecoveryRequired=false;
                _physicalPublicationJournal=null;
                _lastPhysicalDocumentReceipt=null;
            }
            RefreshGraphLine();
            RefreshNetChoices();
        }

        private void RefreshGraphLine()
        {
            int logicalNets = 0;
            int physicalCopperNodes = 0;
            for (int i = 0; i < _graph.Nets.Count; i++)
            {
                if (_graph.Nets[i].Id.Value.StartsWith("$pbb.copper.", StringComparison.Ordinal))
                    physicalCopperNodes++;
                else
                    logicalNets++;
            }

            GraphLine.Text = logicalNets + " logical nets"
                + (physicalCopperNodes > 0
                    ? " + " + physicalCopperNodes + " physical copper nodes"
                    : "")
                + ", " + _graph.ComponentCount + " components, "
                + _graph.PinConnectionCount + " pin connections";
        }

        /// <summary>
        /// Rebuilds the element list from the graph AND the values. This used
        /// to write 1 kΩ and 100 nF into the source, so a loaded board
        /// simulated correctly for a circuit nobody built. The numbers now
        /// come from the document, and anything that had to fall back is
        /// said out loud rather than substituted in silence.
        /// </summary>
        private List<PassiveTerminalBinding> _passiveTerminalBindings=new List<PassiveTerminalBinding>();
        private List<NonlinearStorageBinding> _storageBindings=new List<NonlinearStorageBinding>();
        private List<ResistorThermalBinding> _resistorThermalBindings=new List<ResistorThermalBinding>();
        private CircuitGraph _solverGraph;
        private List<LabElement> _unexpandedElements=new List<LabElement>();
        private string _passiveCompilationFailure="";

        private void RebuildElements()
        {
            LabLog(LabLogLevel.Info,"compile.begin","nets="+_graph.Nets.Count+" components="+_graph.Components.Count+" seats="+_breadboardSeats.Count+" ambientC="+_ambientCelsius);
            InvalidateRuntime("Circuit/settings changed");
            _magneticPriorPublication=null; _magneticCurrentPublication=null;
            _scope.Invalidate();
            if(ScopeStatusText!=null) RenderScopeFrame();
            _scene.Scope=_scope;
            _scene.PartValues=_values;
            _scene.PhysicalParts=_physicalParts;
            _scene.PhysicalPublication=null;
            _dcSupply.InvalidateReadbacks();
            if(SupplyReadback!=null) RefreshSupplyReadback();
            _scene.DcSupply = _dcSupply;
            BuildReport report=new BuildReport();
            _elements=new List<LabElement>();
            _diodes=new List<DiodeElement>();

            _lastOperatingPointReferenceReport=null;
            var physicalReport=new BreadboardPhysicalNetworkReport();
            _passiveCompilationFailure=""; _resistorThermalBindings.Clear(); _storageBindings.Clear(); _passiveTerminalBindings.Clear();
            try
            {
                _elements=CircuitBuilder.Build(_graph,_values,out report,273.15+_ambientCelsius);
                _diodes=report.Diodes;
                // BreadboardPhysicalNetworkBuilder deliberately adds private
                // $pbb.copper.* nodes to the graph it compiles. Those are solver
                // topology, not user-authored document nets; never let a compile
                // mutate the authoritative _graph that publication serializes.
                CircuitGraph compiledGraph=_graph.Clone();
                var physicalElements = BreadboardPhysicalNetworkBuilder.Build(
                    compiledGraph, _breadboardSeats, _breadboards, out physicalReport, _dcSupply, _generator, _scope,_ambientCelsius);
                _elements.AddRange(physicalElements);
                string referenceDescription;
                var referencedGraph=BenchReference.Prepare(compiledGraph,_dcSupply,_generator,out referenceDescription);
                LabLog(LabLogLevel.Info,"compile.reference",referenceDescription);
                GeneratorNetwork.AddElements(referencedGraph,_elements,_generator);
                BenchScopeNetwork.AddElements(referencedGraph,_elements,_scope);
                _unexpandedElements=new List<LabElement>(_elements);
                var passiveNetwork=PassiveNetwork.Compile(referencedGraph,_elements,_values,_ambientCelsius);
                _solverGraph=passiveNetwork.Graph; _elements=passiveNetwork.Elements; _resistorThermalBindings=passiveNetwork.ThermalBindings; _storageBindings=passiveNetwork.StorageBindings; _passiveTerminalBindings=passiveNetwork.TerminalBindings;
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                _passiveCompilationFailure=ex.Message; _solverGraph=null; _elements.Clear(); _unexpandedElements.Clear();
                _diodes.Clear(); _resistorThermalBindings.Clear(); _storageBindings.Clear(); _passiveTerminalBindings.Clear();
                ResultBox.Text="Network model compilation refused: "+ex.Message;
            }
            ResolveMeasurementNets();
            BuildProbe();
            _scene.Generator=_generator;
            LabLog(_passiveCompilationFailure.Length>0?LabLogLevel.Warning:LabLogLevel.Info,"compile.end",
                "reference="+_groundNet+" elements="+_elements.Count+" diodes="+_diodes.Count+" rejectedSeats="+physicalReport.RejectedSeats+" failure="+_passiveCompilationFailure);

            if (physicalReport.SeatedPins > 0 || physicalReport.RejectedSeats > 0 || physicalReport.JumperCount > 0)
            {
                if (ResultBox.Text.Length > 0) ResultBox.Text += "\n";
                ResultBox.Text += "Breadboard physical network: "
                    + physicalReport.Summary();
                if (physicalReport.RejectedSeats > 0)
                    ResultBox.Text += "; rejected " + physicalReport.RejectedSeats
                        + " invalid seat(s)";
                ResultBox.Text += "\n";
            }

            if (report.UsedDefaults || report.Skipped.Count > 0)
            {
                // Appended, not replacing: an analysis result is still on
                // screen and the note explains it rather than erasing it.
                if (ResultBox.Text.Length > 0) ResultBox.Text += "\n";
                ResultBox.Text += "Note: " + report.Summary() + "\n";
            }

            // Physical copper nodes are generated from the saved seat map.
            // Keep the summary synchronized when a new profile creates or
            // removes those nodes, even without a separate topology edit.
            RefreshGraphLine();
        }

        /// <summary>Seeds the value map from the part library for every part
        /// that has none, so a fresh fixture behaves like a freshly placed
        /// board rather than one full of fallbacks.</summary>
        private void SeedMissingValues()
        {
            for (int i = 0; i < _graph.Components.Count; i++)
            {
                ComponentInstance part = _graph.Components[i];
                PartValue existing;
                if (_values.TryGet(part.Id, out existing)) continue;
                PartValue fresh = PartLibrary.DefaultValueOrNull(part.Definition);
                if (fresh != null) _values.Set(part.Id, fresh);
            }
        }

        // =================================================================
        // The palette, and the value editor
        // =================================================================

        private void RefreshPalette(string filter = null)
        {
            if (PaletteCombo == null) return;
            string keep = (PaletteCombo.SelectedItem as PartTemplate)?.Definition.Value;
            string query = (filter ?? "").Trim();
            PaletteCombo.Items.Clear();
            int select = -1;

            for (int i = 0; i < PartLibrary.All.Length; i++)
            {
                PartTemplate template = PartLibrary.All[i];
                if(template.IsSource) continue;
                string family=(PaletteFamilyCombo?.SelectedItem as ComboBoxItem)?.Content as string;
                if(!string.IsNullOrEmpty(family)&&family!="All quick discrete parts"&&template.LibraryFamily!=family) continue;
                string searchable=template.Label+" "+template.TechnologyName+" "+template.Footprint.PackageId
                    +" "+template.Definition.Value+" "+template.LibraryFamily+" "+template.LibrarySubgroup;
                bool matches=true;
                foreach(string token in query.Split((char[])null,StringSplitOptions.RemoveEmptyEntries))
                    if(searchable.IndexOf(token,StringComparison.OrdinalIgnoreCase)<0) { matches=false; break; }
                if (!matches) continue;
                PaletteCombo.Items.Add(template);
                if (string.Equals(template.Definition.Value, keep, StringComparison.Ordinal))
                    select = PaletteCombo.Items.Count - 1;
            }

            if (select < 0 && PaletteCombo.Items.Count > 0) select = 0;
            PaletteCombo.SelectedIndex = select;
            if (PaletteCountLine != null)
                PaletteCountLine.Text = PaletteCombo.Items.Count
                    + " matching quick-discrete models · use the complete library for amplifiers, ICs, connectors, sensors and retained constructions";
            if (PlacePartButton != null)
                PlacePartButton.IsEnabled = PaletteCombo.SelectedItem != null;
        }

        private void OnPaletteFamilyChanged(object sender, SelectionChangedEventArgs e)
        {
            RefreshPalette(PaletteSearchBox?.Text);
        }

        // H-11: the palette used to rebuild on EVERY keystroke — each refresh
        // walks the whole part library and rebuilds the searchable string of
        // every template. Debounce so a typed query rebuilds once when the
        // typist pauses; the family combo (a single deliberate click) still
        // refreshes immediately through OnPaletteFamilyChanged.
        private DispatcherTimer _paletteSearchDebounce;

        private void OnPaletteSearchChanged(object sender, TextChangedEventArgs e)
        {
            if (_paletteSearchDebounce == null)
            {
                _paletteSearchDebounce = new DispatcherTimer(DispatcherPriority.Background)
                { Interval = TimeSpan.FromMilliseconds(250) };
                _paletteSearchDebounce.Tick += OnPaletteSearchDebounceTick;
            }
            _paletteSearchDebounce.Stop();
            _paletteSearchDebounce.Start();
        }

        private void OnPaletteSearchDebounceTick(object sender, EventArgs e)
        {
            _paletteSearchDebounce.Stop();
            RefreshPalette(PaletteSearchBox == null ? null : PaletteSearchBox.Text);
        }

        /// <summary>
        /// Places a part from the library. Three things must happen together
        /// or the board and the circuit disagree: the component and its pins
        /// go into the graph, its VALUE goes into the value map, and its
        /// PLACEMENT goes into the board. Doing two of the three is how a part
        /// appears that cannot be solved, or solves but cannot be seen.
        /// </summary>
        private void OnPlacePart(object sender, RoutedEventArgs e)
        { LabLogOperation();
            PartTemplate template = PaletteCombo == null
                ? null : PaletteCombo.SelectedItem as PartTemplate;
            if (template == null) return;

            ConfigureAndPlaceTemplate(template, null);
        }

        private void OnBrowseSupportedLibrary(object sender, RoutedEventArgs e)
        {
            OpenSimpleAnalogLibrary();
        }

        private void OpenAdvancedLibrary()
        {
            var browser = new SupportedLibraryWindow(_discreteSourceShelf,
                PaletteCombo?.SelectedItem as PartTemplate) { Owner = this };
            if (browser.ShowDialog() != true || browser.SelectedTemplate == null) return;
            ConfigureAndPlaceTemplate(browser.SelectedTemplate, browser.SelectedSourceDefinition, true);
        }

        private void OnExploreDiscreteTechnology(object sender, RoutedEventArgs e)
        {
            LabLogOperation();
            var template = PaletteCombo?.SelectedItem as PartTemplate;
            if (template == null || template.IsSource)
            {
                ResultBox.Text = "Select a supported non-source model first. The explorer does not substitute a family automatically.";
                return;
            }
            var picker = new DiscretePartPickerWindow(template, _discreteSourceShelf) { Owner = this };
            picker.SetResourceReference(FrameworkElement.StyleProperty, "WindowStyle");
            if (picker.ShowDialog() == true && picker.SelectedTemplate != null)
                ConfigureAndPlaceTemplate(picker.SelectedTemplate, picker.SelectedSourceDefinition, true);
        }

        private void ConfigureAndPlaceTemplate(PartTemplate template,
            Enf.OcsFFT.Core.Lab.Parts.DiscreteSourceDefinition sourceDefinition, bool editBeforePlacement = false)
        {
            if (template == null) return;
            PartValue configured=sourceDefinition==null?template.NewValue():sourceDefinition.CreateValue();
            if(editBeforePlacement)
            {
                if(RgbLedModel.IsDefinition(template.Definition.Value)&&sourceDefinition==null)
                {
                    var rgbEditor=new RgbLedEditorWindow(template) {Owner=this};
                    rgbEditor.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                    if(rgbEditor.ShowDialog()!=true||rgbEditor.ConfiguredValue==null) return;
                    configured=rgbEditor.ConfiguredValue;
                }
                else if(template.Definition.Value=="diode.pin.carrier.educational"&&sourceDefinition==null)
                {
                    var pinEditor=new PinCarrierEditorWindow(template.NewValue()) {Owner=this};
                    pinEditor.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                    if(pinEditor.ShowDialog()!=true||pinEditor.ConfiguredValue==null) return;
                    configured=pinEditor.ConfiguredValue;
                }
                else if(template.Definition.Value==PhotodiodeIlluminationModel.Definition&&sourceDefinition==null)
                {
                    var photoEditor=new PhotodiodeEditorWindow(template,template.NewValue()) {Owner=this};
                    photoEditor.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                    if(photoEditor.ShowDialog()!=true||photoEditor.ConfiguredValue==null) return;
                    configured=photoEditor.ConfiguredValue;
                }
                else if(template.IsDiode&&sourceDefinition==null)
                {
                    var diodeEditor=new DiscreteDiodeEditorWindow(template) {Owner=this};
                    diodeEditor.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                    if(diodeEditor.ShowDialog()!=true||diodeEditor.ConfiguredValue==null) return;
                    configured=diodeEditor.ConfiguredValue;
                }
                if(sourceDefinition==null&&!template.IsSource&&!template.IsDiode&&template.Definition.Value!="resistor.jumper.ideal")
                {
                    configured=ConfigurePassive(ref template,configured);
                    if(configured==null) return;
                }
            }
            string reference = _editor.NextReference(template.ReferencePrefix);
            var id = new ComponentInstanceId(reference.ToLowerInvariant());

            try
            {
                RequirePhysicalPublicationIdle();
                var original=SnapshotBenchDocument();
                var staged=WorkbenchNativePlacement.Prepare(original,template,configured,
                    _activeBoardId,id,reference);
                if(!staged.Ready)
                {
                    string reason=staged.SearchReport==null
                        ?staged.Result.ToString()
                        :staged.SearchReport.Describe();
                    if(!string.IsNullOrWhiteSpace(staged.LastBodyRefusal))
                        reason+="\nLast body-clearance refusal: "+staged.LastBodyRefusal;
                    if(staged.SearchBudgetExhausted)
                        reason+="\nThe bounded placement/clearance review budget was exhausted; this does not prove that the board has no possible fit.";
                    StatusLine.Text="Not placed: "+template.TechnologyName+" — "+(staged.SearchReport?.Outcome.ToString()??"placement refused");
                    ResultBox.Text="The selected component was not added. The existing document is unchanged.\n\n"+reason;
                    return;
                }
                AdoptPhysicalProjectAtomically(staged.Candidate(),original);
                if(staged.BodyCoverage==NativeBodyCoverage.Unresolved)
                    ResultBox.Text="Part inserted using its existing footprint/actual-hole checks. Complete mixed-body reserve is unresolved: "+staged.BodyNotice;
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                ResultBox.Text="Part addition refused; previous document retained. "+error.Message;
                return;
            }

            ResolveMeasurementNets();
            RefreshNetChoices();
            _lastPicked = id;
            _lastPin = default(PinId);
            ShowValue(id);

            StatusLine.Text = "Placed " + reference + " (" + (sourceDefinition==null?template.Label:sourceDefinition.Manufacturer+" / "+sourceDefinition.PartNumber+" [source asserted]") + ") at "
                + (_placements[id].X * 1000.0).ToString("F1", CultureInfo.InvariantCulture)
                + " mm. Package leads are physically seated. Wire free holes to connect its strips. Parameters remain editable after placement.";
            _scene.ShowInsertionFeedback(id);
            RefreshGraphLine();
        }

        private bool IsPlacementOccupied(Placement candidate, PartFootprint footprint)
        {
            return IsPlacementOccupied(candidate, footprint, default(ComponentInstanceId));
        }

        private bool IsPlacementOccupied(Placement candidate, PartFootprint footprint,
            ComponentInstanceId ignoredComponent)
        {
            BreadboardInstance board;
            if(_breadboards==null||!_breadboards.TryGet(_activeBoardId,out board)) return true;
            return BreadboardInsertion.PlacementOccupied(board,candidate,footprint,_graph,_placements,ignoredComponent,_values);
        }

        /// <summary>Shows the selected part's value in the editor, with the
        /// tier the model can actually claim.</summary>
        private void ShowValue(ComponentInstanceId id)
        {
            RefreshElectricalSelectionReadout();
            if (ValuePartLine == null) return;
            ComponentInstance part = _graph == null ? null : _graph.Component(id);
            if (part == null)
            {
                DiodeParametersPanel.Visibility = Visibility.Collapsed;
                ValuePartLine.Text = "Nothing selected.";
                ValueBox.Text = "";
                ValueBox.IsEnabled = false;
                ValueTierLine.Text = "";
                return;
            }

            if(_physicalParts.TryGet(id,out var physical))
            {
                DiodeParametersPanel.Visibility=Visibility.Collapsed;
                ValuePartLine.Text=part.Reference+" ("+part.Id+") — "+physical.Family;
                ValueBox.Text="";
                ValueBox.IsEnabled=false;
                ValueTierLine.Text="Retained independent physical law/package. Use Edit selected main physical part; no legacy primary/source placeholder exists.";
                return;
            }
            PartValue value;
            if (!_values.TryGet(id, out value))
            {
                ValuePartLine.Text = part.Reference + " (" + part.Id + ") has no value.";
                ValueBox.IsEnabled = false;
                return;
            }

            PartTemplate template = PartLibrary.Resolve(part,_values);
            bool isDiode = template != null && template.IsDiode;
            DiodeParametersPanel.Visibility = isDiode ? Visibility.Visible : Visibility.Collapsed;
            if (isDiode)
            {
                DiodeEmissionBox.Text = value.Source == null ? "" : FormatValue(value.Source.Typ);
                DiodeSeriesResistanceBox.Text = value.SeriesResistance == null
                    ? "" : FormatValue(value.SeriesResistance.Typ);
                DiodeModelNote.Text = value.Junction!=null?value.Junction.Describe():"Shockley level-1 · Is, n and Rs are modelled; "
                    + "reverse breakdown, junction charge and recovery are not included.";
            }

            ParameterSpec spec = isDiode ? value.Primary : (value.Source ?? value.Primary);
            ValuePartLine.Text = part.Reference + " (" + part.Id + ") — "
                + (value.SourceDefinition==null?"":value.SourceDefinition.Manufacturer+" / "+value.SourceDefinition.PartNumber+" [source asserted"+(value.SourceDefinition.HasOriginalElectricalValues(value)?"] ":"; ELECTRICALLY MODIFIED] "))
                + (spec == null ? "no parameter" : spec.Name);
            if (spec == null) { ValueBox.IsEnabled = false; return; }

            ValueSymbol.Text = value.Junction?.Rgb!=null?"Red "+spec.Name:spec.Name;
            ValueUnit.Text = spec.Unit;
            ValueBox.IsEnabled = value.Passive?.Tuning==null;
            // Typ, not the midpoint of min/max: the typ is the number the
            // model uses and the one a user set. Showing anything else would
            // put a value in the box that the solver is not using.
            ValueBox.Text = FormatValue(spec.Typ);

            QualityTier? tier = value.Tier();
            ValueTierLine.Text =
                (tier.HasValue ? "Tier: " + QualityTierRules.Describe(tier.Value)
                               : "Tier: none — no parameter of this part is attributed")
                + (spec.Provenance != null && spec.Provenance.UncertaintyPct.HasValue
                    ? "  (±" + spec.Provenance.UncertaintyPct.Value
                        .ToString("G3", CultureInfo.InvariantCulture) + " %)"
                    : "");
            if(value.Potentiometer!=null||value.Magnetic?.Transformer!=null)
            {
                ValueTierLine.Text="Retained multi-terminal construction owns this value. Use Configure selected passive model; changing a two-terminal nominal label cannot replace the track or winding construction.";
                return;
            }
            if(value.Passive?.Tuning!=null)
                ValueTierLine.Text+=" · Geometry-owned static value; use Configure selected passive model for position/geometry. Applying resets the run.";
        }

        /// <summary>
        /// Applies a typed value. FAILS CLOSED: a number that cannot be parsed,
        /// or that is not positive where positivity is required, leaves the
        /// old value in place and says why. A value box that accepts anything
        /// and then simulates something else is the class of bug this whole
        /// file is about.
        /// </summary>
        private void OnApplyValue(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastPicked.IsEmpty)
            {
                ValueTierLine.Text = "Select a part in the scene first.";
                return;
            }
            PartValue value;
            if (!_values.TryGet(_lastPicked, out value))
            {
                ValueTierLine.Text = "That part has no value to edit.";
                return;
            }

            if(value.Passive?.Tuning!=null)
            {
                ValueTierLine.Text="Static geometry owns this C/L. Use Configure selected passive model; changing a nominal label cannot move a rotor/core.";
                return;
            }
            double entered;
            if (!double.TryParse(ValueBox.Text, NumberStyles.Float,
                                 CultureInfo.InvariantCulture, out entered))
            {
                ValueTierLine.Text = "\"" + ValueBox.Text + "\" is not a number. "
                    + "The old value is unchanged.";
                ShowValue(_lastPicked);
                return;
            }
            ComponentInstance selectedPart = _graph.Component(_lastPicked);
            PartTemplate selectedTemplate = selectedPart == null
                ? null : PartLibrary.Find(selectedPart.Definition);
            bool isDiode = selectedTemplate != null && selectedTemplate.IsDiode;
            ParameterSpec current = isDiode
                ? value.Primary : (value.Source ?? value.Primary);
            if (current == null) return;

            // Independent sources may be negative; passive parameters and
            // diode saturation current may not.
            bool signedSource = !isDiode && (current.Name == "V" || current.Name == "I");
            if (double.IsNaN(entered) || double.IsInfinity(entered)
                || (!signedSource && entered < 0.0))
            {
                ValueTierLine.Text = "This parameter cannot be " + FormatValue(entered)
                    + ". The old value is unchanged.";
                ShowValue(_lastPicked);
                return;
            }

            // A capacitor or inductor of exactly zero is not a limit the model
            // can take: it is an open or a short, and the solver refuses it
            // downstream. Refusing it here names the problem where it started.
            bool needsPositive = current.Name == "C" || current.Name == "L"
                || (isDiode && current.Name == "Is");
            if (needsPositive && !(entered > 0.0))
            {
                ValueTierLine.Text = current.Name + " must be greater than zero; "
                    + "a zero " + (current.Name == "C" ? "capacitance" : "inductance")
                    + " is an open circuit, which the model says with 'disconnect it'.";
                ShowValue(_lastPicked);
                return;
            }

            if(value.SourceDefinition?.Network!=null)
            {
                ValueTierLine.Text="Literal native topology cannot be scaled by changing the main-value label. Reimport an explicitly revised source network.";
                return;
            }

            var provenance = new Provenance(SourceKind.UserDefined,
                "typed in the laboratory at " + DateTime.UtcNow.ToString("u",
                    CultureInfo.InvariantCulture));
            try
            {
                PublishNativeValueDraft(WorkbenchValueCommands.Nominal(
                    SnapshotBenchDocument(),_lastPicked,entered,provenance));
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                ValueTierLine.Text="Value edit refused; previous document retained. "+error.Message;
                return;
            }
            StatusLine.Text = "Set " + _lastPicked + "." + current.Name + " = "
                + FormatValue(entered) + " " + current.Unit
                + ". Re-run an analysis to see its effect.";
        }

        private void OnApplyDiodeParameters(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastPicked.IsEmpty)
            {
                DiodeModelNote.Text = "Select a diode or LED first.";
                return;
            }

            ComponentInstance part = _graph.Component(_lastPicked);
            PartTemplate template = part == null ? null : PartLibrary.Resolve(part,_values);
            if (template == null || !template.IsDiode)
            {
                DiodeModelNote.Text = "The selected part does not use a Shockley junction model.";
                return;
            }

            PartValue value;
            if (!_values.TryGet(_lastPicked, out value) || value.Primary == null)
            {
                DiodeModelNote.Text = "The selected diode has no saturation-current parameter.";
                return;
            }

            double emission;
            double seriesResistance;
            if (!double.TryParse(DiodeEmissionBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out emission)
                || double.IsNaN(emission) || double.IsInfinity(emission) || !(emission > 0.0))
            {
                DiodeModelNote.Text = "Emission coefficient n must be finite and greater than zero.";
                return;
            }
            if (!double.TryParse(DiodeSeriesResistanceBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out seriesResistance)
                || double.IsNaN(seriesResistance) || double.IsInfinity(seriesResistance)
                || seriesResistance < 0.0)
            {
                DiodeModelNote.Text = "Series resistance Rs must be finite and non-negative.";
                return;
            }

            var provenance = new Provenance(SourceKind.UserDefined,
                "diode model parameters typed in the laboratory at "
                + DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture));
            try
            {
                PublishNativeValueDraft(WorkbenchValueCommands.DiodeCoefficients(
                    SnapshotBenchDocument(),_lastPicked,emission,seriesResistance,provenance));
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                DiodeModelNote.Text="Diode edit refused; previous document retained. "+error.Message;
                return;
            }
            DiodeModelNote.Text = (value.Junction?.Rgb!=null?"Red channel only; green/blue are in RGB channel parameters. ":"")+"Applied n=" + FormatValue(emission)
                + ", Rs=" + FormatValue(seriesResistance) + " Ω. Re-run the analysis.";
            StatusLine.Text = "Updated the Shockley junction model for " + part.Reference + ".";
        }

        private static string FormatValue(double v)
        {
            if (v == 0.0) return "0";
            double abs = Math.Abs(v);
            if (abs >= 1e6) return (v / 1e6).ToString("G6", CultureInfo.InvariantCulture) + "e6";
            if (abs >= 1e3) return (v / 1e3).ToString("G6", CultureInfo.InvariantCulture) + "e3";
            if (abs < 1e-3) return v.ToString("G6", CultureInfo.InvariantCulture);
            return v.ToString("G6", CultureInfo.InvariantCulture);
        }

        private void UpdateBreadboardProfileFields()
        {
            if (_breadboardProfile == null) return;
            if (BreadboardContactResistanceBox != null)
                BreadboardContactResistanceBox.Text = Format(
                    _breadboardProfile.ContactResistance.Typ);
            if (BreadboardCopperResistanceBox != null)
                BreadboardCopperResistanceBox.Text = Format(
                    _breadboardProfile.CopperResistancePerPitch.Typ);
            if(BreadboardInductanceBox!=null) BreadboardInductanceBox.Text=Format(_breadboardProfile.CopperInductancePerPitch?.Typ??0);
            if(BreadboardCouplingBox!=null) BreadboardCouplingBox.Text=Format(_breadboardProfile.AdjacentContactCapacitance?.Typ??0);
            if (BreadboardRailBreakBox != null)
                BreadboardRailBreakBox.Text = _breadboardProfile
                    .RailSecondSegmentStartsAtColumn.ToString(CultureInfo.InvariantCulture);

            if (BreadboardProfileNote != null)
            {
                string contactRange = "[" + Format(_breadboardProfile.ContactResistance.Min)
                    + " … " + Format(_breadboardProfile.ContactResistance.Max) + "] Ω";
                string copperRange = "[" + Format(_breadboardProfile.CopperResistancePerPitch.Min)
                    + " … " + Format(_breadboardProfile.CopperResistancePerPitch.Max) + "] Ω/pitch";
                BreadboardProfileNote.Text = _breadboardProfile.UsesEstimatedParameters
                    ? "Estimated generic profile. Rcontact range " + contactRange
                        + "; Rstrip range " + copperRange
                        + ". The solver uses typical values; calibrate against your actual board."
                    : "Attributed profile. Rcontact range " + contactRange
                        + "; Rstrip range " + copperRange
                        + ". Accuracy depends on the source and calibration behind these values.";
            }
        }

        private void OnApplyBreadboardProfile(object sender, RoutedEventArgs e)
        { LabLogOperation();
            double contactResistance;
            double copperResistance;
            int railBreak;

            if (!double.TryParse(BreadboardContactResistanceBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out contactResistance)
                || double.IsNaN(contactResistance) || double.IsInfinity(contactResistance)
                || contactResistance < 0.0)
            {
                BreadboardProfileNote.Text = "Contact resistance must be a finite, non-negative value in ohms.";
                return;
            }

            if (!double.TryParse(BreadboardCopperResistanceBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out copperResistance)
                || double.IsNaN(copperResistance) || double.IsInfinity(copperResistance)
                || copperResistance < 0.0)
            {
                BreadboardProfileNote.Text = "Copper resistance must be a finite, non-negative value in ohms per pitch.";
                return;
            }

            if (!int.TryParse(BreadboardRailBreakBox.Text, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out railBreak)
                || railBreak < 0 || railBreak >= BreadboardLayout.RailColumns)
            {
                BreadboardProfileNote.Text = "Rail split column must be an integer from 0 to 49. Zero means continuous rails.";
                return;
            }

            var provenance = new Provenance(SourceKind.UserDefined,
                "entered in the Circuit Lab 3D at "
                + DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture));
            try
            {
                _breadboardProfile = new BreadboardElectricalProfile(
                    ParameterSpec.Exact("Rcontact", "ohm", contactResistance, provenance),
                    ParameterSpec.Exact("Rstrip", "ohm/pitch", copperResistance, provenance),
                    railBreak,ParameterSpec.Exact("Lstrip","H/pitch",SupplyNumber(BreadboardInductanceBox.Text),provenance),
                    ParameterSpec.Exact("Ccontact","F",SupplyNumber(BreadboardCouplingBox.Text),provenance));
                if (_breadboards == null) _breadboards = new BreadboardWorkspace();
                BreadboardInstance selectedBoard;
                if (!_breadboards.TryGet(_activeBoardId, out selectedBoard))
                    throw new ArgumentException("The selected breadboard no longer exists.");
                selectedBoard.SetElectricalProfile(_breadboardProfile);
            }
            catch (ArgumentException ex)
            {
                LabLogException(ex);
                BreadboardProfileNote.Text = "Profile rejected: " + ex.Message;
                return;
            }

            RebuildElements();
            UpdateBreadboardProfileFields();
            BreadboardProfileNote.Text = "Applied to " + _activeBoardId + ": Rcontact = "
                + Format(contactResistance) + " Ω; Rstrip = "
                + Format(copperResistance) + " Ω/pitch; rail split = "
                + railBreak.ToString(CultureInfo.InvariantCulture)
                + ". User-supplied parameter values; accuracy depends on calibration. Re-run the analysis to use the new physical network.";
            StatusLine.Text = "Breadboard electrical profile updated for " + _activeBoardId
                + ". Existing seated pins on that board were rebuilt using the new parameters.";
            ResultBox.Text = "BREADBOARD ELECTRICAL PROFILE UPDATED\n"
                + BreadboardProfileNote.Text + "\n"
                + "Provenance: user supplied.\n";
        }

        private void OnApplyEnvironment(object sender, RoutedEventArgs e)
        { LabLogOperation();
            double temperature;
            if (!double.TryParse(AmbientTemperatureBox.Text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out temperature)
                || double.IsNaN(temperature) || double.IsInfinity(temperature)
                || temperature <= -273.15 || temperature > 2000.0)
            {
                EnvironmentNote.Text = "Temperature must be finite and between −273.15 °C and 2000 °C.";
                AmbientTemperatureBox.Text = Format(_ambientCelsius);
                return;
            }

            _ambientCelsius = temperature;
            RebuildElements();
            EnvironmentNote.Text = "Ambient/junction temperature: "
                + Format(_ambientCelsius) + " °C. Diode parameters, resistor TCR and configured nominal C/L temperature laws are recalculated. C/L law validity limits are enforced.";
            StatusLine.Text = _passiveCompilationFailure.Length>0
                ? "Environment cannot be simulated: "+_passiveCompilationFailure
                : "Environment updated. Re-run the analysis to calculate the circuit at the new temperature.";
        }

        private void OnWireToChosen(object sender, RoutedEventArgs e)
        { LabLogOperation();
            string chosen = NetChoiceCombo == null ? null : NetChoiceCombo.SelectedItem as string;
            if (string.IsNullOrEmpty(chosen))
            {
                SelectionLine.Text = "Declare a net first: there is nothing to wire to.";
                return;
            }
            WireSelectedPin(chosen);
            RefreshNetChoices();
        }

        /// <summary>
        /// Fills the net picker from the graph that is actually loaded.
        ///
        /// The point is that "mid" is not a name this window may use: an opened
        /// project can call its nets anything, and a picker with three fixed
        /// captions would offer net names the circuit does not have. So the
        /// list is rebuilt from _graph every time the graph can have changed.
        ///
        /// Two things it must not do:
        ///  * lose the user's choice when the net still exists -- a rebuild on
        ///    every wire would otherwise silently move the selection back to
        ///    the first net, and the next click would wire somewhere the user
        ///    did not point at;
        ///  * offer the ground. Wiring a pin to ground is legitimate, so the
        ///    ground IS offered, but it is marked, because a netlist line that
        ///    reads "gnd: ..." next to "n1: ..." is how you tell them apart.
        /// </summary>
        private void RefreshNetChoices()
        {
            if (NetChoiceCombo == null) return;

            string keep = NetChoiceCombo.SelectedItem as string;
            NetChoiceCombo.Items.Clear();

            int select = -1;
            for (int i = 0; i < _graph.Nets.Count; i++)
            {
                Net net = _graph.Nets[i];
                // Breadboard contact groups are selected by physical pin
                // insertion, not from the generic logical-net selector.
                if (net.Id.Value.StartsWith("bb.", StringComparison.Ordinal)
                    || net.Id.Value.StartsWith("$pbb.copper.", StringComparison.Ordinal))
                    continue;
                string name = net.Id.ToString();
                NetChoiceCombo.Items.Add(name);
                if (name == keep) select = NetChoiceCombo.Items.Count - 1;
            }

            // Nothing carried over: fall back to the net the analyses measure,
            // which is the one the user is most likely to mean.
            if (select < 0 && !_measuredNet.IsEmpty)
                for (int i = 0; i < NetChoiceCombo.Items.Count; i++)
                    if ((string)NetChoiceCombo.Items[i] == _measuredNet.ToString()) { select = i; break; }

            if (select < 0 && NetChoiceCombo.Items.Count > 0) select = 0;
            NetChoiceCombo.SelectedIndex = select;

            NetChoiceCombo.IsEnabled = NetChoiceCombo.Items.Count > 0;
            if (NetChoiceCombo.Items.Count == 0)
                SelectionLine.Text = "The circuit has no nets to wire to. Declare one first.";
        }

        private void OnCameraIsometric(object sender, RoutedEventArgs e)
            { LabLogOperation(); _scene.SetCamera(LabScene3D.LabCameraPreset.Isometric, LabScene3D.FrontWorkbenchYawDegrees); }

        private void OnCameraTop(object sender, RoutedEventArgs e)
            { LabLogOperation(); _scene.SetCamera(LabScene3D.LabCameraPreset.Top, 0.0); }

        private void OnCameraFront(object sender, RoutedEventArgs e)
            { LabLogOperation(); _scene.SetCamera(LabScene3D.LabCameraPreset.Front, 0.0); }

        private void OnProbeModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ProbeModeCombo.SelectedIndex < 0) return;
            // Ignore the event that fires while the constructor is still
            // filling in the combo box: _probeMode is already being set from
            // the same value, and there is no circuit to measure yet.
            if (!_built||_restoringProbeMode) return;
            _probeMode = (ProbeLoadingMode)ProbeModeCombo.SelectedIndex;
            InvalidateRuntime("Legacy probe loading mode changed");
            _scope.Invalidate();
            RenderScopeFrame();
            BuildProbe();
            // The report is recomputed from two real runs, so the user sees the
            // load's cost change when the mode changes rather than a caption.
            if(_generator.HasTips) ResultBox.Text+="\nGenerator contribution is a static t=0 snapshot. Use generator Run for its time waveform.\n";
            ProbeReport report = MeasureProbeError(0.0);
            if (report != null)
            {
                ProbeNote.Text = report.Summary;
            }
            UpdateLegacyProbeNote();
        }

        // =================================================================
        // Helpers
        // =================================================================

        private static double ParseOr(string text, double fallback)
        {
            double v;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                ? v : fallback;
        }

        private static string Format(double v)
            => v.ToString("G8", CultureInfo.InvariantCulture);
    }
}
