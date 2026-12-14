using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitEnergyRow
    {
        public string Element { get; }
        public IcCircuitElementKind Kind { get; }
        public double TerminalJoules { get; }
        public double HeatJoules { get; }
        public double FieldIncrement { get; }
        public double Defect { get; }
        public double PeakAmps { get; }
        public double MaximumIdentity { get; }
        internal IcCircuitEnergyRow(string element,IReadOnlyList<IcCircuitElement> rows)
        {
            Element=element;
            Kind=rows[0].Kind;
            if(rows.Any(p=>p.Kind!=Kind)) throw new ArgumentException("An actual branch cannot change element kind within a retained trajectory.");
            TerminalJoules=rows.Sum(p=>p.TerminalWork);
            HeatJoules=rows.Sum(p=>p.HeatWork);
            FieldIncrement=rows.Sum(p=>p.FieldIncrement);
            Defect=rows.Sum(p=>p.Defect);
            PeakAmps=rows.Max(p=>Math.Abs(p.Amps));
            MaximumIdentity=rows.Max(p=>Math.Abs(p.EnergyIdentity));
        }
    }
    public sealed class IcCircuitEnergy
    {
        public IReadOnlyList<IcCircuitEnergyRow> Rows { get; }
        public double TerminalWork { get; }
        public double ReconstructedWork { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double CombinedClosure => TerminalWork-Rows.Sum(p=>p.FieldIncrement+p.Defect)-ThermalIncrement-AmbientWork;
        public IcCircuitEnergy(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty equivalent-circuit energy window required.");
            var graphs=Enumerable.Range(first+1,end-first).Select(i=>new IcCircuitGraph(run,component,i)).ToArray();
            var intervals=Enumerable.Range(first+1,end-first).Select(i=>new GeneralIcInterval(run,component,i)).ToArray();
            Rows=Array.AsReadOnly(graphs.SelectMany(p=>p.Elements).GroupBy(p=>p.Id,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>new IcCircuitEnergyRow(g.Key,g.ToArray())).ToArray());
            TerminalWork=graphs.Sum(p=>p.ActualWork);
            ReconstructedWork=graphs.Sum(p=>p.ElementWork);
            ThermalIncrement=intervals.Sum(p=>p.ThermalIncrement);
            AmbientWork=intervals.Sum(p=>p.AmbientWork);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual general IC branch-resolved energy inventory\n");
            foreach(var row in Rows) text.AppendLine(row.Element+" | "+row.Kind+" | terminal/heat "+N(row.TerminalJoules)+" / "+N(row.HeatJoules)+" J | field/BE "+N(row.FieldIncrement)+" / "+N(row.Defect)+" J | peak "+N(row.PeakAmps)+" A | max element identity "+N(row.MaximumIdentity)+" J");
            text.AppendLine("Actual/reconstructed all-pin work "+N(TerminalWork)+" / "+N(ReconstructedWork)+" J; die increment "+N(ThermalIncrement)+" J; signed ambient export "+N(AmbientWork)+" J; combined closure "+N(CombinedClosure)+" J");
            text.AppendLine("Branch resistor heat is internal die generation, not an additional export after die/ambient terms. Capacitor BE defect is numerical and is not deposited as die heat. Current-bias work is physical heat only within this declared macro. The reconstruction shares GeneralIcInterval; its algebra identity is not a manufacturer energy measurement. No current/energy receipt is fabricated at initialization.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("element,kind,terminal_J,heat_J,field_increment_J,BE_defect_J,peak_A,max_identity_J\n");
            foreach(var row in Rows) text.AppendLine(string.Join(",",row.Element,row.Kind,N(row.TerminalJoules),N(row.HeatJoules),N(row.FieldIncrement),N(row.Defect),N(row.PeakAmps),N(row.MaximumIdentity)));
            return text.ToString();
        }
    }
}
