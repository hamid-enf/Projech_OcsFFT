using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricPerformanceRow
    {
        public double Start { get; }
        public double End { get; }
        public double ElectricalInput { get; }
        public double HotExport { get; }
        public double ColdExport { get; }
        public double StorageIncrement { get; }
        public double NumericalDefect { get; }
        public double? CoolingRatio { get; }
        public double? GenerationRatio { get; }
        public string Quadrant { get; }
        internal ThermoelectricPerformanceRow(ThermoelectricInterval interval)
        {
            Start=interval.Start;
            End=interval.End;
            ElectricalInput=interval.TerminalWork;
            HotExport=interval.Step*interval.Reconstructed.HotAmbient;
            ColdExport=interval.Step*interval.Reconstructed.ColdAmbient;
            StorageIncrement=interval.Reconstructed.ThermalIncrement+interval.Reconstructed.FieldIncrement;
            NumericalDefect=interval.Reconstructed.FieldDefect;
            if(ElectricalInput>0&&ColdExport<0)
            {
                Quadrant="electrical-input+cold-reservoir-absorption";
                CoolingRatio=-ColdExport/ElectricalInput;
            }
            else if(ElectricalInput<0&&HotExport<0)
            {
                Quadrant="electrical-output+hot-reservoir-absorption";
                GenerationRatio=-ElectricalInput/-HotExport;
            }
            else Quadrant="mixed-or-storage-dominated";
        }
    }
    public sealed class ThermoelectricPerformanceReview
    {
        public IReadOnlyList<ThermoelectricPerformanceRow> Rows { get; }
        public double ElectricalInput { get; }
        public double HotExport { get; }
        public double ColdExport { get; }
        public double StorageIncrement { get; }
        public double NumericalDefect { get; }
        public double Closure => ElectricalInput-HotExport-ColdExport-StorageIncrement-NumericalDefect;
        public double? WindowCoolingRatio { get; }
        public double? WindowGenerationRatio { get; }
        public ThermoelectricPerformanceReview(PhysicalAssemblyRun run,string component)
        {
            var history=new ThermoelectricHistory(run,component);
            Rows=Array.AsReadOnly(history.Intervals.Select(p=>new ThermoelectricPerformanceRow(p)).ToArray());
            ElectricalInput=Rows.Sum(p=>p.ElectricalInput);
            HotExport=Rows.Sum(p=>p.HotExport);
            ColdExport=Rows.Sum(p=>p.ColdExport);
            StorageIncrement=Rows.Sum(p=>p.StorageIncrement);
            NumericalDefect=Rows.Sum(p=>p.NumericalDefect);
            if(ElectricalInput>0&&ColdExport<0) WindowCoolingRatio=-ColdExport/ElectricalInput;
            if(ElectricalInput<0&&HotExport<0) WindowGenerationRatio=-ElectricalInput/-HotExport;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Maybe(double? value) => value.HasValue?N(value.Value):"UndefinedInSignedQuadrant";
            var text=new StringBuilder("Actual finite-window signed boundary ratios, NOT steady COP qualification\n");
            text.AppendLine("Electrical input "+N(ElectricalInput)+" J; hot / cold reservoir export "+N(HotExport)+" / "+N(ColdExport)+" J");
            text.AppendLine("Field+sensible storage increment "+N(StorageIncrement)+" J; numerical field defect "+N(NumericalDefect)+" J; closure "+N(Closure)+" J");
            text.AppendLine("Signed window cold-absorption/electrical-input ratio "+Maybe(WindowCoolingRatio)+"; electrical-output/hot-absorption ratio "+Maybe(WindowGenerationRatio));
            foreach(var group in Rows.GroupBy(p=>p.Quadrant)) text.AppendLine(group.Key+": "+group.Count()+" intervals, observed duration "+N(group.Sum(p=>p.End-p.Start))+" s");
            text.AppendLine("Thermal boundaries are actual finite contact powers, not Peltier terms or inferred nominal cooling power. Ratios can reflect release of initially stored energy and are not guaranteed bounded by steady-state Carnot expressions. External electrical source resistance/load loss is excluded from this device-only ratio. Zero denominators or inappropriate signs yield blank/undefined, not zero. No steady-state detection, hidden extrapolation or material performance rating is performed.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Maybe(double? value) => value.HasValue?N(value.Value):"";
            var text=new StringBuilder("start_s,end_s,electrical_input_J,hot_export_J,cold_export_J,storage_increment_J,BE_defect_J,quadrant,cooling_boundary_ratio,generation_boundary_ratio\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.ElectricalInput),N(p.HotExport),N(p.ColdExport),N(p.StorageIncrement),N(p.NumericalDefect),p.Quadrant,Maybe(p.CoolingRatio),Maybe(p.GenerationRatio)));
            return text.ToString();
        }
    }
}
