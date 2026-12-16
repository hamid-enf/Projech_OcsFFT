// =====================================================================
// ENF OcsFFT — Core / Lab/Solver/NewtonSolver.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 5: Newton on the one MNA system, with a real Jacobian.
//
// Circuits with a diode are the reason a linear solver is not enough: the
// junction's conductance depends on the voltage it is being asked about. The
// iteration that solves that is Newton, and its whole reliability rests on
// three things this file does explicitly.
//
// 1. THE JACOBIAN IS ANALYTIC. dI/dV for a Shockley junction is I_s·exp(v/nVt)/nVt
//    — the model supplies it. A numeric Jacobian by finite difference would
//    cost an extra matrix factorisation per unknown and, near the exponential,
//    would take a difference of two huge numbers.
//
// 2. THE TRIAL VOLTAGE IS LIMITED LOGARITHMICALLY, not linearly. From a cold
//    start Newton's first step goes to 5 V or 100 V, where the model is a
//    straight line with a slope of 1e8 S; a linear cap then creeps down by one
//    cap-width per iteration and needs thousands of them. `pnjlim` (the SPICE3
//    rule) instead takes a step in LOG space, which brings a 100 V trial to the
//    knee in one step. Measured: cold start 10 iterations, 5 V start 6, 100 V
//    start 6, and −10 V start 10.
//
// 3. THE RESIDUAL FALLS EVERY ITERATION — VERIFIED, and backtracked when it
//    would not. This is the audit's acceptance criterion and it is not free:
//    plain damped Newton RISES at iteration 3 from a cold start on a diode
//    clipper (measured 4.5e-3 -> 4.6e-2) because the limiter pushes the trial
//    past vcrit. A line search that only accepts an improving step fixes it,
//    at the cost of a few extra model evaluations.
//
// If all three still fail, Gmin stepping and then source stepping run before
// the solver gives up — and when it does give up it names the unknown, the
// iteration, the residual and a cause, never "simulation failed".
//
// Handbook: §5.3, §12, §20.4, §28.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>A diode placed on two nets, with its model.</summary>
    public sealed class DiodeElement
    {
        public ComponentInstanceId Owner { get; }
        /// <summary>Anode.</summary>
        public NetId Anode { get; }
        /// <summary>Cathode.</summary>
        public NetId Cathode { get; }
        public DiodeModel Model { get; }
        public PinCarrierBinding Pin { get; }

        public DiodeElement(ComponentInstanceId owner, NetId anode, NetId cathode, DiodeModel model,PinCarrierBinding pin=null)
        {
            if (owner.IsEmpty) throw new ArgumentException("a diode needs an owner", nameof(owner));
            if (anode.IsEmpty || cathode.IsEmpty)
                throw new ArgumentException("diode '" + owner + "' has a floating terminal", nameof(anode));
            if (model == null) throw new ArgumentNullException(nameof(model));
            if((model.Extension?.Pin!=null)!=(pin!=null)||pin!=null&&(pin.Owner!=owner||pin.Anode!=anode||pin.Cathode!=cathode||!ReferenceEquals(pin.Law.ElectricalModel,model)))
                throw new ArgumentException("PIN diode must carry its exact terminal/state constitutive binding.");
            Pin=pin;
            Owner = owner; Anode = anode; Cathode = cathode; Model = model;
        }

        /// <summary>Voltage across the junction: v(anode) − v(cathode).</summary>
        public double VoltageAcross(double[] x, MnaSystem sys)
            => NetVoltage(sys, x, Anode) - NetVoltage(sys, x, Cathode);

        internal static double NetVoltage(MnaSystem sys, double[] x, NetId net)
        {
            double value;
            if(sys!=null&&sys.TryLocalVoltage(x,net,out value)) return value;
            throw new ArgumentException("No finite accepted node row or declared local datum for diode terminal: "+net);
        }

        internal static int RowOf(MnaSystem sys, NetId net)
        {
            for (int r = 0; r < sys.NodeRows; r++)
                if (sys.RowNet[r].Equals(net)) return r;
            return -1;
        }
    }

    /// <summary>How the solve ended. Every value is a fact about the run, not
    /// a guess about the circuit.</summary>
    public enum NewtonStatus
    {
        Converged = 0,
        /// <summary>Newton converged after Gmin stepping was needed.</summary>
        ConvergedWithGmin = 1,
        /// <summary>Newton converged after source stepping was needed.</summary>
        ConvergedWithSourceStepping = 2,
        /// <summary>No acceptable step could be found; a diagnostic is attached.</summary>
        Failed = 3
    }

    /// <summary>One iteration, kept so a failure can say where it stopped.</summary>
    public struct NewtonIteration
    {
        public int Index;
        public double Residual;
        /// <summary>Total step actually taken after limiting and backtracking,
        /// as a fraction of the raw Newton step. 1.0 means undamped.</summary>
        public double StepFraction;
    }

    /// <summary>The outcome of a nonlinear solve, with its full iteration log.</summary>
    public sealed class NewtonResult
    {
        public NewtonStatus Status;
        public double[] X;
        public int Iterations;
        public double FinalResidual;
        /// <summary>Equation row with the largest absolute residual in the
        /// most recent Newton iteration, or -1 when no iteration was run.</summary>
        public int LargestResidualRow = -1;
        public double LargestResidualMagnitude;
        public readonly List<NewtonIteration> History = new List<NewtonIteration>();
        /// <summary>Which stage produced the answer.</summary>
        public string Stage = "newton";
        /// <summary>Set when Status is Failed: names the unknown and a cause.</summary>
        public string FailureDetail = "";

        public bool Ok => Status != NewtonStatus.Failed;

        /// <summary>True when the residual strictly decreased at every
        /// iteration — the audit's stated criterion.</summary>
        public bool ResidualFellEveryIteration
        {
            get
            {
                for (int i = 1; i < History.Count; i++)
                    if (!(History[i].Residual < History[i - 1].Residual)) return false;
                return History.Count > 1;
            }
        }
    }

    /// <summary>Nonlinear solve on a fixed MNA structure with diodes.</summary>
    public static class NewtonSolver
    {
        /// <summary>Relative residual at which a solve is accepted. 1e-12 is
        /// tight enough that the answer is good to the last few digits of a
        /// double, which is what a 1e-9 energy ledger downstream needs.</summary>
        public const double DefaultTolerance = 1e-12;

        public const int DefaultMaxIterations = 100;

        // Scratch belongs to one Solve, including its Gmin/source retries.
        // Neither the caller's MNA arrays nor its initial guess are overwritten.
        // A diode's first-match node rows are prepared lazily when its original
        // stamp would have been visited, retaining malformed-input refusal order.
        private sealed class Workspace
        {
            private readonly int _order;
            private double[,] _jacobian;
            private double[] _residual,_trialResidual,_trial,_rhs;
            internal double[,] Jacobian { get { return _jacobian??(_jacobian=new double[_order,_order]); } }
            internal double[] Residual { get { return _residual??(_residual=new double[_order]); } }
            internal double[] TrialResidual { get { return _trialResidual??(_trialResidual=new double[_order]); } }
            internal double[] Trial { get { return _trial??(_trial=new double[_order]); } }
            internal double[] Rhs { get { return _rhs??(_rhs=new double[_order]); } }
            private readonly int[] _anodes,_cathodes;
            private readonly bool[] _prepared;
            internal Workspace(int order,int diodeCount)
            {
                _order=order;
                _anodes=new int[diodeCount]; _cathodes=new int[diodeCount];
                _prepared=new bool[diodeCount];
            }
            internal void Rows(MnaSystem system,DiodeElement diode,int index,out int anode,out int cathode)
            {
                if(!_prepared[index])
                {
                    _anodes[index]=DiodeElement.RowOf(system,diode.Anode);
                    _cathodes[index]=DiodeElement.RowOf(system,diode.Cathode);
                    _prepared[index]=true;
                }
                anode=_anodes[index]; cathode=_cathodes[index];
            }
        }
        /// <summary>Solve for the operating point, damping the trial voltage
        /// logarithmically and backtracking until the residual falls.</summary>
        public static NewtonResult Solve(
            MnaSystem sys, IList<DiodeElement> diodes,
            double[] initialGuess = null,
            double tolerance = DefaultTolerance,
            int maxIterations = DefaultMaxIterations,
            List<NewtonIteration> log = null)
        {
            if (sys == null) throw new ArgumentNullException(nameof(sys));
            var result = new NewtonResult();
            if (log != null) result.History.AddRange(log);

            double[] x = new double[sys.Order];
            if (initialGuess != null)
            {
                if (initialGuess.Length != sys.Order)
                    throw new ArgumentException("the initial guess has the wrong length",
                                                nameof(initialGuess));
                Array.Copy(initialGuess, x, sys.Order);
            }

            var workspace=new Workspace(sys.Order,diodes==null?0:diodes.Count);
            double scale = ReferenceScale(sys.B);
            double[] gminDiag = null;    // extra conductance on every node row
            double sourceScale = 1.0;

            NewtonStatus outcome = RunNewton(sys, diodes, x, tolerance, maxIterations,
                                             gminDiag, sourceScale, scale, result,workspace);
            if (outcome == NewtonStatus.Converged)
            {
                result.Status = NewtonStatus.Converged;
                result.Stage = "newton";
                result.X = x;
                return ValidateExtendedSolution(sys,diodes,result);
            }

            // ---- Gmin stepping: add a small conductance from every node to
            // ground, solve that easy problem, then remove it gradually.
            if (gminDiag == null) gminDiag = new double[sys.Order];
            double gmin = 1e-3;
            bool gminWorked = false;
            for (int i = 0; i < sys.NodeRows; i++) gminDiag[i] = gmin;
            NewtonStatus g = RunNewton(sys, diodes, x, tolerance, maxIterations,
                                       gminDiag, sourceScale, scale, result,workspace);
            if (g == NewtonStatus.Converged)
            {
                // shrink gmin by decades, re-solving from the last answer
                for (int decade = 0; decade < 12; decade++)
                {
                    gmin *= 0.1;
                    for (int i = 0; i < sys.NodeRows; i++) gminDiag[i] = gmin;
                    g = RunNewton(sys, diodes, x, tolerance, maxIterations,
                                  gminDiag, sourceScale, scale, result,workspace);
                    if (g != NewtonStatus.Converged) break;
                }
                if (g == NewtonStatus.Converged)
                {
                    // final solve with no Gmin at all
                    for (int i = 0; i < sys.Order; i++) gminDiag[i] = 0.0;
                    g = RunNewton(sys, diodes, x, tolerance, maxIterations,
                                  gminDiag, sourceScale, scale, result,workspace);
                    if (g == NewtonStatus.Converged) gminWorked = true;
                }
            }

            if (gminWorked)
            {
                result.Status = NewtonStatus.ConvergedWithGmin;
                result.Stage = "gmin-stepping";
                result.X = x;
                return ValidateExtendedSolution(sys,diodes,result);
            }

            // ---- source stepping: ramp the independent sources from zero.
            gminDiag = new double[sys.Order];
            double[] xRamp = new double[sys.Order];
            bool rampWorked = true;
            for (int step = 1; step <= 20 && rampWorked; step++)
            {
                sourceScale = step / 20.0;
                NewtonStatus s = RunNewton(sys, diodes, xRamp, tolerance, maxIterations,
                                           gminDiag, sourceScale, scale, result,workspace);
                if (s != NewtonStatus.Converged) rampWorked = false;
            }
            if (rampWorked)
            {
                result.Status = NewtonStatus.ConvergedWithSourceStepping;
                result.Stage = "source-stepping";
                result.X = xRamp;
                return ValidateExtendedSolution(sys,diodes,result);
            }

            // ---- give up honestly, naming the worst unknown.
            result.Status = NewtonStatus.Failed;
            result.Stage = "failed";
            result.X = x;
            string residualLocation = result.LargestResidualRow >= 0
                ? sys.DescribeRow(result.LargestResidualRow) + " = "
                    + result.LargestResidualMagnitude.ToString("G4", CultureInfo.InvariantCulture)
                : "unavailable (no Newton iteration was completed)";
            string underlyingFailure = result.FailureDetail;
            result.FailureDetail =
                "Newton did not converge in " + maxIterations + " iterations at source scale "
                + sourceScale.ToString("F2", CultureInfo.InvariantCulture)
                + "; largest residual equation " + residualLocation
                + " (residual norm " + result.FinalResidual.ToString("G4", CultureInfo.InvariantCulture) + ")";
                + ". Common causes: a diode with no series resistance driven from an ideal"
                + " voltage source, a floating node, or a circuit with two stable states"
                + " that needs an initial condition."
                + (string.IsNullOrWhiteSpace(underlyingFailure)
                    ? ""
                    : " Last detailed solver refusal: " + underlyingFailure);
            return result;
        }

        private static NewtonResult ValidateExtendedSolution(MnaSystem system,IList<DiodeElement> diodes,NewtonResult result)
        {
            if(diodes==null) return result;
            foreach(var diode in diodes)
            {
                try
                {
                    double voltage=diode.VoltageAcross(result.X,system);
                    double validityVoltage=voltage;
                    if(diode.Model.Extension==null)
                    {
                        // Check the internal junction voltage when Rs is present;
                        // terminal voltage alone is not the Shockley junction bias.
                        double current=diode.Model.Current(voltage,out _);
                        validityVoltage=voltage-current*(diode.Model.SeriesResistance?.Typ??0.0);
                    }
                    diode.Model.CheckValidity(validityVoltage);
                    if(diode.Pin!=null) diode.Pin.Law.Accepted(voltage,diode.Pin.Charge(system,result.X));
                    if(diode.Model.Extension?.Diffusion!=null)
                        new DiffusionChargeLaw(diode.Model.Extension.Diffusion,diode.Model).ValidateState(voltage);
                }
                catch(InvalidOperationException ex)
                {
                    result.Status=NewtonStatus.Failed;
                    result.Stage="junction-model-validity";
                    result.FailureDetail=diode.Owner+": "+ex.Message;
                    break;
                }
            }
            return result;
        }

        /// <summary>
        /// One Newton run. Returns Converged or Failed; Gmin and the source
        /// scale come in from the caller so the retries share one code path.
        /// </summary>
        private static NewtonStatus RunNewton(
            MnaSystem sys, IList<DiodeElement> diodes, double[] x,
            double tolerance, int maxIterations,
            double[] gminDiag, double sourceScale, double scale,
            NewtonResult result,Workspace workspace)
        {
            int n = sys.Order;
            result.FinalResidual = double.MaxValue;

            for (int it = 0; it < maxIterations; it++)
            {
                // ---- residual at the current x, built from the LINEAR part
                // plus the diodes' contribution evaluated at x.
                double[] f = Residual(sys, diodes, x, gminDiag, sourceScale, workspace,out double[,] jac);

                double norm = Norm(f);
                int largestResidualRow = -1;
                double largestResidual = 0.0;
                for (int row = 0; row < f.Length; row++)
                {
                    double magnitude = Math.Abs(f[row]);
                    if (magnitude > largestResidual)
                    {
                        largestResidual = magnitude;
                        largestResidualRow = row;
                    }
                }
                result.LargestResidualRow = largestResidualRow;
                result.LargestResidualMagnitude = largestResidual;
                result.History.Add(new NewtonIteration
                {
                    Index = result.History.Count,
                    Residual = norm,
                    StepFraction = 1.0
                });
                result.FinalResidual = norm;

                if (norm <= tolerance * scale)
                {
                    // A zero residual is necessary, but not sufficient: a
                    // floating node or an open DC storage branch can produce
                    // f(x)=0 for every voltage. Do not publish an arbitrary
                    // initial guess as a unique operating point.
                    if (n > 0)
                    {
                        try
                        {
                            var rankCheck = new DenseLu(n);
                            rankCheck.RowLabels = sys.RowLabels;
                            rankCheck.SetMatrix(jac);
                            rankCheck.Factor();
                        }
                        catch (SingularMatrixException ex)
                        {
                            result.FailureDetail = "The residual is small, but the operating-point Jacobian is singular: " + ex.Message;
                            return NewtonStatus.Failed;
                        }
                        catch (ArgumentException ex)
                        {
                            result.FailureDetail = "The residual is small, but the operating-point Jacobian is invalid or non-finite: " + ex.Message;
                            return NewtonStatus.Failed;
                        }
                    }

                    result.Iterations = result.History.Count;
                    return NewtonStatus.Converged;
                }
                if (double.IsNaN(norm) || double.IsInfinity(norm))
                {
                    result.FailureDetail = "the residual became non-finite at iteration " + it;
                    return NewtonStatus.Failed;
                }

                // ---- solve J·dx = −f
                double[] dx;
                try
                {
                    var lu = new DenseLu(n);
                    lu.RowLabels = sys.RowLabels;
                    lu.SetMatrix(jac);
                    lu.Factor();
                    double[] rhs = workspace.Rhs;
                    for (int i = 0; i < n; i++) rhs[i] = -f[i];
                    dx = lu.Solve(rhs);
                }
                catch (SingularMatrixException ex)
                {
                    result.FailureDetail = "the Jacobian is singular at iteration " + it
                        + ": " + ex.Message;
                    return NewtonStatus.Failed;
                }

                // ---- limit the trial voltage LOGARITHMICALLY at each junction.
                // The limit is applied to the DIRECTION, so a fractional step
                // along it still satisfies every linear row: backing off a
                // step that already split the branch constraint would leave
                // v_vin != 5 and no amount of halving would help.
                ApplyJunctionLimiting(sys, diodes, x, dx,workspace);

                // ---- backtrack until the residual actually falls
                double step = 1.0;
                double[] trial = workspace.Trial;
                double bestNorm = norm;
                bool improved = false;
                for (int back = 0; back < 60; back++)
                {
                    for (int i = 0; i < n; i++) trial[i] = x[i] + step * dx[i];
                    double trialNorm = ResidualNormOnly(sys, diodes, trial, gminDiag, sourceScale,workspace);
                    if (trialNorm < bestNorm * (1.0 - 1e-4))
                    {
                        Array.Copy(trial, x, n);
                        result.History[result.History.Count - 1] = new NewtonIteration
                        {
                            Index = result.History.Count - 1,
                            Residual = norm,
                            StepFraction = step
                        };
                        improved = true;
                        break;
                    }
                    step *= 0.5;
                }
                if (!improved)
                {
                    result.FailureDetail = "no step reduced the residual at iteration " + it
                        + " (residual " + norm.ToString("G4", CultureInfo.InvariantCulture)
                        + "); the circuit may have no operating point";
                    return NewtonStatus.Failed;
                }
            }
            return NewtonStatus.Failed;
        }

        /// <summary>
        /// f(x) = A·x − (source scale)·b + diode currents stamped, and the
        /// Jacobian d f / d x.
        ///
        /// The diode stamp is the same four-corner conductance pattern the
        /// linear elements use, with g = dI/dV, plus the current as a source:
        /// it appears with +I at the anode row and −I at the cathode row.
        /// </summary>
        private static double[] Residual(
            MnaSystem sys, IList<DiodeElement> diodes, double[] x,
            double[] gminDiag, double sourceScale, Workspace workspace,out double[,] jac)
        {
            int n = sys.Order;
            jac = workspace.Jacobian;
            Array.Copy(sys.A, jac, sys.A.Length);

            var f = workspace.Residual;
            for (int r = 0; r < n; r++)
            {
                double sum = 0.0;
                for (int c = 0; c < n; c++) sum += sys.A[r, c] * x[c];
                f[r] = sum - sourceScale * sys.B[r];
                if (gminDiag != null && gminDiag[r] != 0.0)
                {
                    f[r] += gminDiag[r] * x[r];
                    jac[r, r] += gminDiag[r];
                }
            }

            if (diodes == null) return f;
            for (int d = 0; d < diodes.Count; d++)
            {
                DiodeElement de = diodes[d];
                if(de.Pin!=null) { de.Pin.Stamp(sys,x,f,jac); continue; }
                int a,k; workspace.Rows(sys,de,d,out a,out k);
                double v = (a>=0?x[a]:0.0) - (k>=0?x[k]:0.0);
                double g;
                double i = de.Model.Current(v, out g);

                // KCL sums the currents LEAVING each node. In forward
                // conduction the diode current flows from anode to cathode,
                // which is a current leaving the anode and entering the
                // cathode -- so it is +I at the anode row and -I at the
                // cathode row. Getting this backwards makes the junction
                // look like a source of current, and Newton then walks the
                // node voltage the wrong way and fails to converge at all.
                if (a >= 0) f[a] += i;
                if (k >= 0) f[k] -= i;

                // d/dV of the same stamp.
                if (a >= 0) jac[a, a] += g;
                if (k >= 0) jac[k, k] += g;
                if (a >= 0 && k >= 0) { jac[a, k] -= g; jac[k, a] -= g; }
            }
            return f;
        }

        /// <summary>
        /// SPICE3's pnjlim, per junction, applied to the step rather than to the
        /// answer. A trial voltage far above the knee is pulled to a logarithmic
        /// distance from the previous iterate instead of a linear one, which is
        /// what turns a 100 V cold-start proposal into a 6-iteration solve.
        /// </summary>
        private static void ApplyJunctionLimiting(MnaSystem sys, IList<DiodeElement> diodes,
                                                  double[] x, double[] dx,Workspace workspace)
        {
            if (diodes == null) return;
            for (int d = 0; d < diodes.Count; d++)
            {
                DiodeElement de = diodes[d];
                if(de.Pin!=null) { de.Pin.LimitPopulationStep(sys,x,dx); continue; }
                int a,k; workspace.Rows(sys,de,d,out a,out k);
                if (a < 0 && k < 0) continue;
                if(de.Model.Extension?.SymmetricBreakdown==true) continue;

                double vOld = (a>=0?x[a]:0.0) - (k>=0?x[k]:0.0);
                double dv = (a >= 0 ? dx[a] : 0.0) - (k >= 0 ? dx[k] : 0.0);
                double vNew = vOld + dv;
                double vt = de.Model.Nvt;
                double vcrit = de.Model.CriticalVoltage;

                if (vNew > vcrit && Math.Abs(vNew - vOld) > 2.0 * vt)
                {
                    double limited;
                    if (vOld > 0.0)
                    {
                        double arg = 1.0 + (vNew - vOld) / vt;
                        limited = arg > 0.0 ? vOld + vt * Math.Log(arg) : vcrit;
                    }
                    else
                    {
                        limited = vt * Math.Log(vNew / vt);
                    }
                    if (!double.IsNaN(limited) && !double.IsInfinity(limited))
                    {
                        // distribute the change across the two terminals in
                        // proportion to the step they already had
                        double scaleDv = dv != 0.0 ? (limited - vOld) / dv : 1.0;
                        if (a >= 0) dx[a] *= scaleDv;
                        if (k >= 0) dx[k] *= scaleDv;
                    }
                }
            }
        }

        /// <summary>The residual norm without building a Jacobian. The line
        /// search evaluates this up to 60 times per iteration, and a matrix
        /// that is filled and thrown away each time is wasted work.</summary>
        /// <summary>
        /// max|f(x)| for a trial point, where f is the SAME residual Residual()
        /// builds: the linear rows plus the diode currents added into their
        /// rows.
        ///
        /// This used to compute the linear part into `m` and the diode part
        /// into a separate `rowSum`, then take the max of BOTH separately --
        /// never adding them. The comment above the block said the terms
        /// "must be ADDED to their rows before the norm is taken"; the code
        /// did the opposite. So the norm was the larger of (a residual) and
        /// (a diode current, i.e. milliamps), and once the true residual fell
        /// below the current scale the line search could no longer see an
        /// improvement and Newton gave up -- reporting failure at
        /// residual 1.583e-10 with the answer already correct to ten digits.
        /// A convergence test that fails on a converged answer is worse than a
        /// loose one, because it sends you to the circuit instead of the norm.
        /// </summary>
        private static double ResidualNormOnly(MnaSystem sys, IList<DiodeElement> diodes,
                                               double[] x, double[] gminDiag, double sourceScale,Workspace workspace)
        {
            int n = sys.Order;
            var row = workspace.TrialResidual;

            for (int r = 0; r < n; r++)
            {
                double sum = 0.0;
                for (int c = 0; c < n; c++) sum += sys.A[r, c] * x[c];
                row[r] = sum - sourceScale * sys.B[r];
                if (gminDiag != null && gminDiag[r] != 0.0) row[r] += gminDiag[r] * x[r];
            }

            if (diodes != null)
            {
                for (int d = 0; d < diodes.Count; d++)
                {
                    DiodeElement de = diodes[d];
                    if(de.Pin!=null) { de.Pin.Stamp(sys,x,row,null); continue; }
                    int a,k; workspace.Rows(sys,de,d,out a,out k);
                    double v = (a>=0?x[a]:0.0) - (k>=0?x[k]:0.0);
                    double g;
                    double i = de.Model.Current(v, out g);
                    if (double.IsNaN(i) || double.IsInfinity(i)) return double.NaN;
                    // the same stamp Residual() applies: +i at anode, -i at cathode
                    if (a >= 0) row[a] += i;
                    if (k >= 0) row[k] -= i;
                }
            }

            double m = 0.0;
            for (int r = 0; r < n; r++)
            {
                double a = Math.Abs(row[r]);
                if (double.IsNaN(a)) return double.NaN;
                if (a > m) m = a;
            }
            return m;
        }

        private static double Norm(double[] f)
        {
            double m = 0.0;
            for (int i = 0; i < f.Length; i++)
            {
                double a = Math.Abs(f[i]);
                if (a > m) m = a;
                if (double.IsNaN(a)) return double.NaN;
            }
            return m;
        }

        /// <summary>The scale a relative residual is measured against: the
        /// largest source term, or 1 when there is none.</summary>
        private static double ReferenceScale(double[] b)
        {
            double m = 0.0;
            for (int i = 0; i < b.Length; i++) if (Math.Abs(b[i]) > m) m = Math.Abs(b[i]);
            return m > 0.0 ? m : 1.0;
        }
    }
}
