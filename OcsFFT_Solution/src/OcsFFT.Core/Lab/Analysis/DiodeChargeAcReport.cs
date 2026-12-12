using System;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class DiodeChargeAcReport
    {
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string O(double? value)
        {
            return value.HasValue ? N(value.Value) : "undefined";
        }
        private static string Cell(string value)
        {
            value = value ?? "";
            string trimmed = value.TrimStart();
            if (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0)
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        private static string Pair(Complex value)
        {
            return N(value.Real) + "," + N(value.Imaginary);
        }
        public string ToText(CancellationToken cancellation = default(CancellationToken))
        {
            Validate(cancellation);
            var text = new StringBuilder("EXPLICIT DIODE JUNCTION CHARGE / SMALL-SIGNAL ELECTRICAL AC\n");
            text.Append("Common DC residual ").Append(N(BiasResidual)).Append("; ambient passive models ").Append(N(AmbientCelsius))
                .Append(" degC; requested band ").Append(N(Request.Band.StartHz)).Append(" .. ").Append(N(Request.Band.StopHz)).AppendLine(" Hz");
            text.Append("Drive ").Append(Request.DrivenSource).Append(": real/imag ").Append(N(Request.Drive.Real)).Append(" / ")
                .Append(N(Request.Drive.Imaginary)).Append(" peak ").Append(DriveUnit).Append("; observe ").Append(Measured).Append(" - ").AppendLine(Reference.Value);
            text.Append("Use basis: ").AppendLine(Request.Basis);
            text.Append("Explicit thermal feedback policy: ").AppendLine(Request.AcceptFrozenThermalModels ?
                "accept FROZEN material parameters; no self-heating solve" : "refuse configured resistor thermal feedback");
            text.Append("All actual-drive excursion checks: ").AppendLine(AllExcursionChecksMet ? "met, not a nonlinear accuracy guarantee" : "NOT met; flagged extrapolations are NOT accepted physical amplitude predictions");
            text.Append("Whole common-bias/paired-AC work estimate ").Append(N(PlannedDenseWork)).AppendLine();
            text.AppendLine("\nEXPLICIT MODEL AND ACCEPTED JUNCTION BIAS");
            for (int i = 0; i < Biases.Count; i++)
            {
                var bias = Biases[i];
                var spec = Request.Specifications[i];
                text.Append(bias.Owner).Append(": T=").Append(N(bias.TemperatureKelvin)).Append(" K; terminal/junction V ")
                    .Append(N(bias.TerminalVolts)).Append(" / ").Append(N(bias.JunctionVolts)).Append("; I=").Append(N(bias.CurrentAmperes)).AppendLine(" A");
                text.Append("  Cj0=").Append(N(spec.ZeroBiasFarads)).Append(" F; Vj=").Append(N(spec.JunctionPotentialVolts)).Append(" V; M=")
                    .Append(N(spec.GradingCoefficient)).Append("; FC=").Append(N(spec.ForwardContinuationFraction)).Append("; TT=")
                    .Append(N(spec.TransitSeconds)).AppendLine(" s");
                text.Append("  Declared junction interval ").Append(N(spec.MinimumJunctionVolts)).Append(" .. ").Append(N(spec.MaximumJunctionVolts))
                    .Append(" V; frequency ceiling ").Append(N(spec.MaximumFrequencyHz)).AppendLine(" Hz");
                text.Append("  Model basis: ").AppendLine(spec.Basis);
                text.Append("  Conduction basis: ").AppendLine(bias.ConductionBasis);
                text.Append("  Is(T)=").Append(N(bias.SaturationAmperes)).Append(" A; nVt=").Append(N(bias.Nvt)).Append(" V; Rs=")
                    .Append(N(bias.SeriesOhms)).Append(" ohm; gj/gt=").Append(N(bias.JunctionConductanceSiemens)).Append(" / ")
                    .Append(N(bias.TerminalConductanceSiemens)).AppendLine(" S");
                text.Append("  Qdepletion/Qdiffusion ").Append(N(bias.Charge.DepletionCoulombs)).Append(" / ").Append(N(bias.Charge.DiffusionCoulombs))
                    .Append(" C; Cdepletion/Cdiffusion ").Append(N(bias.Charge.DepletionFarads)).Append(" / ").Append(N(bias.Charge.DiffusionFarads)).AppendLine(" F");
                text.Append("  Forward charge continuation used: ").Append(bias.Charge.ForwardContinuationUsed ? "yes" : "no")
                    .Append("; dQ/dV audit ").Append(bias.DerivativeAudit.Scheme).Append("; max relative disagreement ")
                    .Append(N(bias.DerivativeAudit.MaximumRelativeDisagreement)).AppendLine();
            }
            int shown = Math.Min(32, Points.Count);
            text.AppendLine("\nPAIRED RESPONSE / IDENTICAL DC BIAS AND EXPLICIT AC DRIVE");
            for (int f = 0; f < shown; f++)
            {
                cancellation.ThrowIfCancellationRequested();
                var point = Points[f];
                text.Append(N(point.FrequencyHz)).Append(" Hz: |conduction-only output| ").Append(N(point.ConductionOnlyOutput.Magnitude))
                    .Append(" V; |charge-enabled output| ").Append(N(point.ChargeEnabledOutput.Magnitude)).Append(" V; complex delta ")
                    .Append(N(point.ComplexChangeVolts)).Append(" V; relative ").Append(O(point.RelativeComplexChangePercent)).Append(" %; phase delta ")
                    .Append(O(point.PrincipalPhaseChangeDegrees)).Append(" deg; excursion ").AppendLine(point.AllExcursionChecksMet ? "met" : "NOT met");
            }
            if (shown < Points.Count)
                text.AppendLine("Remaining frequencies and complete per-junction phasors retained in CSV; diagnostics use all samples.");
            text.AppendLine("\nSAMPLED TERMINAL ADMITTANCE EXTREMA");
            foreach (var row in Extrema)
                text.Append(row.Owner).Append(": max |Yterminal| ").Append(N(row.MaximumMagnitudeSiemens)).Append(" S at ").Append(N(row.FrequencyHz))
                    .Append(" Hz; min Re(Y) ").Append(N(row.MinimumRealSiemens)).Append(" S; max junction perturbation ")
                    .Append(N(row.MaximumJunctionPeakVolts)).AppendLine(" peak V");
            text.AppendLine("\nCONSTITUTIVE LAW / QUALIFICATIONS");
            text.AppendLine("For V<=FC*Vj: Cdep=Cj0*(1-V/Vj)^(-M), Qdep=Cj0*Vj*[1-(1-V/Vj)^(1-M)]/(1-M). Q(0)=0.");
            text.AppendLine("Above FC*Vj use linear Cdep and its quadratic integrated Q, matching charge, capacitance and dC/dV at the join. This is explicit constitutive continuation, NOT Shockley vcrit limiting.");
            text.AppendLine("Qdiff=TT*Is(T)*(exp(V/nVt)-1); Cdiff=TT*If/nVt. TT>0 requires n exactly 1; no invented recombination transit charge.");
            text.AppendLine("Q is a signed relative charge coordinate about zero junction voltage, not absolute minority-carrier inventory or an independent stored-energy/heat model.");
            text.AppendLine("Small-signal junction Yj=gj+j*w*(Cdep+Cdiff); exact terminal Y=Yj/(1+Rs*Yj). Internal Rs remains a separate AC branch.");
            text.AppendLine("Do NOT attach junction capacitance directly across terminals while retaining only terminal gt: internal Rs shielding and frequency dependence would be wrong.");
            text.AppendLine("Both networks use one accepted common DC bias, shared nonlinear-storage tangent and unchanged DC source values. Only selected source AC phasor is nonzero.");
            text.AppendLine("Capacitance parameters have no inferred temperature law, geometry/area scaling or manufacturer calibration. Each diode uses its configured fixed model temperature.");
            text.AppendLine("This workflow does not modify existing memoryless noise analyses. Their terminal-white shot/Rs formulas are NOT automatically valid with this charge network.");
            text.AppendLine("Average small-signal dissipation uses PEAK phasors with 1/2 factor. Capacitive reactive vars are negative. Additional AC heating is NOT fed into thermal equilibrium.");
            text.AppendLine("Terminal/junction current and complex-power ledgers checked with original MNA residual. No gmin or phantom stabilizing resistor added.");
            text.AppendLine("dQ/dV audit uses h/h2 and analytic C with 1% relative agreement, no absolute-F floor hiding tiny capacitance; heuristic, not an error bound.");
            text.AppendLine("Bounds/peak-budget flags are necessary local checks, not a nonlinear linearity guarantee. Existing -5*nVt/vcrit conduction validity is NOT relaxed by wider charge-model bounds.");
            text.AppendLine("No reverse-recovery transient, avalanche, high-level injection, distributed transit dynamics, trap/hysteresis, temperature-dependent charge coefficients or electrothermal AC claim.");
            text.AppendLine("Relative complex change is not accuracy, calibration or uncertainty. Sampled extrema are not continuous-band peaks or a device RF qualification.");
            return text.ToString();
        }
        public string ToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            Validate(cancellation);
            var csv = new StringBuilder("# Explicit diode junction charge AC; no reverse-recovery/avalanche/noise/thermal calibration claim\n");
            csv.AppendLine("source,drive_real_peak,drive_imag_peak,drive_unit,measured,reference,ambient_degC,bias_residual,accept_frozen_thermal,all_excursion_checks_met,basis,planned_dense_work");
            csv.Append(Cell(Request.DrivenSource.Value)).Append(',').Append(N(Request.Drive.Real)).Append(',').Append(N(Request.Drive.Imaginary)).Append(',')
                .Append(Cell(DriveUnit)).Append(',').Append(Cell(Measured.Value)).Append(',').Append(Cell(Reference.Value)).Append(',').Append(N(AmbientCelsius)).Append(',')
                .Append(N(BiasResidual)).Append(',').Append(Request.AcceptFrozenThermalModels ? 1 : 0).Append(',').Append(AllExcursionChecksMet ? 1 : 0).Append(',')
                .Append(Cell(Request.Basis)).Append(',').Append(N(PlannedDenseWork)).AppendLine();
            csv.AppendLine("owner,Cj0_F,Vj_V,M,FC,TT_s,min_junction_V,max_junction_V,max_frequency_Hz,basis");
            foreach (var spec in Request.Specifications)
                csv.Append(Cell(spec.Owner.Value)).Append(',').Append(N(spec.ZeroBiasFarads)).Append(',').Append(N(spec.JunctionPotentialVolts)).Append(',')
                    .Append(N(spec.GradingCoefficient)).Append(',').Append(N(spec.ForwardContinuationFraction)).Append(',').Append(N(spec.TransitSeconds)).Append(',')
                    .Append(N(spec.MinimumJunctionVolts)).Append(',').Append(N(spec.MaximumJunctionVolts)).Append(',').Append(N(spec.MaximumFrequencyHz)).Append(',')
                    .Append(Cell(spec.Basis)).AppendLine();
            csv.AppendLine("owner,T_K,terminal_V,junction_V,DC_I_A,Is_T_A,nVt_V,vcrit_V,Rs_ohm,gj_S,gt_S,Qdep_C,Qdiff_C,Qtotal_C,Cdep_F,Cdiff_F,Ctotal_F,forward_continuation,conduction_basis");
            foreach (var bias in Biases)
                csv.Append(Cell(bias.Owner.Value)).Append(',').Append(N(bias.TemperatureKelvin)).Append(',').Append(N(bias.TerminalVolts)).Append(',')
                    .Append(N(bias.JunctionVolts)).Append(',').Append(N(bias.CurrentAmperes)).Append(',').Append(N(bias.SaturationAmperes)).Append(',')
                    .Append(N(bias.Nvt)).Append(',').Append(N(bias.CriticalVoltage)).Append(',').Append(N(bias.SeriesOhms)).Append(',')
                    .Append(N(bias.JunctionConductanceSiemens)).Append(',').Append(N(bias.TerminalConductanceSiemens)).Append(',')
                    .Append(N(bias.Charge.DepletionCoulombs)).Append(',').Append(N(bias.Charge.DiffusionCoulombs)).Append(',').Append(N(bias.Charge.TotalCoulombs)).Append(',')
                    .Append(N(bias.Charge.DepletionFarads)).Append(',').Append(N(bias.Charge.DiffusionFarads)).Append(',').Append(N(bias.Charge.TotalFarads)).Append(',')
                    .Append(bias.Charge.ForwardContinuationUsed ? 1 : 0).Append(',').Append(Cell(bias.ConductionBasis)).AppendLine();
            csv.AppendLine("owner,scheme,step_V,full_dQdV_F,half_dQdV_F,analytic_F,max_relative_disagreement");
            foreach (var bias in Biases)
                csv.Append(Cell(bias.Owner.Value)).Append(',').Append(Cell(bias.DerivativeAudit.Scheme)).Append(',').Append(N(bias.DerivativeAudit.StepVolts)).Append(',')
                    .Append(N(bias.DerivativeAudit.FullStepFarads)).Append(',').Append(N(bias.DerivativeAudit.HalfStepFarads)).Append(',')
                    .Append(N(bias.DerivativeAudit.AnalyticFarads)).Append(',').Append(N(bias.DerivativeAudit.MaximumRelativeDisagreement)).AppendLine();
            csv.AppendLine("owner,trial,offset_V,Q_C,C_F");
            foreach (var bias in Biases)
                for (int i = 0; i < bias.DerivativeAudit.Trials.Count; i++)
                {
                    var trial = bias.DerivativeAudit.Trials[i];
                    csv.Append(Cell(bias.Owner.Value)).Append(',').Append(i).Append(',').Append(N(trial.OffsetVolts)).Append(',')
                        .Append(N(trial.Coulombs)).Append(',').Append(N(trial.Farads)).AppendLine();
                }
            csv.AppendLine("frequency_Hz,conduction_only_real_V,conduction_only_imag_V,charge_enabled_real_V,charge_enabled_imag_V,complex_change_V,relative_complex_change_percent,principal_phase_change_deg,MNA_relative_residual,excursion_checks_met");
            foreach (var point in Points)
                csv.Append(N(point.FrequencyHz)).Append(',').Append(Pair(point.ConductionOnlyOutput)).Append(',').Append(Pair(point.ChargeEnabledOutput)).Append(',')
                    .Append(N(point.ComplexChangeVolts)).Append(',').Append(O(point.RelativeComplexChangePercent)).Append(',').Append(O(point.PrincipalPhaseChangeDegrees)).Append(',')
                    .Append(N(point.MaximumRelativeMnaResidual)).Append(',').Append(point.AllExcursionChecksMet ? 1 : 0).AppendLine();
            csv.AppendLine("frequency_Hz,owner,terminal_real_V,terminal_imag_V,junction_real_V,junction_imag_V,terminal_real_A,terminal_imag_A,conduction_real_A,conduction_imag_A,charge_real_A,charge_imag_A,Q_real_C,Q_imag_C,Yterminal_real_S,Yterminal_imag_S,Rs_average_W,junction_average_W,capacitive_var,terminal_average_W,current_relative_closure,power_relative_closure,within_peak_budget,within_charge_window,within_conduction_window");
            foreach (var point in Points)
                foreach (var diode in point.Diodes)
                {
                    cancellation.ThrowIfCancellationRequested();
                    csv.Append(N(point.FrequencyHz)).Append(',').Append(Cell(diode.Owner.Value)).Append(',').Append(Pair(diode.TerminalVoltagePeak)).Append(',')
                        .Append(Pair(diode.JunctionVoltagePeak)).Append(',').Append(Pair(diode.TerminalCurrentPeak)).Append(',')
                        .Append(Pair(diode.JunctionConductionCurrentPeak)).Append(',').Append(Pair(diode.JunctionChargeCurrentPeak)).Append(',')
                        .Append(Pair(diode.ChargePeakCoulombs)).Append(',').Append(Pair(diode.TerminalAdmittanceSiemens)).Append(',')
                        .Append(N(diode.SeriesAverageWatts)).Append(',').Append(N(diode.JunctionAverageWatts)).Append(',')
                        .Append(N(diode.CapacitiveReactiveVars)).Append(',').Append(N(diode.AverageSmallSignalWatts)).Append(',')
                        .Append(N(diode.RelativeCurrentClosure)).Append(',').Append(N(diode.RelativePowerClosure)).Append(',')
                        .Append(diode.WithinPeakBudget ? 1 : 0).Append(',').Append(diode.WithinDeclaredBiasWindow ? 1 : 0).Append(',')
                        .Append(diode.WithinConductionBiasWindow ? 1 : 0).AppendLine();
                }
            csv.AppendLine("owner,sampled_max_Y_S,frequency_Hz,min_real_Y_S,max_junction_peak_V");
            foreach (var row in Extrema)
                csv.Append(Cell(row.Owner.Value)).Append(',').Append(N(row.MaximumMagnitudeSiemens)).Append(',').Append(N(row.FrequencyHz)).Append(',')
                    .Append(N(row.MinimumRealSiemens)).Append(',').Append(N(row.MaximumJunctionPeakVolts)).AppendLine();
            return csv.ToString();
        }
    }
}
