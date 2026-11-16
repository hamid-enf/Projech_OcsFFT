// =====================================================================
// ENF OcsFFT — App / Views / LabExpansionHubWindow.xaml.cs
// ---------------------------------------------------------------------
// Thin WPF workbench exposing LX-01..LX-30 engines (Current/Health/Safety,
// Audio/RF-Lite/Filter, Offline AI, Guided Assistant + Opt-in LLM,
// Robotics 2D/3D Simulator + PID, and Drag-and-Drop Pipeline).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.App.Robotics;
using Enf.OcsFFT.Core.Analytics;
using Enf.OcsFFT.Core.Assistant;
using Enf.OcsFFT.Core.Audio;
using Enf.OcsFFT.Core.Education;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Health;
using Enf.OcsFFT.Core.Pipeline;
using Enf.OcsFFT.Core.Power;
using Enf.OcsFFT.Core.Rf;
using Enf.OcsFFT.Core.Robotics;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class LabExpansionHubWindow : Window
    {
        private readonly CanvasRobot2DRenderer _robot2D;
        private readonly Viewport3DRobotRenderer _robot3D;
        private readonly RobotSafetyProfile _robotSafety = new RobotSafetyProfile();
        private double[] _curJointsRad = { 0.4, -0.5 };
        private LabWizardSession _wizard = LabWizards.CreateBatterySafetyWizard();
        private readonly PipelineGraph _pipeline = new PipelineGraph();
        private int _nodeSeq;

        public LabExpansionHubWindow()
        {
            InitializeComponent();
            TouchstoneInputBox.Text =
                "# MHz S RI R 50\n"
                + "0.5  0.80 -0.20  0.10 0.05  0.10 0.05  0.75 -0.15\n"
                + "1.0  0.70 -0.30  0.12 0.04  0.12 0.04  0.68 -0.22\n"
                + "5.0  0.50 -0.40  0.15 0.02  0.15 0.02  0.48 -0.35\n"
                + "10.0 0.25 -0.15  0.22 -0.05 0.22 -0.05 0.24 -0.12\n";

            _robot2D = new CanvasRobot2DRenderer(Robot2DCanvas);
            _robot3D = new Viewport3DRobotRenderer(Robot3DViewport);
            UpdateWizardText();
            Loaded += delegate { UpdateRobotPreview(); };
        }

        // ---------------- Tab 1: Current & Health ----------------

        private void OnRunCurrentHealth(object sender, RoutedEventArgs e)
        {
            if (SafetyConsentCheck.IsChecked != true)
            {
                CurrentHealthOutput.Text = "LOCKED (LX-07): Confirm external safety checklist before running lab.";
                return;
            }
            double shuntOhm;
            if (!double.TryParse(ShuntOhmBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out shuntOhm) || shuntOhm <= 0)
                shuntOhm = 0.1;
            double battV;
            if (!double.TryParse(BattVoltsBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out battV))
                battV = 3.7;
            bool hasDiv = DividerFuseCheck.IsChecked == true;

            double fs = 10000.0;
            var current = new double[2000];
            var voltage = new double[2000];
            for (int i = 0; i < current.Length; i++)
            {
                double t = i / fs;
                current[i] = t < 0.02 ? 0.05 : 0.25 + 1.5 * Math.Exp(-(t - 0.02) / 0.015);
                voltage[i] = battV - 0.08 * current[i];
            }

            CurrentAnalysisResult cr = CurrentAnalysis.Analyze(current, fs, voltage, new CurrentAnalysisOptions
            {
                ShuntOhms = shuntOhm,
                ShuntRatedWatts = 0.5,
                ZeroOffsetAmps = 0.0
            });

            var sb = new StringBuilder();
            sb.AppendLine("=== Current & Inrush Analysis (LX-10) ===");
            sb.AppendLine("Mean A: " + cr.MeanAmps.ToString("0.4", CultureInfo.InvariantCulture)
                + " | RMS A: " + cr.RmsAmps.ToString("0.4", CultureInfo.InvariantCulture)
                + " | Peak A: " + cr.PeakAmps.ToString("0.4", CultureInfo.InvariantCulture));
            sb.AppendLine("Charge (mAh): " + cr.ChargeMilliAmpHours.ToString("0.5", CultureInfo.InvariantCulture)
                + " | Energy (mWh): " + cr.EnergyMilliWattHours.ToString("0.5", CultureInfo.InvariantCulture));
            sb.AppendLine("Inrush Peak A: " + cr.Inrush.PeakAmps.ToString("0.4", CultureInfo.InvariantCulture)
                + " | Steady A: " + cr.Inrush.SteadyStateAmps.ToString("0.4", CultureInfo.InvariantCulture)
                + " | Tau (ms): " + (cr.Inrush.TauSeconds * 1000.0).ToString("0.2", CultureInfo.InvariantCulture));

            if (battV > 3.3 && !hasDiv)
            {
                sb.AppendLine("\n=== Battery Safety Gate Blocked (LX-11.4) ===");
                sb.AppendLine("Battery > 3.3 V requires an external resistive divider + inline fuse.");
            }
            else
            {
                double dcir = BatteryMetrics.DcirOhm(new[] { battV, battV }, new[] { battV - 0.12, battV - 0.12 }, 1.5);
                OpenCircuitResult ocv = BatteryMetrics.OpenCircuitVoltage(new[] { battV, battV }, 1.0);
                sb.AppendLine("\n=== Battery Pulse DCIR (LX-11.4) ===");
                sb.AppendLine("DCIR (Ohm): " + dcir.ToString("0.4", CultureInfo.InvariantCulture)
                    + " | OCV: " + ocv.OcvVolts.ToString("0.3", CultureInfo.InvariantCulture)
                    + " V | SoC: LOCKED (uncalibrated)");
            }
            CurrentHealthOutput.Text = sb.ToString();
        }

        private void OnRunGoldenHealth(object sender, RoutedEventArgs e)
        {
            double fs = 20000.0;
            var golden = new List<FeatureSet>();
            var rng = new Random(11);
            for (int r = 0; r < 6; r++)
            {
                var sig = new double[1024];
                for (int i = 0; i < sig.Length; i++)
                    sig[i] = 1.0 * Math.Sin(2.0 * Math.PI * 1000.0 * i / fs) + 0.01 * (rng.NextDouble() - 0.5);
                golden.Add(FeatureExtractor.Compute(sig, fs));
            }
            Baseline b = HealthEvaluator.BuildBaseline("1kHz-gold", "Bench-DUT", "Health", golden);
            var faulty = new double[1024];
            for (int i = 0; i < faulty.Length; i++)
                faulty[i] = 1.0 * Math.Sin(2.0 * Math.PI * 1000.0 * i / fs) + 0.25 * Math.Sin(2.0 * Math.PI * 3000.0 * i / fs);
            FeatureSet fsFault = FeatureExtractor.Compute(faulty, fs);
            Verdict v = HealthEvaluator.Evaluate(b, fsFault);

            var sb = new StringBuilder();
            sb.AppendLine("=== Health Verdict (LX-03 Advisory) ===");
            sb.AppendLine("Status: " + v.Status + " | Score: " + v.Score.ToString("0.2", CultureInfo.InvariantCulture));
            sb.AppendLine("Summary: " + v.Summary);
            sb.AppendLine("Top Evidence:");
            for (int i = 0; i < v.Evidence.Count; i++)
            {
                Evidence ev = v.Evidence[i];
                sb.AppendLine("  - " + ev.Feature + ": val=" + ev.Value.ToString("0.4", CultureInfo.InvariantCulture)
                    + " " + ev.Unit + " (base=" + ev.BaselineMedian.ToString("0.4", CultureInfo.InvariantCulture)
                    + ", z=" + ev.RobustZ.ToString("0.2", CultureInfo.InvariantCulture) + ", " + ev.FeatureStatus + ")");
            }
            CurrentHealthOutput.Text = sb.ToString();
        }

        private void OnShowWiringSvg(object sender, RoutedEventArgs e)
        {
            WiringCard card = WiringCard.ShuntCurrentLab();
            CurrentHealthOutput.Text = "=== SVG Wiring Card (LX-04) ===\n" + card.ToSvg();
        }

        // ---------------- Tab 2: Audio, RF & Filter ----------------

        private void OnRunAudioAnalysis(object sender, RoutedEventArgs e)
        {
            double fs = 48000.0;
            var x = new double[48000];
            for (int i = 0; i < x.Length; i++)
                x[i] = 0.25 * Math.Sin(2.0 * Math.PI * 440.0 * i / fs);

            LoudnessResult lr = LoudnessMeter.AnalyzeMono(x, fs);
            double pitch = LoudnessMeter.EstimatePitchYinHz(x, fs);
            AudioRfOutput.Text = "=== Audio BS.1770 / YIN (LX-12) ===\n"
                + "Test signal: 440 Hz @ 0.25 FS, 48 kHz\n"
                + "Integrated Loudness: " + lr.IntegratedLufs.ToString("0.2", CultureInfo.InvariantCulture) + " LUFS\n"
                + "True Peak (4x OS):   " + lr.TruePeakDbtp.ToString("0.2", CultureInfo.InvariantCulture) + " dBTP\n"
                + "YIN Pitch Estimate:  " + pitch.ToString("0.2", CultureInfo.InvariantCulture) + " Hz\n";
        }

        private void OnRunRfTouchstone(object sender, RoutedEventArgs e)
        {
            TouchstoneNetwork net = TouchstoneFile.ParseText(TouchstoneInputBox.Text, "ui.s2p");
            var sb = new StringBuilder();
            sb.AppendLine("=== Touchstone RF-Lite (LX-13) ===");
            sb.AppendLine("Ports: " + net.PortCount + " | Z0: " + net.ReferenceOhms + " Ohm | Points: " + net.FreqHz.Length);
            for (int i = 0; i < net.FreqHz.Length; i++)
            {
                Complex64 s11 = net.S[i, 0, 0];
                Complex64 s21 = net.PortCount >= 2 ? net.S[i, 1, 0] : new Complex64(0, 0);
                double rl = RfMetrics.ReturnLossDb(s11);
                double vswr = RfMetrics.Vswr(s11);
                double il = RfMetrics.InsertionLossDb(s21);
                sb.AppendLine("f=" + (net.FreqHz[i] / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MHz | RL="
                    + rl.ToString("0.2", CultureInfo.InvariantCulture) + " dB | VSWR="
                    + vswr.ToString("0.2", CultureInfo.InvariantCulture) + " | IL="
                    + il.ToString("0.2", CultureInfo.InvariantCulture) + " dB");
            }
            AudioRfOutput.Text = sb.ToString();
        }

        private void OnRunFilterVerify(object sender, RoutedEventArgs e)
        {
            double fs = 20000.0;
            SosFilter sos = ClassicFilterDesign.Butterworth(4, 2000.0, fs, FilterPassType.LowPass);
            var x = new double[512];
            for (int i = 0; i < x.Length; i++)
                x[i] = Math.Sin(2.0 * Math.PI * 300.0 * i / fs) + 0.5 * Math.Sin(2.0 * Math.PI * 6000.0 * i / fs);
            double[] yRef = FilterVerifier.RunReference(sos, x);
            double[] yDut = sos.Apply(x);
            FilterVerificationResult rep = FilterVerifier.Compare(yRef, yDut, fs);
            string cCode = FilterCoefficientExporter.ExportSos(sos, new FilterExportOptions
            {
                Target = ExportTarget.CHeaderPlain,
                SymbolName = "lpf_4th"
            });
            AudioRfOutput.Text = "=== Filter Verification (LX-05) ===\n"
                + "Verdict: " + rep.Verdict + " | MaxAbsErr: " + rep.MaxAbsError.ToString("E2", CultureInfo.InvariantCulture)
                + " | RMSE: " + rep.Rmse.ToString("E2", CultureInfo.InvariantCulture)
                + "\n\n" + cCode;
        }

        // ---------------- Tab 3: Offline AI ----------------

        private void OnRunOfflineAi(object sender, RoutedEventArgs e)
        {
            int nPer;
            if (!int.TryParse(AiTrainNBox.Text, out nPer) || nPer < 4) nPer = 15;
            double[] vec = ParseCsv3(AiVectorBox.Text);

            int n = nPer * 2;
            var x = new double[n, 3];
            var healthy = new double[nPer, 3];
            var y = new int[n];
            var labels = new string[n];
            var rng = new Random(42);
            for (int i = 0; i < nPer; i++)
            {
                healthy[i, 0] = x[i, 0] = 1.0 + 0.1 * (rng.NextDouble() - 0.5);
                healthy[i, 1] = x[i, 1] = 2.0 + 0.1 * (rng.NextDouble() - 0.5);
                healthy[i, 2] = x[i, 2] = 0.05 + 0.02 * (rng.NextDouble() - 0.5);
                y[i] = 0; labels[i] = "healthy";

                int j = nPer + i;
                x[j, 0] = 3.2 + 0.15 * (rng.NextDouble() - 0.5);
                x[j, 1] = 5.1 + 0.15 * (rng.NextDouble() - 0.5);
                x[j, 2] = 0.45 + 0.04 * (rng.NextDouble() - 0.5);
                y[j] = 1; labels[j] = "fault";
            }

            string[] fNames = { "rms", "vpp", "thd" };
            string[] fUnits = { "V", "V", "%" };
            PcaModel pca = PcaModel.Fit(healthy, 2, fNames, fUnits);
            MahalanobisModel mah = MahalanobisModel.Fit(healthy, fNames, fUnits);
            KnnModel knn = KnnModel.Fit(x, labels, Math.Min(5, n), fNames, fUnits);
            LogisticRegressionModel lr = LogisticRegressionModel.Fit(x, y, 0.05, 80, fNames, fUnits);
            CvResult cv = ModelEvaluator.StratifiedKFoldBinary(
                (xt, yt) => LogisticRegressionModel.Fit(xt, yt, 0.05, 80, fNames, fUnits), x, y, Math.Min(5, nPer), 42);

            Diagnosis dPca = pca.PredictVector(vec);
            Diagnosis dMah = mah.PredictVector(vec);
            Diagnosis dKnn = knn.PredictVector(vec);
            Diagnosis dLr = lr.PredictVector(vec);

            var sb = new StringBuilder();
            sb.AppendLine("=== Offline AI Advisory Diagnostics (LX-20) ===");
            sb.AppendLine("PCA SHA-256: " + pca.Card.DataFingerprintSha256);
            sb.AppendLine("LogReg 5-Fold CV Accuracy: " + (cv.MeanAccuracy * 100.0).ToString("0.1", CultureInfo.InvariantCulture)
                + "% | AUC: " + cv.MeanAuc.ToString("0.3", CultureInfo.InvariantCulture));
            sb.AppendLine("PCA:          " + dPca.Status + " | " + dPca.Label + " | T2=" + dPca.AnomalyScore.ToString("0.##"));
            sb.AppendLine("Mahalanobis:  " + dMah.Status + " | " + dMah.Label + " | d=" + dMah.AnomalyScore.ToString("0.##"));
            sb.AppendLine("k-NN (k=5):   " + dKnn.Status + " | " + dKnn.Label + " | conf=" + dKnn.Confidence.ToString("0.2"));
            sb.AppendLine("LogisticReg:  " + dLr.Status + " | " + dLr.Label + " | P(fault)=" + dLr.AnomalyScore.ToString("0.3"));
            AiOutput.Text = sb.ToString();
        }

        private void OnRunAiHonestyTest(object sender, RoutedEventArgs e)
        {
            var tiny = new double[4, 2] { { 1, 2 }, { 1.1, 2.1 }, { 0.9, 1.9 }, { 1.05, 1.95 } };
            PcaModel m = PcaModel.Fit(tiny, 1);
            Diagnosis d = m.PredictVector(new[] { 1.0, 2.0 });
            AiOutput.Text = "=== Honesty Guard (n=4 < 10) ===\nStatus: " + d.Status + "\nLabel:  " + d.Label + "\nNote:   " + d.Note;
        }

        private static double[] ParseCsv3(string text)
        {
            string[] parts = (text ?? "").Split(',');
            var v = new double[3];
            for (int i = 0; i < 3; i++)
            {
                double val;
                if (i < parts.Length && double.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out val))
                    v[i] = val;
            }
            return v;
        }

        // ---------------- Tab 4: Lab Guide & Assistant ----------------

        private async void OnRunAssistant(object sender, RoutedEventArgs e)
        {
            var state = new ScopeState
            {
                SampleRateHz = 2000000.0,
                CaptureSampleCount = 1024,
                LinkUtilizationFraction = 0.92,
                Channels = new[] { new ScopeChannelState { ChannelNumber = 1, Enabled = true, VDiv = 0.5, ClippedFraction = 0.01 } }
            };
            var req = new AssistantRequest
            {
                LabContext = "Bench Diagnostic",
                UserQuestion = AssistantPromptBox.Text,
                UntrustedDeviceString = "DEV_ID_01"
            };

            IAssistantProvider provider;
            if (LlmConsentCheck.IsChecked == true && !string.IsNullOrWhiteSpace(LlmKeyBox.Password))
                provider = new HttpLlmProvider(LlmEndpointBox.Text, LlmKeyBox.Password) { UserConsented = true };
            else
                provider = new OfflineGuideProvider();

            using (provider)
            {
                AssistantResponse resp = await provider.AskAsync(req, state, CancellationToken.None);
                var sb = new StringBuilder();
                sb.AppendLine("Provider: " + provider.Name + " | UsedFallback=" + resp.UsedFallback);
                sb.AppendLine(resp.Text);
                for (int i = 0; i < resp.Actions.Length; i++)
                {
                    ProposedAction a = resp.Actions[i];
                    sb.AppendLine("Action: " + a.Kind + " | Risk=" + a.Risk + " | Rejected=" + a.RejectedBySafety);
                }
                AssistantOutput.Text = sb.ToString();
            }
        }

        private void OnWizardNext(object sender, RoutedEventArgs e)
        {
            double battV;
            if (!double.TryParse(BattVoltsBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out battV)) battV = 3.7;
            var st = new ScopeState
            {
                IsBatteryLab = true,
                BatteryVolts = battV,
                HasDividerAndFuse = DividerFuseCheck.IsChecked == true,
                CaptureSampleCount = 1024,
                Channels = new[] { new ScopeChannelState { ChannelNumber = 1, Enabled = true, ClippedFraction = 0.0 } }
            };
            if (!_wizard.TryAdvance(st))
                MessageBox.Show("Step condition not satisfied! Check divider/fuse safety on Tab 1.", "Wizard Gate", MessageBoxButton.OK, MessageBoxImage.Warning);
            UpdateWizardText();
        }

        private void OnWizardReset(object sender, RoutedEventArgs e)
        {
            _wizard = LabWizards.CreateBatterySafetyWizard();
            UpdateWizardText();
        }

        private void UpdateWizardText()
        {
            WizardStep cur = _wizard.CurrentStep;
            WizardStepText.Text = cur != null
                ? ("Step " + cur.StepNumber + ": " + cur.Title + "\n" + cur.Instruction
                   + (string.IsNullOrEmpty(cur.SafetyWarning) ? "" : ("\nWARNING: " + cur.SafetyWarning)))
                : "Wizard complete.";
        }

        // ---------------- Tab 5: Robotics 2D/3D & PID ----------------

        private void OnRobotSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded) return;
            UpdateRobotPreview();
        }

        private void OnRobotRendererToggle(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            bool is3D = View3DRadio.IsChecked == true;
            Robot2DCanvas.Visibility = is3D ? Visibility.Collapsed : Visibility.Visible;
            Robot3DViewport.Visibility = is3D ? Visibility.Visible : Visibility.Collapsed;
            UpdateRobotPreview();
        }

        private IRobotSceneRenderer ActiveRobotRenderer()
        {
            return View3DRadio.IsChecked == true ? (IRobotSceneRenderer)_robot3D : _robot2D;
        }

        private void UpdateRobotPreview()
        {
            double l1 = 0.30, l2 = 0.25;
            double tx = RobotXSlider.Value;
            double ty = RobotYSlider.Value;
            RobotTargetLabel.Text = "Target X=" + tx.ToString("0.00", CultureInfo.InvariantCulture)
                + " m, Y=" + ty.ToString("0.00", CultureInfo.InvariantCulture) + " m";

            IRobotSceneRenderer r = ActiveRobotRenderer();
            r.SetLinkLengths(new[] { l1, l2 });
            r.DrawWorkspace(KinematicsEngine2Link.SampleWorkspaceBoundary(l1, l2));
            r.DrawCartesianTarget(tx, ty);

            IkResult2Link ik = KinematicsEngine2Link.TryIk(l1, l2, tx, ty, true);
            if (!ik.Reachable)
            {
                RobotOutput.Text = "IK: Unreachable -> " + ik.Reason;
                r.Invalidate();
                return;
            }

            double[] targetDeg = { ik.Solution.Theta1 * 180.0 / Math.PI, ik.Solution.Theta2 * 180.0 / Math.PI };
            double[] curDeg = { _curJointsRad[0] * 180.0 / Math.PI, _curJointsRad[1] * 180.0 / Math.PI };
            SafetyCheckResult safe = _robotSafety.CheckJointCommand(targetDeg, curDeg, 1.0);
            if (!safe.Allowed)
            {
                RobotOutput.Text = "SAFETY BLOCKED: " + safe.Reason;
                r.Invalidate();
                return;
            }

            _curJointsRad = new[] { ik.Solution.Theta1, ik.Solution.Theta2 };
            r.UpdateJoints(_curJointsRad);
            r.Invalidate();
            RobotOutput.Text = "FK/IK OK: q1=" + targetDeg[0].ToString("0.1", CultureInfo.InvariantCulture)
                + " deg, q2=" + targetDeg[1].ToString("0.1", CultureInfo.InvariantCulture) + " deg"
                + (ik.IsSingular ? "\nWARNING: Near kinematic singularity!" : "");
        }

        private void OnRunRoboticsPid(object sender, RoutedEventArgs e)
        {
            double l1 = 0.30, l2 = 0.25;
            Point2D start = KinematicsEngine2Link.Fk(l1, l2, _curJointsRad[0], _curJointsRad[1]);
            Point2D goal = new Point2D(RobotXSlider.Value, RobotYSlider.Value);
            var pathPts = new List<Point2D>();
            try
            {
                JointTrajectory[] trajs = CartesianTrajectory.Generate2Link(l1, l2, new[] { start, goal }, 0.25, 0.02);
                for (int i = 0; i < trajs[0].Position.Length; i++)
                    pathPts.Add(KinematicsEngine2Link.Fk(l1, l2, trajs[0].Position[i], trajs[1].Position[i]));
                ActiveRobotRenderer().DrawTrajectory(pathPts);
                ActiveRobotRenderer().Invalidate();
            }
            catch (Exception ex)
            {
                RobotOutput.Text = "Trajectory blocked: " + ex.Message;
                return;
            }

            var plant = new SecondOrderPlant { NaturalFreqRadS = 12.0, DampingRatio = 0.7 };
            var pid = new PidController { Kp = 1.6, Ki = 8.0, Kd = 0.25, DerivativeFilterN = 20.0, UMin = -5.0, UMax = 5.0 };
            double dt = 0.005;
            var yTrace = new double[600];
            for (int i = 0; i < yTrace.Length; i++)
                yTrace[i] = plant.Step(pid.Update(1.0, plant.Y, dt), dt);
            StepResponse sr = StepMetrics.Analyze(yTrace, dt, 1.0);

            RobotOutput.Text = "Cartesian points: " + pathPts.Count
                + "\nPID 2nd-Order Step Response (Host bw <= ~50 Hz):\n"
                + "  RiseTime:   " + (sr.RiseTime * 1000.0).ToString("0.1", CultureInfo.InvariantCulture) + " ms\n"
                + "  Overshoot:  " + sr.OvershootPct.ToString("0.2", CultureInfo.InvariantCulture) + " %\n"
                + "  Settling2%: " + (sr.SettlingTime2Pct * 1000.0).ToString("0.1", CultureInfo.InvariantCulture) + " ms\n"
                + "  SS Error:   " + sr.SteadyStateError.ToString("0.4", CultureInfo.InvariantCulture);
        }

        private void OnRobotEStop(object sender, RoutedEventArgs e)
        {
            _robotSafety.TriggerEStop();
            RobotOutput.Text = "E-STOP ACTIVE — all joint outputs forced to zero.";
        }

        private void OnRobotClearEStop(object sender, RoutedEventArgs e)
        {
            _robotSafety.ClearEStop();
            UpdateRobotPreview();
        }

        // ---------------- Tab 6: Pipeline Drag & Drop (LX-06) ----------------

        private void OnPaletteMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && sender is FrameworkElement el && el.Tag is string kind)
                DragDrop.DoDragDrop(el, kind, DragDropEffects.Copy);
        }

        private void OnPipelineCanvasDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.StringFormat) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnPipelineCanvasDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.StringFormat)) return;
            string kind = e.Data.GetData(DataFormats.StringFormat) as string;
            Point pos = e.GetPosition(PipelineCanvas);
            AddPipelineNode(kind, pos.X, pos.Y);
        }

        private void AddPipelineNode(string kind, double x, double y)
        {
            _nodeSeq++;
            string id = "n" + _nodeSeq;
            PipelineNode node;
            if (kind == "Source")
            {
                var s = new SignalSourceNode { Id = id, Label = "Source #" + _nodeSeq, SampleRateHz = 10000.0 };
                var sig = new double[512];
                for (int i = 0; i < sig.Length; i++)
                    sig[i] = Math.Sin(2.0 * Math.PI * 100.0 * i / 10000.0) + 0.6 * Math.Sin(2.0 * Math.PI * 3500.0 * i / 10000.0);
                s.SignalSamples = sig;
                node = s;
            }
            else if (kind == "LowPassFilter")
                node = new LowPassFilterNode { Id = id, Label = "LPF 500Hz #" + _nodeSeq, CutoffHz = 500.0, Order = 4 };
            else if (kind == "FeatureExtractor")
                node = new FeatureExtractNode { Id = id, Label = "Features #" + _nodeSeq };
            else
                node = new ChartSinkNode { Id = id, Label = "ChartSink #" + _nodeSeq };

            node.X = x;
            node.Y = y;
            _pipeline.Nodes.Add(node);
            RedrawPipelineCanvas();
        }

        private void RedrawPipelineCanvas()
        {
            PipelineCanvas.Children.Clear();
            var byId = new Dictionary<string, PipelineNode>(StringComparer.Ordinal);
            for (int i = 0; i < _pipeline.Nodes.Count; i++) byId[_pipeline.Nodes[i].Id] = _pipeline.Nodes[i];

            for (int i = 0; i < _pipeline.Edges.Count; i++)
            {
                PipelineEdge ed = _pipeline.Edges[i];
                PipelineNode a, b;
                if (byId.TryGetValue(ed.SourceId, out a) && byId.TryGetValue(ed.TargetId, out b))
                {
                    PipelineCanvas.Children.Add(new Line
                    {
                        X1 = a.X + 75, Y1 = a.Y + 20, X2 = b.X + 75, Y2 = b.Y + 20,
                        Stroke = Brushes.DimGray, StrokeThickness = 2
                    });
                }
            }

            for (int i = 0; i < _pipeline.Nodes.Count; i++)
            {
                PipelineNode n = _pipeline.Nodes[i];
                var box = new Border
                {
                    Width = 150, Height = 40,
                    Background = Brushes.White, BorderBrush = Brushes.SteelBlue, BorderThickness = new Thickness(1.5),
                    CornerRadius = new CornerRadius(4),
                    Child = new TextBlock
                    {
                        Text = n.Label,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        FontWeight = FontWeights.SemiBold
                    }
                };
                Canvas.SetLeft(box, n.X);
                Canvas.SetTop(box, n.Y);
                PipelineCanvas.Children.Add(box);
            }
        }

        private async void OnRunPipeline(object sender, RoutedEventArgs e)
        {
            if (_pipeline.Nodes.Count == 0)
            {
                AddPipelineNode("Source", 30, 40);
                AddPipelineNode("LowPassFilter", 220, 40);
                AddPipelineNode("FeatureExtractor", 410, 40);
                AddPipelineNode("ChartSink", 600, 40);
            }
            _pipeline.Edges.Clear();
            for (int i = 0; i < _pipeline.Nodes.Count - 1; i++)
                _pipeline.Edges.Add(new PipelineEdge { SourceId = _pipeline.Nodes[i].Id, TargetId = _pipeline.Nodes[i + 1].Id });
            RedrawPipelineCanvas();

            try
            {
                Dictionary<string, NodeData> res = await _pipeline.ExecuteAsync(CancellationToken.None);
                var sb = new StringBuilder();
                sb.AppendLine("Pipeline executed " + res.Count + " nodes.");
                foreach (KeyValuePair<string, NodeData> kv in res)
                {
                    sb.Append("  - ").Append(kv.Key).Append(": samples=").Append(kv.Value.Samples.Length);
                    if (kv.Value.Features != null)
                        sb.Append(", rms=").Append(kv.Value.Features.GetValueOrNaN("rms").ToString("0.4", CultureInfo.InvariantCulture));
                    sb.AppendLine();
                }
                PipelineOutput.Text = sb.ToString();
            }
            catch (Exception ex)
            {
                PipelineOutput.Text = "Pipeline error: " + ex.Message;
            }
        }

        private void OnTestPipelineCycle(object sender, RoutedEventArgs e)
        {
            var g = new PipelineGraph();
            g.Nodes.Add(new SignalSourceNode { Id = "A", Label = "A" });
            g.Nodes.Add(new LowPassFilterNode { Id = "B", Label = "B" });
            g.Edges.Add(new PipelineEdge { SourceId = "A", TargetId = "B" });
            g.Edges.Add(new PipelineEdge { SourceId = "B", TargetId = "A" });
            try
            {
                g.TopologicalSort();
            }
            catch (InvalidOperationException ex)
            {
                PipelineOutput.Text = "Cycle guard PASSED:\n" + ex.Message;
            }
        }

        private void OnClearPipeline(object sender, RoutedEventArgs e)
        {
            _pipeline.Nodes.Clear();
            _pipeline.Edges.Clear();
            RedrawPipelineCanvas();
            PipelineOutput.Text = "";
        }
    }
}
