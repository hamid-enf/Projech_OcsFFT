using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricExergyRow
    {
        public double Seconds { get; }
        public double ElectricalWork { get; }
        public double StoredExergyIncrement { get; }
        public double ReservoirExergyExport { get; }
        public double IrreversibleDestruction { get; }
        public double FieldMethodDefect { get; }
        public double EntropyMethodCorrection { get; }
        public double Closure => ElectricalWork-StoredExergyIncrement-ReservoirExergyExport-IrreversibleDestruction-FieldMethodDefect-EntropyMethodCorrection;
        internal ThermoelectricExergyRow(ThermoelectricInterval interval,double reference)
        {
            var p=interval.Reconstructed;
            Seconds=interval.End;
            ElectricalWork=interval.TerminalWork;
            StoredExergyIncrement=p.FieldIncrement+p.ThermalIncrement-reference*p.EntropyIncrement;
            ReservoirExergyExport=interval.Step*((1-reference/p.HotReservoir)*p.HotAmbient+(1-reference/p.ColdReservoir)*p.ColdAmbient);
            IrreversibleDestruction=reference*interval.Step*p.EntropyGeneration;
            FieldMethodDefect=p.FieldDefect;
            EntropyMethodCorrection=reference*p.EntropyMethodDefect;
        }
    }
    public sealed class ThermoelectricExergyReview
    {
        public IReadOnlyList<ThermoelectricExergyRow> Rows { get; }
        public double ReferenceKelvin { get; }
        public double MaximumAbsoluteClosure => Rows.Max(p=>Math.Abs(p.Closure));
        public ThermoelectricExergyReview(PhysicalAssemblyRun run,string component,double referenceKelvin)
        {
            if(!double.IsFinite(referenceKelvin)||referenceKelvin<=0) throw new ArgumentException("Explicit finite positive dead-state temperature required.");
            ReferenceKelvin=referenceKelvin;
            var history=new ThermoelectricHistory(run,component);
            Rows=Array.AsReadOnly(history.Intervals.Select(p=>new ThermoelectricExergyRow(p,referenceKelvin)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual finite-window exergy with explicit dead-state reference\n");
            text.AppendLine("Dead-state temperature "+N(ReferenceKelvin)+" K, fixed for this review and not installed in circuit");
            text.AppendLine("Electrical work "+N(Rows.Sum(p=>p.ElectricalWork))+" J; field+sensible exergy increment "+N(Rows.Sum(p=>p.StoredExergyIncrement))+" J");
            text.AppendLine("Signed reservoir exergy export "+N(Rows.Sum(p=>p.ReservoirExergyExport))+" J; irreversible destruction T0*Sgen "+N(Rows.Sum(p=>p.IrreversibleDestruction))+" J");
            text.AppendLine("Field BE defect "+N(Rows.Sum(p=>p.FieldMethodDefect))+" J; entropy method correction "+N(Rows.Sum(p=>p.EntropyMethodCorrection))+" J");
            text.AppendLine("Accumulated exergy residual "+N(Rows.Sum(p=>p.Closure))+" J; maximum absolute interval residual "+N(MaximumAbsoluteClosure)+" J");
            text.AppendLine("Exergy is energy minus T0*entropy relative to an explicitly chosen environment, not an additional simulated store. Electrical work has zero transported entropy in this lumped law. Reservoir exergy can be signed, including heat from a reservoir colder than T0. Numerical entropy correction is kept separate and must not be labelled physical exergy destruction. This combines published energy/entropy receipts and is not an independent material validation, maximum-work extraction simulation or efficiency certificate.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,electrical_J,stored_exergy_increment_J,reservoir_exergy_export_J,irreversible_destruction_J,field_BE_J,entropy_method_correction_J,closure_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.ElectricalWork),N(p.StoredExergyIncrement),N(p.ReservoirExergyExport),N(p.IrreversibleDestruction),N(p.FieldMethodDefect),N(p.EntropyMethodCorrection),N(p.Closure)));
            return text.ToString();
        }
    }
}
