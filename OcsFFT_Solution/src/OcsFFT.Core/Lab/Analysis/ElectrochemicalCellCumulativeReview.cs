using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellCumulativeRow
    {
        public double Seconds { get; }
        public double TerminalWork { get; }
        public double ChemicalChange { get; }
        public double PolarizationChange { get; }
        public double PinChange { get; }
        public double SensibleChange { get; }
        public double AmbientExport { get; }
        public double ChemicalDefect { get; }
        public double PolarizationDefect { get; }
        public double PinDefect { get; }
        public double PhysicalHeat { get; }
        public double Closure => TerminalWork-ChemicalChange-PolarizationChange-PinChange-SensibleChange-AmbientExport-ChemicalDefect-PolarizationDefect-PinDefect;
        internal ElectrochemicalCellCumulativeRow(double seconds,double terminal,double chemical,double polarization,double pin,double sensible,double ambient,double chemicalDefect,double polarizationDefect,double pinDefect,double heat)
        {
            Seconds=seconds;
            TerminalWork=terminal;
            ChemicalChange=chemical;
            PolarizationChange=polarization;
            PinChange=pin;
            SensibleChange=sensible;
            AmbientExport=ambient;
            ChemicalDefect=chemicalDefect;
            PolarizationDefect=polarizationDefect;
            PinDefect=pinDefect;
            PhysicalHeat=heat;
        }
    }
    public sealed class ElectrochemicalCellCumulativeReview
    {
        public IReadOnlyList<ElectrochemicalCellCumulativeRow> Rows { get; }
        public ElectrochemicalCellCumulativeReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty cumulative cell window required.");
            var rows=new List<ElectrochemicalCellCumulativeRow>();
            double terminal=0,chemical=0,polarization=0,pin=0,sensible=0,ambient=0,cd=0,pd=0,td=0,heat=0;
            rows.Add(new ElectrochemicalCellCumulativeRow(run.Samples[first].Seconds,0,0,0,0,0,0,0,0,0,0));
            for(int i=first+1;i<=end;i++)
            {
                var interval=new ElectrochemicalCellInterval(run,component,i);
                var p=interval.Reconstructed;
                terminal+=interval.TerminalWork;
                chemical+=p.ChemicalIncrement;
                polarization+=p.PolarizationIncrement;
                pin+=p.PinIncrement;
                sensible+=p.ThermalIncrement;
                ambient+=p.AmbientWork;
                cd+=p.ChemicalDefect;
                pd+=p.PolarizationDefect;
                td+=p.PinDefect;
                heat+=p.Step*p.Heat;
                rows.Add(new ElectrochemicalCellCumulativeRow(run.Samples[i].Seconds,terminal,chemical,polarization,pin,sensible,ambient,cd,pd,td,heat));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var p=Rows.Last();
            var text=new StringBuilder("Actual cumulative cell electrical / chemical / thermal work\n");
            text.AppendLine("Terminal input / chemical change / polarization change / pin change "+N(p.TerminalWork)+" / "+N(p.ChemicalChange)+" / "+N(p.PolarizationChange)+" / "+N(p.PinChange)+" J");
            text.AppendLine("Sensible change / ambient export / physical internal heat "+N(p.SensibleChange)+" / "+N(p.AmbientExport)+" / "+N(p.PhysicalHeat)+" J");
            text.AppendLine("Chemical / polarization / pin method defects "+N(p.ChemicalDefect)+" / "+N(p.PolarizationDefect)+" / "+N(p.PinDefect)+" J");
            text.AppendLine("Final closure "+N(p.Closure)+" J; maximum intermediate cumulative closure "+N(Rows.Max(r=>Math.Abs(r.Closure)))+" J");
            text.AppendLine("Cumulative curves start at the selected actual retained boundary. Physical heat is already represented in sensible/chamber accounting and is not subtracted twice. Numerical defects remain distinct; a small final closure can hide intermediate cancellation. Signed electrical work is not a certified full-cycle energy efficiency or usable capacity rating.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,terminal_J,chemical_change_J,polarization_change_J,pin_change_J,sensible_change_J,ambient_export_J,chemical_BE_J,polarization_BE_J,pin_BE_J,physical_heat_J,closure_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.TerminalWork),N(p.ChemicalChange),N(p.PolarizationChange),N(p.PinChange),N(p.SensibleChange),N(p.AmbientExport),N(p.ChemicalDefect),N(p.PolarizationDefect),N(p.PinDefect),N(p.PhysicalHeat),N(p.Closure)));
            return text.ToString();
        }
    }
}
