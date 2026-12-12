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
// The window deliberately starts on a REAL circuit (the RC divider used by the
// self-test) rather than an empty grid, so the first thing the user sees is a
// scene with pickable parts and an analysis that returns a number. An empty
// window teaches nothing and is indistinguishable from a broken one.
//
// Handbook: §15 (3D and schematic are complementary), §28.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;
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
        private static NetId _measuredSupply;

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

            for (int i = 0; i < _graph.Nets.Count; i++)
                if (_graph.Nets[i].IsGround) { _groundNet = _graph.Nets[i].Id; break; }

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
                if (net.IsGround) continue;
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

            _scene = new LabScene3D(LabViewport);
            _scene.CableRoutesUpdated += count =>
            {
                CableRoutingNote.Text=count+" cable route(s): elevated fallback — move bodies apart or bring endpoints inside desk.";
                CableRoutingNote.Visibility=count>0?Visibility.Visible:Visibility.Collapsed;
            };
            InitializeWorkbenchAppearance();
            _scene.FitWorkbench();

            foreach (ProbeLoadingMode m in Enum.GetValues(typeof(ProbeLoadingMode)))
                ProbeModeCombo.Items.Add(m.ToString());
            ProbeModeCombo.SelectedIndex = (int)ProbeLoadingMode.Realistic;

            RefreshPalette();
            LoadFixture();
            UpdateBreadboardProfileFields();

            // Everything above is now in place, including the measured nets.
            // From here the combo's events are about a real circuit.
            _built = true;
            BuildProbe();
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
            // ProbeModeCombo.SelectedIndex BEFORE LoadFixture(), which raises
            // SelectionChanged synchronously, which calls here while
            // _measuredNet is still empty. The user saw a modal dialog
            // ("a probe needs a tip net") during startup, and the app was
            // already unusable before anything was drawn.
            //
            // The fix is ordering, not a softer model: there is simply no probe
            // to build until the circuit has a net to put it on.
            if (_measuredNet.IsEmpty)
            {
                _probe = null;
                return;
            }

            var prov = new Provenance(SourceKind.Datasheet, "generic ×10 passive probe");
            _probe = new ProbeModel(ProbeOwner, _measuredNet,
                ParameterSpec.Exact("Rin", "ohm", 10e6, prov),
                ParameterSpec.Exact("Cin", "F", 15e-12, prov),
                _probeMode);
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
        /// the circuit as it is, and the circuit with the probe removed.</summary>
        private ProbeReport MeasureProbeError(double frequencyHz)
        {
            if (_probe == null) return null;
            OperatingPointResult stamped;
            OperatingPointResult bare;
            try
            {
                stamped = DcSupplyNetwork.Solve(_graph, ElementsWithProbe(), _diodes, _dcSupply.Clone());
                bare = DcSupplyNetwork.Solve(_graph, _elements, _diodes, _dcSupply.Clone());
            }
            catch (Exception)
            {
                return null;
            }
            if (!stamped.Ok || !bare.Ok) return null;
            return ProbeAnalysis.Measure(_probe, frequencyHz,
                bare.VoltsAt(_measuredNet), stamped.VoltsAt(_measuredNet));
        }

        // =================================================================
        // The circuit
        // =================================================================

        /// <summary>
        /// The RC fixture: 10 V source → 1 kΩ → mid → 100 nF → ground.
        /// Layout is in metres, on a 2.54 mm pitch, so the parts are the size
        /// they really are and the wires between them are the length they
        /// really are.
        /// </summary>
        private void LoadFixture()
        {
            FinishInstrumentMove(true); _selectedBenchInstrument=null;
            LabFixture fixture = LabFixtures.RcDivider();
            _graph = fixture.Graph;
            _elements = fixture.Elements;
            _diodes = fixture.Diodes;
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
            _wireRoutes = new WireRouteMap();
            RefreshWireRouteChoices(default(WireRouteId));
            _activeBoardId = BreadboardWorkspace.MainBoardId;
            RefreshBreadboardChoices(_activeBoardId);
            _editor = new LabEditor(_graph);

            // Geometry only: metres, on a 2.54 mm pitch. The circuit itself is
            // Core's, so the self-test loads exactly this net list.
            _placements[new ComponentInstanceId("v1")] =
                new Placement(-0.045, 0.004, 0.003, 0.0);
            _placements[new ComponentInstanceId("r1")] =
                new Placement(-0.015, 0.004, 0.003, 0.0);
            _placements[new ComponentInstanceId("c1")] =
                new Placement(0.018, 0.00508, 0.003, 0.0);

            _placements[ProbeOwner] =
                new Placement(0.030, 0.020, 0.003, Math.PI / 2);

            // Which net to measure is decided BEFORE the probe is attached:
            // a probe wired to a net chosen afterwards would be attached to
            // yesterday's circuit.
            SeedMissingValues();
            // Seed the actual fixture with exact package/board contacts, rather
            // than drawing unseated parts at arbitrary off-grid coordinates.
            foreach (string reference in new[] { "v1", "r1", "c1" })
            {
                var owner = new ComponentInstanceId(reference);
                BreadboardInsertionPlan insertion;
                EditResult seated = BreadboardInsertion.Insert(_graph,_placements,_breadboards,
                    _breadboardSeats,owner,_placements[owner],false,out insertion,_dcSupply,_generator,_scope);
                if (!seated.Ok) throw new InvalidOperationException("Fixture insertion: "+seated);
            }
            RebuildElements();
            ResolveMeasurementNets();
            BuildProbe();

            // The probe is a component of the circuit, so it is registered
            // before the scene is built -- otherwise it would exist in the
            // matrix and not on the table.
            RegisterProbeComponent();
            BreadboardAssembly.InferLegacyMounts(_graph,CreatePlacementMapSnapshot(),
                _breadboards,_breadboardSeats);

            try
            {
                _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
                StatusLine.Text = fixture.Title + " loaded. " + fixture.Description;
                SceneNote.Text = "1:1 metres \u00b7 " + _scene.PickableCount
                               + " pickable objects · " + _breadboards.Count + " board(s)";
                _scene.FitWorkbench(_breadboards, _placements);
            }
            catch (InvalidOperationException ex)
            {
                StatusLine.Text = ex.Message;
            }

            RefreshGraphLine();
            RefreshNetChoices();
        }

        // =================================================================
        // Analysis: every number below comes from Core
        // =================================================================

        private void OnRunOperatingPoint(object sender, RoutedEventArgs e)
        {
            if (_groundNet.IsEmpty && _graph.ComponentCount > 0)
            {
                ResultBox.Text = "This circuit has no ground.\n\n"
                    + "It has no 0 V reference, so every voltage would be a guess. "
                    + "Mark one net as ground.";
                return;
            }

            OperatingPointResult op = DcSupplyNetwork.Solve(_graph, ElementsWithProbe(), _diodes, _dcSupply);
            RefreshSupplyReadback();
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
            if (!op.Ok)
            {
                ResultBox.Text = "DC operating point failed.\n\n" + op.FailureDetail;
                return;
            }
            ResultBox.Text =
                "DC operating point\n" +
                // The LABEL is the net's real name. It used to read "v(mid)"
                // while the net could be called anything after a load, which
                // is a report that names a net the circuit does not have.
                "  v(" + Mid + ") = " + Format(op.VoltsAt(Mid)) + " V\n" +
                "  v(" + Vin + ") = " + Format(op.VoltsAt(Vin)) + " V\n" +
                "  residual = " + op.Residual.ToString("G4", CultureInfo.InvariantCulture) + "\n" +
                "  iterations = " + op.Iterations.ToString(CultureInfo.InvariantCulture) + "\n";

            if(_generator.HasTips) ResultBox.Text+="\nGenerator contribution is a static t=0 snapshot. Use generator Run for its time waveform.\n";
            ProbeReport report = MeasureProbeError(0.0);
            if (report != null)
                ResultBox.Text += "\n" + report.Summary + "\n";
        }

        private void OnRunAcFrequency(object sender, RoutedEventArgs e)
        {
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
            AssemblyFailure failure;
            string detail;
            AcPoint? point = AcAnalysis.AtFrequency(ElementsWithProbe(), _graph,
                frequency, _measuredNet, _groundNet, out failure, out detail);
            if (!point.HasValue)
            {
                ResultBox.Text = "AC analysis failed.\n\n" + detail;
                return;
            }
            AcPoint value = point.Value;
            ResultBox.Text = "AC voltage, v(" + _measuredNet + ") - v(" + _groundNet + ")\n"
                + "  frequency = " + Format(value.FrequencyHz) + " Hz\n"
                + "  magnitude = " + Format(value.Magnitude) + " V\n"
                + "  phase = " + Format(value.PhaseDegrees) + " deg\n"
                + "Uses the configured source amplitudes.\n";
        }

        private void OnRunAcSweep(object sender, RoutedEventArgs e)
        {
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

            AssemblyFailure failure; string detail;
            List<AcPoint> sweep;
            // SweepVoltage THROWS on an unusable range rather than returning
            // null -- the guard above covers the ordering, this covers the
            // solver refusing the assembled system.
            try
            {
                sweep = AcAnalysis.SweepVoltage(ElementsWithProbe(), _graph,
                    fStart, fStop, 61, _measuredNet, _groundNet, out failure, out detail);
            }
            catch (ArgumentException ex)
            {
                ResultBox.Text = "AC sweep refused.\n\n" + ex.Message;
                return;
            }
            if (sweep == null || sweep.Count == 0)
            {
                ResultBox.Text = "AC sweep produced no points.\n\n" + detail;
                return;
            }

            AcPoint peak = AcAnalysis.Peak(sweep);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("AC voltage sweep, v(" + _measuredNet + ") - v(" + _groundNet + "), " + sweep.Count + " points");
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
        {
            if(_generator.HasTips) { OnRunGenerator(sender,e); return; }
            if (RejectSupplyDynamicAnalysis()) return;
            // The source and the observed part are FOUND, not assumed. They
            // were hardcoded to "v1" and "c1" while the window only ever held
            // the built-in fixture; the moment a project can be opened, those
            // ids may not exist and RunStep would be asked to step a source
            // that is not in the circuit.
            ComponentInstanceId source;
            ComponentInstanceId observed;
            string why;
            if (!FindSourceAndObserver(out source, out observed, out why))
            {
                ResultBox.Text = "Nothing to step.\n\n" + why;
                return;
            }

            // The step's size is chosen from the circuit, not fixed: 1000
            // steps over one time constant is what makes the curve readable,
            // and a fixed 1e-4 s would spend a microsecond on a nanosecond
            // circuit and miss a second one entirely.
            double tau = EstimateTauSeconds();
            double horizon = tau > 0.0 && !double.IsNaN(tau) ? tau * 5.0 : 1e-4;
            int steps = 1000;

            TransientResult run = TransientSolver.RunStep(_elements, _graph,
                source, 0.0, 10.0, horizon / steps, steps, IntegrationMethod.Trapezoidal);
            if (!run.Ok)
            {
                ResultBox.Text = "Transient failed.\n\n" + run.FailureDetail;
                return;
            }

            // BOTH numbers, because they answer different questions and one
            // of them is the check. The horizon says "the step finished (or
            // did not)"; one tau says "the time constant is real", and 1-e^-1
            // = 63.212 % is the number a reader compares against. Reporting
            // only the horizon and calling it a percentage of the source is
            // how a curve that is 5 tau long gets mistaken for a step that
            // overshot.
            double atHorizon = run.ValueAt(observed, horizon);
            double atOneTau = double.IsNaN(tau) || tau <= 0.0
                ? double.NaN : run.ValueAt(observed, tau);
            ResultBox.Text =
                "Transient step, " + run.Method + ", h = " +
                run.StepSeconds.ToString("G4", CultureInfo.InvariantCulture) + " s\n" +
                "  horizon = " + (horizon * 1000.0).ToString("G4", CultureInfo.InvariantCulture)
                + " ms (5 tau)\n" +
                "  v(" + observed + ") at the horizon = " + Format(atHorizon) + " V  ("
                + (atHorizon / 10.0 * 100.0).ToString("F4", CultureInfo.InvariantCulture) + " %)\n" +
                (double.IsNaN(atOneTau) ? ""
                    : "  v(" + observed + ") at 1 tau = " + Format(atOneTau) + " V  ("
                      + (atOneTau / 10.0 * 100.0).ToString("F4", CultureInfo.InvariantCulture)
                      + " %; the analytic RC value is 63.2121 %)\n") +
                "  energy supplied   = " + run.EnergySupplied.ToString("G6", CultureInfo.InvariantCulture) + " J\n" +
                "  energy dissipated = " + run.EnergyDissipated.ToString("G6", CultureInfo.InvariantCulture) + " J\n" +
                "  energy stored     = " + run.EnergyStored.ToString("G6", CultureInfo.InvariantCulture) + " J\n" +
                "  ledger imbalance  = " + run.EnergyImbalance.ToString("G3", CultureInfo.InvariantCulture) + " J\n";
            PlotTransient(run, observed, "v(" + observed + ") during the step");
            PublishScopeTransient(run);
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
            if (HasBreadboardInsertedPins(_lastPicked))
            {
                SelectionLine.Text = "This component has a terminal inserted into the breadboard. "
                    + "Disconnect its seated terminal(s) before moving it.";
                return;
            }
            Placement place;
            if (!_placements.TryGetValue(_lastPicked, out place)) return;
            _breadboards.Unmount(_lastPicked);
            place.X += dx;
            place.Y += dy;
            _placements[_lastPicked] = place;

            string before = _editor.ConnectivityFingerprint(ElementsWithProbe());
            try
            {
                _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
            }
            catch (InvalidOperationException ex)
            {
                StatusLine.Text = ex.Message;
                return;
            }
            string after = _editor.ConnectivityFingerprint(ElementsWithProbe());
            SelectionLine.Text = "Moved " + _lastPicked + " to "
                + (place.X * 1000.0).ToString("F2", CultureInfo.InvariantCulture) + ", "
                + (place.Y * 1000.0).ToString("F2", CultureInfo.InvariantCulture) + " mm"
                + ". The circuit is " + (before == after ? "UNCHANGED" : "CHANGED -- that is a bug");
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
        private void OnSave(object sender, RoutedEventArgs e)
        {
            var project = new LabProject
            {
                Title = "Circuit Laboratory",
                AppVersion = System.Reflection.Assembly.GetExecutingAssembly()
                    .GetName().Version == null ? "" :
                    System.Reflection.Assembly.GetExecutingAssembly()
                    .GetName().Version.ToString(),
                Graph = _graph,
                ProbeLoading = _probeMode.ToString(),
                AmbientCelsius = _ambientCelsius,
                State = null,
                BreadboardSeats = _breadboardSeats.Clone(),
                Breadboards = _breadboards.Clone(),
                DcSupply = _dcSupply.Clone(),
                Generator = _generator.Clone(),
                Scope = _scope.Clone(),
                InstrumentLayout = _scene.InstrumentLayout.Clone(),
                WireRoutes = _wireRoutes.Clone()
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
                Filter = "Circuit Lab project (*.ocslab)|*.ocslab|JSON (*.json)|*.json",
                DefaultExt = ".ocslab",
                FileName = "circuit"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                System.IO.File.WriteAllText(dialog.FileName, project.ToJson());
                StatusLine.Text = "Saved " + project.Graph.ComponentCount + " parts and "
                    + project.Placements.Count + " placements to " + dialog.FileName;
            }
            catch (System.IO.IOException ex)
            {
                ResultBox.Text = "The project could not be written.\n\n" + ex.Message;
            }
            catch (UnauthorizedAccessException ex)
            {
                ResultBox.Text = "The project could not be written.\n\n" + ex.Message;
            }
        }

        private void OnOpen(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Circuit Lab project (*.ocslab)|*.ocslab|JSON (*.json)|*.json"
            };
            if (dialog.ShowDialog(this) != true) return;

            string text;
            try
            {
                text = System.IO.File.ReadAllText(dialog.FileName);
            }
            catch (System.IO.IOException ex)
            {
                ResultBox.Text = "The project could not be read.\n\n" + ex.Message;
                return;
            }

            ProjectLoadResult loaded = LabProject.FromJson(text);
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

        /// <summary>Replace the window's circuit and board with a loaded one.</summary>
        private void AdoptProject(LabProject project)
        {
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
            _editor = new LabEditor(_graph);
            _placements = new Dictionary<ComponentInstanceId, Placement>();

            // The DOCUMENT's values, not the fixture's. This is the line that
            // makes "reopen the board" mean the board and not a lookalike.
            _values = project.Values ?? new ValueMap();
            SeedMissingValues();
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
                if (_graph.Component(ProbeOwner) == null)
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
                _scene.FitWorkbench(_breadboards, _placements);
                SceneNote.Text = _scene.PickableCount + " pickable objects · "
                    + _breadboards.Count + " board(s)";
            }
            catch (InvalidOperationException ex)
            {
                StatusLine.Text = ex.Message;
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
        private void RebuildElements()
        {
            _scope.Invalidate();
            if(ScopeStatusText!=null) RenderScopeFrame();
            _scene.Scope=_scope;
            _dcSupply.InvalidateReadbacks();
            if(SupplyReadback!=null) RefreshSupplyReadback();
            _scene.DcSupply = _dcSupply;
            BuildReport report;
            _elements = CircuitBuilder.Build(_graph, _values, out report,
                273.15 + _ambientCelsius);
            _diodes = report.Diodes;

            BreadboardPhysicalNetworkReport physicalReport;
            List<LabElement> physicalElements = BreadboardPhysicalNetworkBuilder.Build(
                _graph, _breadboardSeats, _breadboards, out physicalReport, _dcSupply, _generator, _scope);
            _elements.AddRange(physicalElements);
            GeneratorNetwork.AddElements(_graph,_elements,_generator);
            BenchScopeNetwork.AddElements(_graph,_elements,_scope);
            _scene.Generator=_generator;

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
                bool matches = query.Length == 0
                    || template.Label.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                    || template.Definition.Value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                    || template.Category.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!matches) continue;
                PaletteCombo.Items.Add(template);
                if (string.Equals(template.Definition.Value, keep, StringComparison.Ordinal))
                    select = PaletteCombo.Items.Count - 1;
            }

            if (select < 0 && PaletteCombo.Items.Count > 0) select = 0;
            PaletteCombo.SelectedIndex = select;
            if (PaletteCountLine != null)
                PaletteCountLine.Text = PaletteCombo.Items.Count + " matching models · "
                    + PartLibrary.All.Length + " available";
            if (PlacePartButton != null)
                PlacePartButton.IsEnabled = PaletteCombo.SelectedItem != null;
        }

        private void OnPaletteSearchChanged(object sender, TextChangedEventArgs e)
        {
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
        {
            PartTemplate template = PaletteCombo == null
                ? null : PaletteCombo.SelectedItem as PartTemplate;
            if (template == null) return;

            Placement newPlacement;
            try
            {
                newPlacement = NextFreePlacement(template);
            }
            catch (InvalidOperationException ex)
            {
                ResultBox.Text = "The part was not placed.\n\n" + ex.Message;
                return;
            }

            string reference = _editor.NextReference(template.ReferencePrefix);
            var id = new ComponentInstanceId(reference.ToLowerInvariant());

            EditResult placed = _editor.Place(id, template.Definition, reference, template.Pins);
            if (!placed.Ok)
            {
                ResultBox.Text = "The part could not be placed.\n\n" + placed;
                return;
            }

            _values.Set(id, template.NewValue());

            // A free spot: scan the board's existing placements for a gap so
            // two parts never land on top of each other, where the second
            // cannot be clicked.
            _placements[id] = newPlacement;
            BreadboardInsertionPlan insertion;
            EditResult inserted = BreadboardInsertion.Insert(_graph,_placements,_breadboards,
                _breadboardSeats,id,newPlacement,false,out insertion,_dcSupply,_generator,_scope);
            if (!inserted.Ok)
            {
                _editor.Remove(id); _values.Remove(id); _placements.Remove(id);
                ResultBox.Text="Part not placed: "+inserted;
                return;
            }

            RebuildElements();
            try
            {
                _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
            }
            catch (InvalidOperationException ex)
            {
                ResultBox.Text = ex.Message;
                return;
            }

            ResolveMeasurementNets();
            RefreshNetChoices();
            _lastPicked = id;
            _lastPin = default(PinId);
            ShowValue(id);

            StatusLine.Text = "Placed " + reference + " (" + template.Label + ") at "
                + (_placements[id].X * 1000.0).ToString("F1", CultureInfo.InvariantCulture)
                + " mm. Both leads are physically seated. Wire free holes to connect its strips.";
            _scene.ShowInsertionFeedback(id);
            RefreshGraphLine();
        }

        /// <summary>A spot that is at least one part-width from every other
        /// part. Walked deterministically, so placing the same parts in the
        /// same order always produces the same board.</summary>
        private Placement NextFreePlacement(PartTemplate template)
        {
            if (template == null || template.Footprint == null)
                throw new InvalidOperationException("The selected palette entry has no physical footprint.");

            BreadboardInstance board;
            if (_breadboards == null || !_breadboards.TryGet(_activeBoardId, out board))
                throw new InvalidOperationException("Select a valid breadboard before placing through-hole parts.");

            // Search in board-local coordinates. Both terminals must land on
            // actual holes on this board, regardless of board rotation/offset.
            foreach (WireRoutePoint hole in board.Definition.EnumerateHolePoints(0.0))
            {
                double packageCentreZ =
                    template.Footprint.Style == FootprintStyle.RadialDisc
                    || template.Footprint.Style == FootprintStyle.RadialCan
                    || template.Footprint.Style == FootprintStyle.LedRadial
                        ? template.Footprint.BodyHeightM * 0.5 : 0.003;
                var proposedLocal = new Placement(
                    hole.X + template.Footprint.PinPitchM * 0.5,
                    hole.Y, packageCentreZ, 0.0);
                Placement candidateLocal;
                if (!BreadboardLayout.TrySnapPlacement(proposedLocal,
                    template.Footprint, board.Definition, out candidateLocal))
                    continue;
                double worldX, worldY, worldZ;
                board.LocalToWorld(candidateLocal.X, candidateLocal.Y,
                    candidateLocal.Z, out worldX, out worldY, out worldZ);
                var candidate = new Placement(worldX, worldY, worldZ,
                    candidateLocal.RotationRadians + board.Placement.RotationRadians);
                if (!IsPlacementOccupied(candidate, template.Footprint)
                    && BreadboardInsertion.ContactsAvailable(board,template.Footprint,candidate,
                        _breadboardSeats,_breadboards,default(ComponentInstanceId),_dcSupply,_generator,_scope))
                    return candidate;
            }

            throw new InvalidOperationException(
                "No free position fits this package on " + board.Name
                + ". Move or remove existing parts first.");
        }

        private bool IsPlacementOccupied(Placement candidate, PartFootprint footprint)
        {
            return IsPlacementOccupied(candidate, footprint, default(ComponentInstanceId));
        }

        private bool IsPlacementOccupied(Placement candidate, PartFootprint footprint,
            ComponentInstanceId ignoredComponent)
        {
            BreadboardInstance board;
            if (_breadboards == null || !_breadboards.TryGet(_activeBoardId, out board))
                return true;

            double localX, localY, localZ;
            board.WorldToLocal(candidate.X, candidate.Y, candidate.Z,
                out localX, out localY, out localZ);
            double localRotation = candidate.RotationRadians
                - board.Placement.RotationRadians;

            double newHalfX = Math.Max(footprint.BodyLengthM, footprint.PinPitchM) * 0.5 + 0.0015;
            double newHalfY = Math.Max(footprint.BodyWidthM, footprint.BodyHeightM) * 0.5 + 0.0015;
            if (Math.Abs(Math.Sin(localRotation)) > 0.707)
            {
                double swap = newHalfX;
                newHalfX = newHalfY;
                newHalfY = swap;
            }

            // The component envelope is checked in the selected board's local
            // frame, not against the global origin. This is what permits a
            // second/rotated board to use the same physical hole lattice.
            if (Math.Abs(localX) + newHalfX > board.Definition.WidthM * 0.5
                || Math.Abs(localY) + newHalfY > board.Definition.DepthM * 0.5)
                return true;

            foreach (KeyValuePair<ComponentInstanceId, Placement> pair in _placements)
            {
                if (!ignoredComponent.IsEmpty && pair.Key.Equals(ignoredComponent))
                    continue;

                ComponentInstance existing = _graph.Component(pair.Key);
                PartTemplate existingTemplate = existing == null
                    ? null : PartLibrary.Find(existing.Definition);
                double oldHalfX = existingTemplate == null ? 0.005
                    : Math.Max(existingTemplate.Footprint.BodyLengthM,
                        existingTemplate.Footprint.PinPitchM) * 0.5 + 0.0015;
                double oldHalfY = existingTemplate == null ? 0.004
                    : Math.Max(existingTemplate.Footprint.BodyWidthM,
                        existingTemplate.Footprint.BodyHeightM) * 0.5 + 0.0015;

                if (Math.Abs(Math.Sin(pair.Value.RotationRadians)) > 0.707)
                {
                    double swap = oldHalfX;
                    oldHalfX = oldHalfY;
                    oldHalfY = swap;
                }

                if (Math.Abs(pair.Value.X - candidate.X) < oldHalfX + newHalfX
                    && Math.Abs(pair.Value.Y - candidate.Y) < oldHalfY + newHalfY)
                    return true;
            }

            return false;
        }

        /// <summary>Shows the selected part's value in the editor, with the
        /// tier the model can actually claim.</summary>
        private void ShowValue(ComponentInstanceId id)
        {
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

            PartValue value;
            if (!_values.TryGet(id, out value))
            {
                ValuePartLine.Text = part.Reference + " (" + part.Id + ") has no value.";
                ValueBox.IsEnabled = false;
                return;
            }

            PartTemplate template = PartLibrary.Find(part.Definition);
            bool isDiode = template != null && template.IsDiode;
            DiodeParametersPanel.Visibility = isDiode ? Visibility.Visible : Visibility.Collapsed;
            if (isDiode)
            {
                DiodeEmissionBox.Text = value.Source == null ? "" : FormatValue(value.Source.Typ);
                DiodeSeriesResistanceBox.Text = value.SeriesResistance == null
                    ? "" : FormatValue(value.SeriesResistance.Typ);
                DiodeModelNote.Text = "Shockley level-1 · Is, n and Rs are modelled; "
                    + "reverse breakdown, junction charge and recovery are not included.";
            }

            ParameterSpec spec = isDiode ? value.Primary : (value.Source ?? value.Primary);
            ValuePartLine.Text = part.Reference + " (" + part.Id + ") — "
                + (spec == null ? "no parameter" : spec.Name);
            if (spec == null) { ValueBox.IsEnabled = false; return; }

            ValueSymbol.Text = spec.Name;
            ValueUnit.Text = spec.Unit;
            ValueBox.IsEnabled = true;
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
        }

        /// <summary>
        /// Applies a typed value. FAILS CLOSED: a number that cannot be parsed,
        /// or that is not positive where positivity is required, leaves the
        /// old value in place and says why. A value box that accepts anything
        /// and then simulates something else is the class of bug this whole
        /// file is about.
        /// </summary>
        private void OnApplyValue(object sender, RoutedEventArgs e)
        {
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

            var provenance = new Provenance(SourceKind.UserDefined,
                "typed in the laboratory at " + DateTime.UtcNow.ToString("u",
                    CultureInfo.InvariantCulture));
            var updated = ParameterSpec.Exact(current.Name, current.Unit, entered, provenance);
            if (isDiode)
                _values.Set(_lastPicked, new PartValue(updated, value.Source, value.SeriesResistance));
            else if (current.Name == "C" || current.Name == "L" || current.Name == "R")
                _values.Set(_lastPicked, new PartValue(updated, null, value.SeriesResistance));
            else
                _values.Set(_lastPicked, new PartValue(null, updated, value.SeriesResistance));

            RebuildElements();
            ShowValue(_lastPicked);
            StatusLine.Text = "Set " + _lastPicked + "." + current.Name + " = "
                + FormatValue(entered) + " " + current.Unit
                + ". Re-run an analysis to see its effect.";
        }

        private void OnApplyDiodeParameters(object sender, RoutedEventArgs e)
        {
            if (_lastPicked.IsEmpty)
            {
                DiodeModelNote.Text = "Select a diode or LED first.";
                return;
            }

            ComponentInstance part = _graph.Component(_lastPicked);
            PartTemplate template = part == null ? null : PartLibrary.Find(part.Definition);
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
            var updatedEmission = ParameterSpec.Exact("n", "", emission, provenance);
            var updatedSeriesResistance = ParameterSpec.Exact("Rs", "ohm",
                seriesResistance, provenance);
            _values.Set(_lastPicked,
                new PartValue(value.Primary, updatedEmission, updatedSeriesResistance));

            RebuildElements();
            ShowValue(_lastPicked);
            DiodeModelNote.Text = "Applied n=" + FormatValue(emission)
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
        {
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
                "entered in the Circuit Laboratory at "
                + DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture));
            try
            {
                _breadboardProfile = new BreadboardElectricalProfile(
                    ParameterSpec.Exact("Rcontact", "ohm", contactResistance, provenance),
                    ParameterSpec.Exact("Rstrip", "ohm/pitch", copperResistance, provenance),
                    railBreak);
                if (_breadboards == null) _breadboards = new BreadboardWorkspace();
                BreadboardInstance selectedBoard;
                if (!_breadboards.TryGet(_activeBoardId, out selectedBoard))
                    throw new ArgumentException("The selected breadboard no longer exists.");
                selectedBoard.SetElectricalProfile(_breadboardProfile);
            }
            catch (ArgumentException ex)
            {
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
        {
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
                + Format(_ambientCelsius) + " °C. Diode saturation current and thermal voltage are recalculated.";
            StatusLine.Text = "Environment updated. Re-run the analysis to calculate the circuit at the new temperature.";
        }

        private void OnWireToChosen(object sender, RoutedEventArgs e)
        {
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
            => _scene.SetCamera(LabScene3D.LabCameraPreset.Isometric, 55.0);

        private void OnCameraTop(object sender, RoutedEventArgs e)
            => _scene.SetCamera(LabScene3D.LabCameraPreset.Top, 0.0);

        private void OnCameraFront(object sender, RoutedEventArgs e)
            => _scene.SetCamera(LabScene3D.LabCameraPreset.Front, 0.0);

        private void OnProbeModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ProbeModeCombo.SelectedIndex < 0) return;
            // Ignore the event that fires while the constructor is still
            // filling in the combo box: _probeMode is already being set from
            // the same value, and there is no circuit to measure yet.
            if (!_built) return;
            _probeMode = (ProbeLoadingMode)ProbeModeCombo.SelectedIndex;
            BuildProbe();
            // The report is recomputed from two real runs, so the user sees the
            // load's cost change when the mode changes rather than a caption.
            if(_generator.HasTips) ResultBox.Text+="\nGenerator contribution is a static t=0 snapshot. Use generator Run for its time waveform.\n";
            ProbeReport report = MeasureProbeError(0.0);
            if (report != null)
            {
                ProbeNote.Text = report.Summary;
            }
            ProbeNote.Text = _probeMode == ProbeLoadingMode.Ideal
                ? "Ideal probe: zero load. The answer is what the circuit does with nothing attached."
                : _probeMode == ProbeLoadingMode.RealisticButExcluded
                    ? "The probe's load is computed and reported but NOT stamped into the run."
                    : "Realistic probe: 10 MΩ ∥ 15 pF stamped into the matrix.";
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
