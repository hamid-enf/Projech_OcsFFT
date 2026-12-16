using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>One immutable accepted-state audit, not a trajectory replay.
    /// Stored energy, instantaneous terminal power and legacy integrated energy
    /// diagnostics are labelled separately rather than conflated as accuracy.</summary>
    public static class TransientBalanceExport
    {
        public static IReadOnlyDictionary<string,string> Create(TransientResult run)
        {
            if(run==null||run.InstantaneousBalance==null) throw new ArgumentException("An accepted branch-observable snapshot is required.");
            var balance=run.InstantaneousBalance;
            if(run.Time.Length==0||run.Time[run.Time.Length-1]!=balance.PhysicalSeconds||run.BranchStates.Count!=balance.BranchCount)
                throw new ArgumentException("Branch observables and the snapshot physical clock do not match.");
            if(run.LastStepWork!=null&&run.LastStepWork.EndSeconds!=balance.PhysicalSeconds)
                throw new ArgumentException("Last interval work is not from this accepted physical endpoint.");
            if(run.WorkLedger!=null&&(run.WorkLedger.EndSeconds!=balance.PhysicalSeconds||run.LastStepWork==null||run.WorkLedger.Method!=run.Method))
                throw new ArgumentException("Cumulative work ledger is not paired with this accepted interval snapshot.");
            if(run.LastStepWork!=null&&run.LastStepWork.Method!=run.Method)
                throw new ArgumentException("Endpoint quadrature and accepted integration method differ.");
            var branches=new StringBuilder("owner,kind,terminal_A,terminal_B,absolute_s,V_A_minus_B,I_A_to_B_A,absorbed_W,stored_J,current_determined,is_storage,is_diode\n");
            foreach(var branch in run.BranchStates)
            {
                branches.Append(Cell(branch.Owner.Value)).Append(',').Append(branch.IsDiode?"Diode":branch.Kind?.ToString()??"Unknown")
                    .Append(',').Append(Cell(branch.TerminalA.Value)).Append(',').Append(Cell(branch.TerminalB.Value));
                foreach(double value in new[]{branch.PhysicalSeconds,branch.VoltageAminusB}) branches.Append(',').Append(N(value));
                branches.Append(',');
                if(branch.IsCurrentDetermined) branches.Append(N(branch.CurrentAtoBAmps));
                branches.Append(',');
                if(branch.IsCurrentDetermined) branches.Append(N(branch.AbsorbedPowerWatts));
                branches.Append(',').Append(N(branch.StoredEnergyJoules)).Append(',').Append(B(branch.IsCurrentDetermined))
                    .Append(',').Append(B(branch.IsStorage)).Append(',').Append(B(branch.IsDiode)).Append('\n');
            }
            var nodes=new StringBuilder("net,known_leaving_current_A,sum_known_current_magnitudes_A,relative_KCL_residual,determined_terminals,undetermined_terminals,complete\n");
            foreach(var node in balance.Nodes)
            {
                nodes.Append(Cell(node.Net.Value)).Append(',').Append(N(node.KnownLeavingCurrentAmps)).Append(',')
                    .Append(N(node.SumKnownCurrentMagnitudesAmps)).Append(',').Append(N(node.RelativeKclResidual)).Append(',')
                    .Append(node.DeterminedTerminalCount.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(node.UndeterminedTerminalCount.ToString(CultureInfo.InvariantCulture)).Append(',').Append(B(node.IsComplete)).Append('\n');
            }
            string metadata=JsonSerializer.Serialize(new
            {
                format="Circuit Laboratory instantaneous accepted balance",
                formatVersion=1,
                simulated=true,
                run.Ok,
                run.FailureDetail,
                run.InitialState,
                run.Fidelity,
                physicalSeconds=balance.PhysicalSeconds,
                currentIntegrationCeilingSeconds=run.MaximumStepSeconds>0?Finite(run.MaximumStepSeconds):null,
                lastAcceptedStepSeconds=balance.PhysicalSeconds>0?Finite(run.StepSeconds):null,
                storedEnergyJoules=Finite(run.EnergyStored),
                initialStoredEnergyJoules=Finite(run.InitialEnergyStored),
                instantaneous=balance,
                lastAcceptedInterval=run.LastStepWork,
                acceptedEndpointQuadratureLedger=run.WorkLedger,
                generatorBoundaryEvidence=GeneratorBoundaryReport.ReceiptMetadata(run.GeneratorBoundaryReceipts),
                legacyIntegratedDiagnostic=new
                {
                    suppliedJoules=Finite(run.EnergySupplied),
                    // Historical key retained for export compatibility;
                    // EnergyDissipated now includes ordinary diode terminal work
                    // and explicitly-accounted PIN loss as well as resistor work.
                    resistorDissipatedJoules=Finite(run.EnergyDissipated),
                    integratedDissipatedJoules=Finite(run.EnergyDissipated),
                    imbalanceJoules=Finite(run.EnergyImbalance),
                    method="Historical waveform quadrature including resistor dissipation, ordinary diode terminal work and explicitly-accounted PIN loss; it is not a discrete energy conservation identity or a complete internal-source heat ledger. Backward Euler has numerical dissipation. Scheduled law discontinuities and coarse samples affect quadrature."
                },
                limits="This is one accepted mathematical state, not a calibrated instrument or proof of future stability. Missing/undetermined currents remain blank, not measured zero. Small instantaneous KCL/power residuals are not a global integration-accuracy certificate. Source powers are terminal powers; storage absorption is not heat. No circuit or full trajectory is embedded."
            },new JsonSerializerOptions {WriteIndented=true});
            var files=new Dictionary<string,string>
            {
                {"accepted-branches.csv",branches.ToString()},
                {"accepted-nodes.csv",nodes.ToString()},
                {"balance.json",metadata},
                {"accepted-generator-boundaries.csv",GeneratorBoundaryReport.AcceptedCsv(run.GeneratorBoundaryReceipts)}
            };
            if(run.ThermalStates.Count>0) foreach(var file in TransientThermalExport.Create(run)) files.Add(file.Key,file.Value);
            if(run.LastStepWork!=null) files.Add("last-accepted-branch-work.csv",StepCsv(run.LastStepWork));
            if(run.WorkLedger!=null) files.Add("accepted-work-ledger.csv",TransientWorkLedgerExport.CreateCsv(run.WorkLedger));
            return new ReadOnlyDictionary<string,string>(files);
        }

        private static string StepCsv(TransientStepWork step)
        {
            var csv=new StringBuilder("owner,kind,start_absolute_s,end_absolute_s,method,starts_at_law_boundary,start_absorbed_W,end_absorbed_W,quadrature_absorbed_J,stored_energy_change_J,storage_quadrature_defect_J,is_storage,branch_representation_changed,availability\n");
            foreach(var branch in step.Branches)
            {
                csv.Append(Cell(branch.Owner.Value)).Append(',').Append(branch.IsDiode?"Diode":branch.Kind?.ToString()??"Unknown")
                    .Append(',').Append(N(branch.StartSeconds)).Append(',').Append(N(branch.EndSeconds)).Append(',')
                    .Append(step.Method).Append(',').Append(B(step.StartsAtAcceptedLawBoundary)).Append(',')
                    .Append(N(branch.StartAbsorbedPowerWatts)).Append(',').Append(N(branch.EndAbsorbedPowerWatts)).Append(',')
                    .Append(N(branch.AbsorbedWorkJoules)).Append(',').Append(N(branch.StoredEnergyChangeJoules)).Append(',')
                    .Append(N(branch.StorageQuadratureDefectJoules)).Append(',').Append(B(branch.IsStorage)).Append(',')
                    .Append(B(branch.BranchRepresentationChanged)).Append(',')
                    .Append(Cell(branch.Availability)).Append('\n');
            }
            return csv.ToString();
        }

        private static string B(bool value) { return value?"true":"false"; }
        private static string N(double? value)
        { return value.HasValue&&double.IsFinite(value.Value)?value.Value.ToString("R",CultureInfo.InvariantCulture):""; }
        private static double? Finite(double value) { return double.IsFinite(value)?value:(double?)null; }
        private static string Cell(string text)
        {
            text=text??"";
            string trimmed=text.TrimStart();
            if(trimmed.Length>0&&"=+-@".IndexOf(trimmed[0])>=0) text="'"+text;
            return "\""+text.Replace("\"","\"\"")+"\"";
        }
    }
}
