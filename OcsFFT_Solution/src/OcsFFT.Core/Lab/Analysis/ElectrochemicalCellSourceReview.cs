using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellSourceRow
    {
        public string Component { get; }
        public string PositiveNode { get; }
        public string NegativeNode { get; }
        public double SeriesOhms { get; }
        public double EmfWork { get; }
        public double TerminalWorkInto { get; }
        public double SeriesHeat { get; }
        public double Closure => TerminalWorkInto+EmfWork-SeriesHeat;
        public double PeakAmps { get; }
        public double AbsorbedEmfWork { get; }
        internal ElectrochemicalCellSourceRow(PhysicalAssemblyRun run,AssemblyComponent part,int first,int last)
        {
            Component=part.Id;
            PositiveNode=part.Node("P");
            NegativeNode=part.Node("N");
            SeriesOhms=part.SeriesOhms;
            double emf=0,terminal=0,heat=0,peak=0,absorbed=0;
            for(int index=first+1;index<=last;index++)
            {
                var receipt=new PowerStageComponentWork(run,part,index);
                emf+=receipt.SourceEmfWork;
                terminal+=receipt.TerminalWork;
                heat+=receipt.HeatOrAmbientExport;
                if(receipt.SourceEmfWork<0) absorbed-=receipt.SourceEmfWork;
                peak=Math.Max(peak,Math.Abs(run.Samples[index].TerminalCurrents[part.Id+":P"]));
            }
            EmfWork=emf;
            TerminalWorkInto=terminal;
            SeriesHeat=heat;
            PeakAmps=peak;
            AbsorbedEmfWork=absorbed;
        }
    }
    public sealed class ElectrochemicalCellSourceReview
    {
        public IReadOnlyList<ElectrochemicalCellSourceRow> Sources { get; }
        public ElectrochemicalCellSourceReview(PhysicalAssemblyRun run,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty finite-source work window required.");
            if(!run.Document.Components.Any(p=>p.Analog?.ElectrochemicalCell!=null)) throw new ArgumentException("Actual independent electrochemical-cell circuit required.");
            var sources=run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver).ToArray();
            if(sources.Length==0) throw new ArgumentException("No explicit finite voltage-source primitives in actual graph.");
            Sources=Array.AsReadOnly(sources.Select(p=>new ElectrochemicalCellSourceRow(run,p,first,end)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual electrochemical-cell circuit finite source work, including control and signal supplies\n");
            foreach(var row in Sources) text.AppendLine(row.Component+" ["+row.PositiveNode+", "+row.NegativeNode+"] | actual series "+N(row.SeriesOhms)+" ohm | EMF delivered "+N(row.EmfWork)+" J | terminal into source "+N(row.TerminalWorkInto)+" J | series heat "+N(row.SeriesHeat)+" J | source balance "+N(row.Closure)+" J | peak terminal "+N(row.PeakAmps)+" A | gross EMF absorption "+N(row.AbsorbedEmfWork)+" J");
            text.AppendLine("Actual source primitives are enumerated by construction rather than recipe names. Net delivered EMF work includes positive delivery and negative absorption; gross absorption is reported separately and is not erased by cancellation. Source terminal work points INTO the complete source+series-R element, hence terminal work + delivered EMF = series heat. Terminal field charging and stored chemical and polarization inventory can exchange energy with actual finite electrical sources. Ambient exports are separate and are not an electrical source primitive. This review does not assert that an arbitrary bench source can physically sink the reported absorption or has the modeled bandwidth.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("source,positive_node,negative_node,series_ohm,emf_delivered_J,terminal_into_J,series_heat_J,balance_J,peak_A,gross_absorbed_emf_J\n");
            foreach(var row in Sources) text.AppendLine(string.Join(",",Q(row.Component),Q(row.PositiveNode),Q(row.NegativeNode),N(row.SeriesOhms),N(row.EmfWork),N(row.TerminalWorkInto),N(row.SeriesHeat),N(row.Closure),N(row.PeakAmps),N(row.AbsorbedEmfWork)));
            return text.ToString();
        }
    }
}
