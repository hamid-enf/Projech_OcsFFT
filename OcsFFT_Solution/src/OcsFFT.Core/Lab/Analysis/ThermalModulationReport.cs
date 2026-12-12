using System;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class ThermalModulationReport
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
            var text = new StringBuilder("SMALL-SIGNAL THERMAL MODULATION / QUASI-STATIC ELECTRICAL READBACK\n");
            text.Append("Band ").Append(N(Request.StartHz)).Append(" .. ").Append(N(Request.StopHz)).Append(" Hz; ")
                .Append(Request.Points).AppendLine(" exact sampled frequencies");
            text.Append("Observation ").Append(Measured).Append(" - ").Append(Reference).Append("; baseline ")
                .Append(N(Derivatives.BaselineOutputVoltage)).AppendLine(" V");
            text.Append("Use basis: ").AppendLine(Request.Basis);
            text.Append("Computed sufficient decay met: ").Append(SufficientComputedDecayMet ? "yes" : "NO; FORMAL RESPONSE ONLY")
                .Append("; request policy ").AppendLine(Request.RequireComputedDecay ? "required" : "explicitly allow formal response");
            text.Append("All peak-budget/temperature excursion checks met: ").AppendLine(AllExcursionChecksMet ? "yes" : "NO; local extrapolation flags present, do not accept as physical excursion prediction");
            text.Append("Requested peak-temperature budget ").Append(N(Request.MaximumPeakKelvin)).Append(" K; phase floor ")
                .Append(N(Request.PhaseFloorKelvin)).AppendLine(" K");
            text.Append("Additional observable common DC solves ").Append(ObservableElectricalSolves).Append("; shared planned dense work ")
                .Append(N(PlannedDenseWork)).AppendLine();
            foreach (var drive in Request.Drives)
                text.Append("Heat drive ").Append(drive.Owner).Append(": real/imag ").Append(N(drive.PeakWatts.Real)).Append(" / ")
                    .Append(N(drive.PeakWatts.Imaginary)).Append(" peak W; basis: ").AppendLine(drive.Basis);
            text.AppendLine("Convention: Re{phasor*exp(+j*2*pi*f*t)}. All amplitudes PEAK, not RMS. Signed heat phasor is incremental around existing DC heating.");
            text.AppendLine("Equations: (K+j*omega*C)*deltaT=external heat; K=-diag(C)*A=diag(1/theta)+L+diag(dQsurface/dT)-dPdc/dT.");
            text.AppendLine("Readback deltaV=(dVdc/dT)*deltaT; not ordinary electrical AC response and no independent electrical source modulation.");
            text.AppendLine("\nTHERMAL-TO-ELECTRICAL OBSERVABLE DERIVATIVES");
            for (int col = 0; col < Linearization.States.Count; col++)
                text.Append(Linearization.States[col].Component).Append(": measured dV/dT ").Append(N(Derivatives.OutputVoltagePerKelvin[col])).AppendLine(" V/K");
            text.Append("Max h/h2 disagreement V/K, A/K, W/K: ").Append(N(Derivatives.MaximumVoltageDisagreement)).Append(" / ")
                .Append(N(Derivatives.MaximumCurrentDisagreement)).Append(" / ").Append(N(Derivatives.MaximumPowerDisagreement)).AppendLine();
            int shown = Math.Min(16, Points.Count);
            for (int f = 0; f < shown; f++)
            {
                cancellation.ThrowIfCancellationRequested();
                var point = Points[f];
                text.Append("\nf=").Append(N(point.FrequencyHz)).Append(" Hz; output modulation real/imag ")
                    .Append(N(point.OutputVoltagePeak.Real)).Append(" / ").Append(N(point.OutputVoltagePeak.Imaginary)).Append(" V; max residual ")
                    .Append(N(point.MaximumRelativeLinearResidual)).Append("; excursion flags ").AppendLine(point.ExcursionChecksMet ? "met" : "NOT met");
                foreach (var node in point.Nodes)
                    text.Append("  ").Append(node.Owner).Append(node.FixedTemperature ? " fixed sink" : " dynamic").Append(": |deltaT| ")
                        .Append(N(node.TemperaturePeakKelvin.Magnitude)).Append(" K; phase ").Append(O(node.TemperaturePhaseDegrees)).Append(" deg; predicted range ")
                        .Append(N(node.PredictedMinimumKelvin)).Append(" .. ").Append(N(node.PredictedMaximumKelvin)).AppendLine(" K");
            }
            if (shown < Points.Count)
                text.AppendLine("Remaining exact points/impedance matrices and complete heat ledgers retained in CSV; diagnostics use all points.");
            text.AppendLine("\nSAMPLED UNIT-HEAT IMPEDANCE MAXIMA (not continuous peaks)");
            foreach (var maximum in ImpedanceExtrema)
                text.Append(maximum.Observed).Append(" <- ").Append(maximum.Driven).Append(": ")
                    .Append(N(maximum.MaximumMagnitudeKelvinPerWatt)).Append(" K/W at ").Append(N(maximum.FrequencyHz))
                    .Append(" Hz; phase ").Append(N(maximum.PhaseDegrees)).AppendLine(" deg");
            text.AppendLine("\nMODEL QUALIFICATIONS");
            text.AppendLine("Electrical network is solved in DC at every derivative trial: electrical C/L histories, frequency-dependent electrical admittance and diode charge recovery are NOT evolved.");
            text.AppendLine("User must justify electrical settling much faster than modulation period. No automatic validity cutoff is inferred from component values.");
            text.AppendLine("At zero Hz the result is static susceptibility, not an oscillation. Complex zero-Hz basis is algebraic normalization; imaginary part has no independent static physical waveform.");
            text.AppendLine("A phasor is an incremental heat drive, which may be negative over half-cycle. A physical heater requires an adequate positive DC offset; no extra DC heat is silently added.");
            text.AppendLine("Computed Gershgorin decay is sufficient for the computed local matrix only, not physical/global stability. Formal response without decay is not an attracting periodic-state prediction.");
            text.AppendLine("Unit-heat impedance is normalized susceptibility; unit watt is NOT a recommended finite experiment. Only actual configured drives are used for excursion flags.");
            text.AppendLine("Excursion budget and declared-node bounds are necessary checks, not a nonlinear accuracy bound. Local resistor minimum includes existing ambient-bound model restriction.");
            text.AppendLine("h/h2 observable agreement uses absolute 1e-9 V/K, 1e-12 A/K, 1e-9 W/K plus 1% local slope; heuristic, not derivative error certification.");
            text.AppendLine("Fixed zero-theta sinks have zero deltaT, no stored heat, but signed sink heat balances induced electrical dissipation and conducted heat.");
            text.AppendLine("Surface losses enter through analytic outward derivative; avoid double-counting losses already in effective theta. No inferred geometry or calibrated thermal coefficients.");
            text.AppendLine("Heat-rate phasor j*omega*C*deltaT is NOT average dissipated power. Complex signed powers must not be summed as magnitudes.");
            text.AppendLine("No stochastic thermal fluctuations, spatial PDE, mutual radiosity, nonlinear harmonic distortion, temperature-dependent heat capacities or full coupled electrical AC.");
            text.AppendLine("\nACCEPTED COMMON LOCAL LINEARIZATION / ORIGINAL ASSUMPTIONS");
            text.Append(Linearization.ToText(cancellation));
            return text.ToString();
        }
        public string ToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            Validate(cancellation);
            var csv = new StringBuilder("# Small-signal external heat modulation; quasi-static electrical DC readback, not ordinary electrical AC\n");
            csv.AppendLine("measured,reference,basis,require_computed_decay,computed_decay_met,peak_budget_K,phase_floor_K,all_excursions_met,planned_dense_work,observable_DC_solves");
            csv.Append(Cell(Measured.Value)).Append(',').Append(Cell(Reference.Value)).Append(',').Append(Cell(Request.Basis)).Append(',')
                .Append(Request.RequireComputedDecay ? 1 : 0).Append(',').Append(SufficientComputedDecayMet ? 1 : 0).Append(',')
                .Append(N(Request.MaximumPeakKelvin)).Append(',').Append(N(Request.PhaseFloorKelvin)).Append(',').Append(AllExcursionChecksMet ? 1 : 0)
                .Append(',').Append(N(PlannedDenseWork)).Append(',').Append(ObservableElectricalSolves).AppendLine();
            csv.AppendLine("heat_owner,drive_real_peak_W,drive_imag_peak_W,basis");
            foreach (var drive in Request.Drives)
                csv.Append(Cell(drive.Owner.Value)).Append(',').Append(Pair(drive.PeakWatts)).Append(',').Append(Cell(drive.Basis)).AppendLine();
            csv.AppendLine("frequency_Hz,output_real_peak_V,output_imag_peak_V,linear_relative_residual,heat_relative_residual,excursion_checks_met");
            foreach (var point in Points)
                csv.Append(N(point.FrequencyHz)).Append(',').Append(Pair(point.OutputVoltagePeak)).Append(',').Append(N(point.MaximumRelativeLinearResidual))
                    .Append(',').Append(N(point.MaximumRelativeHeatBalanceResidual)).Append(',').Append(point.ExcursionChecksMet ? 1 : 0).AppendLine();
            csv.AppendLine("frequency_Hz,observed,driven,Z_real_K_per_W,Z_imag_K_per_W,Z_mag_K_per_W");
            foreach (var point in Points)
                for (int row = 0; row < Linearization.States.Count; row++)
                    for (int col = 0; col < Linearization.States.Count; col++)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        var z = point.ImpedanceKelvinPerWatt[row, col];
                        csv.Append(N(point.FrequencyHz)).Append(',').Append(Cell(Linearization.States[row].Component.Value)).Append(',')
                            .Append(Cell(Linearization.States[col].Component.Value)).Append(',').Append(Pair(z)).Append(',').Append(N(z.Magnitude)).AppendLine();
                    }
            csv.AppendLine("frequency_Hz,owner,fixed,T_real_peak_K,T_imag_peak_K,T_phase_deg,external_real_W,external_imag_W,electrical_real_W,electrical_imag_W,stored_rate_real_W,stored_rate_imag_W,theta_real_W,theta_imag_W,surface_real_W,surface_imag_W,conduction_real_W,conduction_imag_W,sink_real_W,sink_imag_W,residual_real_W,residual_imag_W,voltage_real_V,voltage_imag_V,current_real_A,current_imag_A,predicted_min_K,predicted_max_K,within_declared_bounds,within_peak_budget");
            foreach (var point in Points)
                foreach (var row in point.Nodes)
                    csv.Append(N(point.FrequencyHz)).Append(',').Append(Cell(row.Owner.Value)).Append(',').Append(row.FixedTemperature ? 1 : 0).Append(',')
                        .Append(Pair(row.TemperaturePeakKelvin)).Append(',').Append(O(row.TemperaturePhaseDegrees)).Append(',').Append(Pair(row.ExternalHeatPeakWatts)).Append(',')
                        .Append(Pair(row.ElectricalPowerPeakWatts)).Append(',').Append(Pair(row.StoredHeatRatePeakWatts)).Append(',').Append(Pair(row.AmbientHeatPeakWatts)).Append(',')
                        .Append(Pair(row.SurfaceHeatPeakWatts)).Append(',').Append(Pair(row.ConductedOutPeakWatts)).Append(',').Append(Pair(row.IsothermalSinkHeatPeakWatts)).Append(',')
                        .Append(Pair(row.BalanceResidualPeakWatts)).Append(',').Append(Pair(row.TerminalVoltagePeak)).Append(',').Append(Pair(row.TerminalCurrentPeak)).Append(',')
                        .Append(N(row.PredictedMinimumKelvin)).Append(',').Append(N(row.PredictedMaximumKelvin)).Append(',').Append(row.WithinDeclaredTemperatureBounds ? 1 : 0)
                        .Append(',').Append(row.WithinRequestedPeakBudget ? 1 : 0).AppendLine();
            csv.AppendLine("state_owner,output_dV_per_K");
            for (int col = 0; col < Linearization.States.Count; col++)
                csv.Append(Cell(Linearization.States[col].Component.Value)).Append(',').Append(N(Derivatives.OutputVoltagePerKelvin[col])).AppendLine();
            csv.AppendLine("observed_owner,state_owner,terminal_dV_per_K,terminal_dI_per_K,terminal_dP_per_K");
            for (int row = 0; row < Linearization.Equilibrium.Nodes.Count; row++)
                for (int col = 0; col < Linearization.States.Count; col++)
                    csv.Append(Cell(Linearization.Equilibrium.Nodes[row].Component.Value)).Append(',').Append(Cell(Linearization.States[col].Component.Value)).Append(',')
                        .Append(N(Derivatives.VoltagePerKelvin[row, col])).Append(',').Append(N(Derivatives.CurrentPerKelvin[row, col])).Append(',')
                        .Append(N(Derivatives.PowerWattsPerKelvin[row, col])).AppendLine();
            csv.AppendLine("trial,state_column,offset_K,output_V,electrical_residual,owner,power_W,voltage_V,current_A");
            for (int trial = 0; trial < Derivatives.Trials.Count; trial++)
                for (int row = 0; row < Linearization.Equilibrium.Nodes.Count; row++)
                {
                    var reading = Derivatives.Trials[trial];
                    csv.Append(trial).Append(',').Append(reading.StateColumn).Append(',').Append(N(reading.OffsetKelvin)).Append(',').Append(N(reading.OutputVoltage)).Append(',')
                        .Append(N(reading.ElectricalResidual)).Append(',').Append(Cell(Linearization.Equilibrium.Nodes[row].Component.Value)).Append(',')
                        .Append(N(reading.PowersWatts[row])).Append(',').Append(N(reading.Voltages[row])).Append(',').Append(N(reading.Currents[row])).AppendLine();
                }
            csv.AppendLine("observed,driven,sampled_max_abs_Z_K_per_W,frequency_Hz,phase_deg");
            foreach (var row in ImpedanceExtrema)
                csv.Append(Cell(row.Observed.Value)).Append(',').Append(Cell(row.Driven.Value)).Append(',').Append(N(row.MaximumMagnitudeKelvinPerWatt))
                    .Append(',').Append(N(row.FrequencyHz)).Append(',').Append(N(row.PhaseDegrees)).AppendLine();
            csv.Append(PortDiagnosticsToCsv(cancellation));
            csv.AppendLine("# Full original local linearization, capacities, derivative history and equilibrium assumptions follow");
            csv.Append(Linearization.ToCsv(cancellation));
            return csv.ToString();
        }
    }
}
