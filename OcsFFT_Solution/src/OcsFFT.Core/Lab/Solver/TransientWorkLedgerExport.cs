using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class TransientWorkLedgerExport
    {
        public static string CreateCsv(TransientWorkLedger ledger)
        {
            if(ledger==null) throw new ArgumentNullException(nameof(ledger));
            var csv=new StringBuilder("quantity,value,unit,availability,meaning\n");
            Row(csv,"start_absolute_time",ledger.StartSeconds,"s","accepted ledger origin; initial-state preparation excluded");
            Row(csv,"end_absolute_time",ledger.EndSeconds,"s","last accepted ledger endpoint");
            Count(csv,"accepted_intervals",ledger.AcceptedIntervalCount,"only accepted physical integration intervals");
            Count(csv,"law_boundary_intervals",ledger.LawBoundaryIntervalCount,"intervals explicitly flagged with a left-boundary law edit or output change");
            Count(csv,"unavailable_branch_work_terms",ledger.UnavailableBranchWorkCount,"missing endpoint current; changed branch representation; or unrepresentable work product");
            Count(csv,"intervals_with_unavailable_work",ledger.IntervalsWithUnavailableWork,"known-only sums are incomplete when nonzero");
            Count(csv,"unavailable_storage_defect_terms",ledger.UnavailableStorageDefectTermCount,"known storage-defect sum omits these terms; an unavailable difference is not zero");
            Count(csv,"changed_branch_representations",ledger.ChangedBranchRepresentationCount,"appeared or disappeared branch; changed primitive class or terminals; includes regulator active-set changes");
            string known=ledger.AllQuadratureWorkAvailable?"all endpoint work terms available; still quadrature, not exact energy"
                :"KNOWN TERMS ONLY; unavailable branch work is not zero";
            Row(csv,"source_terminal_absorbed_work",ledger.KnownSourceTerminalAbsorbedWorkJoules,"J",known+"; negative denotes terminal generation");
            Row(csv,"resistor_terminal_absorbed_work",ledger.KnownResistorAbsorbedWorkJoules,"J",known);
            Row(csv,"diode_terminal_absorbed_work",ledger.KnownDiodeAbsorbedWorkJoules,"J",known);
            Row(csv,"storage_terminal_absorbed_work",ledger.KnownStorageAbsorbedWorkJoules,"J",known+"; not resistive heat");
            Row(csv,"other_terminal_absorbed_work",ledger.KnownOtherAbsorbedWorkJoules,"J",known);
            Row(csv,"model_stored_energy_change",ledger.StoredEnergyChangeJoules,"J","accepted model state energy difference, not port quadrature");
            Row(csv,"terminal_work_sum",ledger.KnownTerminalQuadratureSumJoules,"J",known);
            Row(csv,"terminal_work_magnitude_sum",ledger.SumKnownTerminalWorkMagnitudesJoules,"J",known+"; absolute branch-interval work, not net work magnitude");
            Row(csv,"relative_terminal_work_residual",ledger.RelativeTerminalQuadratureResidual,"1","withheld for unavailable work or zero normalization; small value is not a global energy-accuracy certificate");
            Row(csv,"energy_accounting_residual",ledger.KnownEnergyAccountingResidualJoules,"J",known+"; nonstorage endpoint work plus model energy change");
            Row(csv,"energy_accounting_magnitude_sum",ledger.KnownEnergyAccountingMagnitudeJoules,"J",known+"; sum of absolute nonstorage work and storage-energy change terms; relative energy residual denominator");
            Row(csv,"relative_energy_accounting_residual",ledger.RelativeEnergyAccountingResidual,"1","withheld for unavailable work or zero normalization; not a physical heating estimate");
            Row(csv,"storage_quadrature_defect",ledger.KnownStorageQuadratureDefectJoules,"J","Known storage-defect terms only; consult unavailable_storage_defect_terms. Endpoint storage work minus model energy change");
            return csv.ToString();
        }

        private static void Row(StringBuilder csv,string quantity,double? value,string unit,string meaning)
        {
            bool available=value.HasValue&&double.IsFinite(value.Value);
            csv.Append(quantity).Append(',').Append(available?value.Value.ToString("R",CultureInfo.InvariantCulture):"")
                .Append(',').Append(unit).Append(',').Append(available?"representable":"unavailable_or_unrepresentable")
                .Append(',').Append(Cell(meaning)).Append('\n');
        }

        private static void Count(StringBuilder csv,string quantity,long count,string meaning)
        {
            // Keep integer counts exact beyond the double mantissa range.
            csv.Append(quantity).Append(',').Append(count.ToString(CultureInfo.InvariantCulture))
                .Append(",count,exact_integer,").Append(Cell(meaning)).Append('\n');
        }

        private static string Cell(string value)
        { return "\""+value.Replace("\"","\"\"")+"\""; }
    }
}
