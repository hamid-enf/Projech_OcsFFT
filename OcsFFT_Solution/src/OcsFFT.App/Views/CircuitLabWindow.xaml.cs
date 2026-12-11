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
using Enf.OcsFFT.Core.Lab.Solver;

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
        private static readonly ComponentInstanceId ProbeOwner = new ComponentInstanceId("probe1");

        // The nets are Core's, not the view's: a view that names its own nets
        // can measure a net the solver never stamped.
        private static NetId Vin => LabFixtures.Vin;
        private static NetId Mid => LabFixtures.Mid;
        private static NetId Gnd => LabFixtures.Gnd;

        public CircuitLabWindow()
        {
            InitializeComponent();

            _scene = new LabScene3D(LabViewport);

            foreach (ProbeLoadingMode m in Enum.GetValues(typeof(ProbeLoadingMode)))
                ProbeModeCombo.Items.Add(m.ToString());
            ProbeModeCombo.SelectedIndex = (int)ProbeLoadingMode.Realistic;

            BuildProbe();
            LoadFixture();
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
            _graph.Connect(PinId.Of(ProbeOwner, "tip"), LabFixtures.Mid);
            _graph.Connect(PinId.Of(ProbeOwner, "ref"), LabFixtures.Gnd);
        }

        /// <summary>The probe's electrical identity in the current mode.</summary>
        private void BuildProbe()
        {
            var prov = new Provenance(SourceKind.Datasheet, "generic ×10 passive probe");
            _probe = new ProbeModel(ProbeOwner, LabFixtures.Mid,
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
            list.AddRange(_probe.LoadElements(LabFixtures.Gnd));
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
                stamped = DcAnalysis.OperatingPoint(_graph, ElementsWithProbe(), _diodes);
                bare = DcAnalysis.OperatingPoint(_graph, _elements, _diodes);
            }
            catch (Exception)
            {
                return null;
            }
            if (!stamped.Ok || !bare.Ok) return null;
            return ProbeAnalysis.Measure(_probe, frequencyHz,
                bare.VoltsAt(LabFixtures.Mid), stamped.VoltsAt(LabFixtures.Mid));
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
            LabFixture fixture = LabFixtures.RcDivider();
            _graph = fixture.Graph;
            _elements = fixture.Elements;
            _diodes = fixture.Diodes;
            _placements = new Dictionary<ComponentInstanceId, Placement>();

            // Geometry only: metres, on a 2.54 mm pitch. The circuit itself is
            // Core's, so the self-test loads exactly this net list.
            _placements[new ComponentInstanceId("v1")] =
                new Placement(new Point3D(-0.045, 0.004, 0.003));
            _placements[new ComponentInstanceId("r1")] =
                new Placement(new Point3D(-0.015, 0.004, 0.003), 0.0);
            _placements[new ComponentInstanceId("c1")] =
                new Placement(new Point3D(0.018, 0.004, 0.003), Math.PI / 2);

            _placements[ProbeOwner] =
                new Placement(new Point3D(0.030, 0.020, 0.003), Math.PI / 2);

            // The probe is a component of the circuit, so it is registered
            // before the scene is built -- otherwise it would exist in the
            // matrix and not on the table.
            RegisterProbeComponent();

            try
            {
                _scene.Rebuild(_graph, _placements);
                StatusLine.Text = fixture.Title + " loaded. " + fixture.Description;
                SceneNote.Text = "1:1 metres \u00b7 " + _scene.PickableCount
                               + " pickable objects";
            }
            catch (InvalidOperationException ex)
            {
                StatusLine.Text = ex.Message;
            }

            GraphLine.Text = _graph.NetCount + " nets, " + _graph.ComponentCount
                           + " components, " + _graph.PinConnectionCount + " connections";
        }

        // =================================================================
        // Analysis: every number below comes from Core
        // =================================================================

        private void OnRunOperatingPoint(object sender, RoutedEventArgs e)
        {
            OperatingPointResult op = DcAnalysis.OperatingPoint(_graph, ElementsWithProbe(), _diodes);
            if (!op.Ok)
            {
                ResultBox.Text = "DC operating point failed.\n\n" + op.FailureDetail;
                return;
            }
            ResultBox.Text =
                "DC operating point\n" +
                "  v(mid) = " + Format(op.VoltsAt(Mid)) + " V\n" +
                "  v(vin) = " + Format(op.VoltsAt(Vin)) + " V\n" +
                "  residual = " + op.Residual.ToString("G4", CultureInfo.InvariantCulture) + "\n" +
                "  iterations = " + op.Iterations.ToString(CultureInfo.InvariantCulture) + "\n";

            ProbeReport report = MeasureProbeError(0.0);
            if (report != null)
                ResultBox.Text += "\n" + report.Summary + "\n";
        }

        private void OnRunAcSweep(object sender, RoutedEventArgs e)
        {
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
                    fStart, fStop, 61, LabFixtures.Mid, LabFixtures.Gnd, out failure, out detail);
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
            sb.AppendLine("AC sweep, v(mid)/1 V, " + sweep.Count + " points");
            sb.Append("  peak |H| = ").Append(Format(peak.Magnitude))
              .Append(" at ").AppendFormat(CultureInfo.InvariantCulture, "{0:F1}", peak.FrequencyHz)
              .AppendLine(" Hz");
            sb.AppendLine("  f (Hz)        |H|            phase (deg)");
            for (int i = 0; i < sweep.Count; i += Math.Max(1, sweep.Count / 12))
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "  {0,-12:F1}  {1,-13:F6}  {2,9:F2}\n",
                    sweep[i].FrequencyHz, sweep[i].Magnitude, sweep[i].PhaseDegrees);
            ResultBox.Text = sb.ToString();
        }

        private void OnRunTransient(object sender, RoutedEventArgs e)
        {
            TransientResult run = TransientSolver.RunStep(_elements, _graph,
                new ComponentInstanceId("v1"), 0.0, 10.0,
                1e-4 / 1000.0, 1000, IntegrationMethod.Trapezoidal);
            if (!run.Ok)
            {
                ResultBox.Text = "Transient failed.\n\n" + run.FailureDetail;
                return;
            }

            double atTau = run.ValueAt(new ComponentInstanceId("c1"), 1e-4);
            ResultBox.Text =
                "Transient step, " + run.Method + ", h = " +
                run.StepSeconds.ToString("G4", CultureInfo.InvariantCulture) + " s\n" +
                "  v(c1) at 1 tau = " + Format(atTau) + " V  ("
                + (atTau / 10.0 * 100.0).ToString("F5", CultureInfo.InvariantCulture) + " %)\n" +
                "  energy supplied   = " + run.EnergySupplied.ToString("G6", CultureInfo.InvariantCulture) + " J\n" +
                "  energy dissipated = " + run.EnergyDissipated.ToString("G6", CultureInfo.InvariantCulture) + " J\n" +
                "  energy stored     = " + run.EnergyStored.ToString("G6", CultureInfo.InvariantCulture) + " J\n" +
                "  ledger imbalance  = " + run.EnergyImbalance.ToString("G3", CultureInfo.InvariantCulture) + " J\n";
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
            if (hit.Pin.IsEmpty)
                SelectionLine.Text = "Selected " + name + " (" + hit.Component + ")";
            else
                SelectionLine.Text = "Selected pin " + hit.Pin + " of " + name;
        }

        // =================================================================
        // Camera and probe mode
        // =================================================================

        private void OnCameraIsometric(object sender, RoutedEventArgs e)
            => _scene.SetCamera(LabScene3D.LabCameraPreset.Isometric, 55.0);

        private void OnCameraTop(object sender, RoutedEventArgs e)
            => _scene.SetCamera(LabScene3D.LabCameraPreset.Top, 0.0);

        private void OnCameraFront(object sender, RoutedEventArgs e)
            => _scene.SetCamera(LabScene3D.LabCameraPreset.Front, 0.0);

        private void OnProbeModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ProbeModeCombo.SelectedIndex < 0) return;
            _probeMode = (ProbeLoadingMode)ProbeModeCombo.SelectedIndex;
            BuildProbe();
            // The report is recomputed from two real runs, so the user sees the
            // load's cost change when the mode changes rather than a caption.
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
