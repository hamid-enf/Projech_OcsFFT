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
                legacyIntegratedDiagnostic=new
                {
                    suppliedJoules=Finite(run.EnergySupplied),
                    resistorDissipatedJoules=Finite(run.EnergyDissipated),
                    imbalanceJoules=Finite(run.EnergyImbalance),
                    method="Historical waveform quadrature; not a discrete energy conservation identity, not a complete diode/internal-source heat ledger. Backward Euler has numerical dissipation. Scheduled law discontinuities and coarse samples affect quadrature."
                },
                limits="This is one accepted mathematical state, not a calibrated instrument or proof of future stability. Missing/undetermined currents remain blank, not measured zero. Small instantaneous KCL/power residuals are not a global integration-accuracy certificate. Source powers are terminal powers; storage absorption is not heat. No circuit or full trajectory is embedded."
            },new JsonSerializerOptions {WriteIndented=true});
            return new ReadOnlyDictionary<string,string>(new Dictionary<string,string>
            {
                {"accepted-branches.csv",branches.ToString()},
                {"accepted-nodes.csv",nodes.ToString()},
                {"balance.json",metadata}
            });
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
