using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialBusBranchRow
    {
        public int Index { get; }
        public double Start { get; }
        public double End { get; }
        public double Volts { get; }
        public double Amps { get; }
        public double TerminalWork { get; }
        public double FieldEnergy { get; }
        public double FieldIncrement { get; }
        public double HeatWork { get; }
        public double MethodDefect { get; }
        public double EmfDeliveredWork { get; }
        public double ConstitutiveResidual { get; }
        public double Closure => TerminalWork+EmfDeliveredWork-FieldIncrement-HeatWork-MethodDefect;
        internal DifferentialBusBranchRow(PhysicalAssemblyRun run,AssemblyComponent part,int index)
        {
            var point=run.Samples[index];
            var previous=run.Samples[index-1];
            Index=index;
            Start=previous.Seconds;
            End=point.Seconds;
            double dt=End-Start;
            Volts=point.NodeVolts[part.Node("P")]-point.NodeVolts[part.Node("N")];
            double old=previous.NodeVolts[part.Node("P")]-previous.NodeVolts[part.Node("N")];
            Amps=point.TerminalCurrents[part.Id+":P"];
            TerminalWork=dt*Volts*Amps;
            switch(part.Primitive)
            {
                case AssemblyPrimitive.Resistor:
                    HeatWork=dt*Amps*Amps*part.Value.Typ;
                    ConstitutiveResidual=Volts-part.Value.Typ*Amps;
                    break;
                case AssemblyPrimitive.Capacitor:
                    FieldEnergy=.5*part.Value.Typ*Volts*Volts;
                    FieldIncrement=.5*part.Value.Typ*(Volts*Volts-old*old);
                    MethodDefect=.5*part.Value.Typ*(Volts-old)*(Volts-old);
                    ConstitutiveResidual=Amps-part.Value.Typ*(Volts-old)/dt;
                    break;
                case AssemblyPrimitive.Inductor:
                    double oldAmps=previous.HasIntervalReceipt?previous.TerminalCurrents[part.Id+":P"]:0;
                    FieldEnergy=.5*part.Value.Typ*Amps*Amps;
                    FieldIncrement=.5*part.Value.Typ*(Amps*Amps-oldAmps*oldAmps);
                    MethodDefect=.5*part.Value.Typ*(Amps-oldAmps)*(Amps-oldAmps);
                    HeatWork=dt*part.SeriesOhms*Amps*Amps;
                    ConstitutiveResidual=Volts-part.SeriesOhms*Amps-part.Value.Typ*(Amps-oldAmps)/dt;
                    break;
                case AssemblyPrimitive.VoltageDriver:
                    double emf=part.Drive.At((Start+End)*.5);
                    EmfDeliveredWork=-dt*emf*Amps;
                    HeatWork=dt*part.SeriesOhms*Amps*Amps;
                    ConstitutiveResidual=Volts-emf-part.SeriesOhms*Amps;
                    break;
                default:
                    throw new ArgumentException("Explicit supported independent bus primitive required.");
            }
        }
    }
    public sealed class DifferentialBusBranchReview
    {
        public string Branch { get; }
        public string PositiveNode { get; }
        public string NegativeNode { get; }
        public AssemblyPrimitive Kind { get; }
        public string ConstitutiveResidualUnit => Kind==AssemblyPrimitive.Capacitor?"A":"V";
        public IReadOnlyList<DifferentialBusBranchRow> Rows { get; }
        public double TerminalWork => Rows.Sum(p=>p.TerminalWork);
        public double FieldIncrement => Rows.Sum(p=>p.FieldIncrement);
        public double HeatWork => Rows.Sum(p=>p.HeatWork);
        public double MethodDefect => Rows.Sum(p=>p.MethodDefect);
        public double EmfDeliveredWork => Rows.Sum(p=>p.EmfDeliveredWork);
        public double Closure => TerminalWork+EmfDeliveredWork-FieldIncrement-HeatWork-MethodDefect;
        public DifferentialBusBranchReview(PhysicalAssemblyRun run,string branch,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty passive/source branch window required.");
            if(!run.Document.Components.Any(p=>p.Analog?.DifferentialLink!=null)) throw new ArgumentException("Retained actual differential bus required.");
            var part=run.Document.Components.Single(p=>p.Id==branch);
            if(!part.Primitive.HasValue) throw new ArgumentException("Select an actual external primitive, not an IC or inferred nominal load.");
            Branch=branch;
            PositiveNode=part.Node("P");
            NegativeNode=part.Node("N");
            Kind=part.Primitive.Value;
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new DifferentialBusBranchRow(run,part,i)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Branch+" actual external differential-bus branch\n");
            text.AppendLine(Kind+" | P="+PositiveNode+"; N="+NegativeNode+"; accepted intervals "+Rows.Count);
            text.AppendLine("Signed terminal work absorbed "+N(TerminalWork)+" J; source EMF delivered work "+N(EmfDeliveredWork)+" J; actual resistance heat "+N(HeatWork)+" J");
            text.AppendLine("Actual field increment "+N(FieldIncrement)+" J; BE numerical defect "+N(MethodDefect)+" J; branch work closure "+N(Closure)+" J");
            text.AppendLine("Maximum constitutive residual "+N(Rows.Max(p=>Math.Abs(p.ConstitutiveResidual)))+" "+ConstitutiveResidualUnit+"; maximum interval work closure "+N(Rows.Max(p=>Math.Abs(p.Closure)))+" J");
            text.AppendLine("Maximum retained magnitude current "+N(Rows.Max(p=>Math.Abs(p.Amps)))+" A; retained voltage extrema "+N(Rows.Min(p=>p.Volts))+" / "+N(Rows.Max(p=>p.Volts))+" V");
            text.AppendLine("All signs use actual P-to-N graph orientation. A resistor can be termination, bias, return or load only by its wiring, not its identity string. Inductor winding series heat is separate from magnetic field increment. Source work may be absorbed with negative delivered sign; no hardware sink/current limit is inferred. Initial field assumptions are not power receipts; numerical defect is not heat.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,start_s,end_s,volts,amps,terminal_J,field_J,field_increment_J,heat_J,BE_defect_J,emf_delivered_J,work_closure_J,law_residual_"+ConstitutiveResidualUnit+"\n");
            foreach(var row in Rows)
                text.AppendLine(string.Join(",",row.Index,N(row.Start),N(row.End),N(row.Volts),N(row.Amps),N(row.TerminalWork),N(row.FieldEnergy),N(row.FieldIncrement),N(row.HeatWork),N(row.MethodDefect),N(row.EmfDeliveredWork),N(row.Closure),N(row.ConstitutiveResidual)));
            return text.ToString();
        }
    }
}
