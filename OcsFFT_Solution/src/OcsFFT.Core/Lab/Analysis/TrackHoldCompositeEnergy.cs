using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldCompositeWork
    {
        public double Start { get; }
        public double End { get; }
        public double SourceDelivered { get; }
        public double FieldIncrement { get; }
        public double ThermalIncrement { get; }
        public double HeatOrAmbientExport { get; }
        public double Defect { get; }
        public double TerminalSum { get; }
        public double Closure => SourceDelivered-FieldIncrement-ThermalIncrement-HeatOrAmbientExport-Defect;
        internal TrackHoldCompositeWork(PhysicalAssemblyRun run,int endpoint)
        {
            Start=run.Samples[endpoint-1].Seconds;
            End=run.Samples[endpoint].Seconds;
            var rows=run.Document.Components.Select(part=>new PowerStageComponentWork(run,part,endpoint)).ToArray();
            SourceDelivered=rows.Sum(p=>p.SourceEmfWork);
            FieldIncrement=rows.Sum(p=>p.FieldIncrement);
            ThermalIncrement=rows.Sum(p=>p.ThermalIncrement);
            HeatOrAmbientExport=rows.Sum(p=>p.HeatOrAmbientExport);
            Defect=rows.Sum(p=>p.MethodDefect);
            TerminalSum=rows.Sum(p=>p.TerminalWork);
        }
    }
    public sealed class TrackHoldCompositeEnergy
    {
        public IReadOnlyList<TrackHoldCompositeWork> Rows { get; }
        public TrackHoldCompositeEnergy(PhysicalAssemblyRun run,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty mixed track/hold network work window required.");
            if(!run.Document.Components.Any(p=>p.Analog?.TrackHold!=null)) throw new ArgumentException("Actual independent track/hold required.");
            foreach(var part in run.Document.Components)
            {
                bool supported=part.Primitive.HasValue||part.Analog?.TrackHold!=null||part.Analog?.GeneralIc!=null;
                if(!supported) throw new ArgumentException("Explicit composite review supports track/hold, endpoint general ICs and primitive source/load/storage only; unsupported branches are not silently omitted.");
            }
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new TrackHoldCompositeWork(run,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual loaded track/hold plus converter network work\n");
            text.AppendLine("All actual EMFs delivered "+N(Rows.Sum(p=>p.SourceDelivered))+" J; electrical field increment "+N(Rows.Sum(p=>p.FieldIncrement))+" J; numerical field BE defect "+N(Rows.Sum(p=>p.Defect))+" J");
            text.AppendLine("All die sensible increments "+N(Rows.Sum(p=>p.ThermalIncrement))+" J; external heat plus signed die/chamber export "+N(Rows.Sum(p=>p.HeatOrAmbientExport))+" J");
            text.AppendLine("Composite closure "+N(Rows.Sum(p=>p.Closure))+" J; maximum interval closure "+N(Rows.Max(p=>Math.Abs(p.Closure)))+" J; maximum all-component terminal Tellegen sum "+N(Rows.Max(p=>Math.Abs(p.TerminalSum)))+" J");
            text.AppendLine("The existing complete component-work adapters account both frontend fields/die and ADC pin fields/die, all reference/start/digital sources and actual load/source resistance. Internal resistor heat is not counted twice once die sensible/ambient terms are used. Converter code changes have no separately modeled microscopic storage energy and no invented conversion energy correction. Signed source absorption is mathematical and not hardware sink qualification. This shared-accounting reconstruction is not independent law verification, convergence evidence or a claim of complete ADC transistor physics.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,all_EMF_delivered_J,field_increment_J,die_increment_J,external_heat_plus_ambient_J,BE_defect_J,closure_J,terminal_Tellegen_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.SourceDelivered),N(p.FieldIncrement),N(p.ThermalIncrement),N(p.HeatOrAmbientExport),N(p.Defect),N(p.Closure),N(p.TerminalSum)));
            return text.ToString();
        }
    }
}
