using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicSourceRow
    {
        public string Component { get; }
        public string Program { get; }
        public string Unit { get; }
        public double Before { get; }
        public double During { get; }
        public int Edges { get; }
        public double FirstActual { get; }
        public double LastActual { get; }
        public string Attribution { get; }
        internal PhotovoltaicSourceRow(AssemblyComponent part,AssemblyDrive drive,string program,string unit,double start,double end)
        {
            Component=part.Id;
            Program=program;
            Unit=unit;
            Before=drive.Before;
            During=drive.During;
            Edges=drive.Timeline?.Edges.Count??(drive.Before==drive.During?0:drive.RampSeconds>0?4:2);
            FirstActual=drive.At(start);
            LastActual=drive.At(end);
            Attribution=drive.Evidence.Source+": "+drive.Evidence.Reference;
        }
    }
    public sealed class PhotovoltaicSourceReview
    {
        public IReadOnlyList<PhotovoltaicSourceRow> Rows { get; }
        public double Start { get; }
        public double End { get; }
        public PhotovoltaicSourceReview(PhysicalAssemblyRun run,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count) throw new ArgumentException("Actual retained source-program window required.");
            if(!run.Document.Components.Any(p=>p.Analog?.Photovoltaic!=null)) throw new ArgumentException("Independent photovoltaic component required.");
            Start=run.Samples[first].Seconds;
            End=run.Samples[end].Seconds;
            var rows=new List<PhotovoltaicSourceRow>();
            foreach(var part in run.Document.Components)
            {
                if(part.Analog?.Photovoltaic!=null)
                {
                    rows.Add(new PhotovoltaicSourceRow(part,part.Drive,"Incident monochromatic irradiance","W/m2",Start,End));
                    rows.Add(new PhotovoltaicSourceRow(part,part.Environment,"Prescribed chamber","K",Start,End));
                }
                else if(part.Primitive==AssemblyPrimitive.VoltageDriver) rows.Add(new PhotovoltaicSourceRow(part,part.Drive,"Finite Thevenin electrical EMF","V",Start,End));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual independent optical / electrical / chamber boundary programs\n");
            text.AppendLine("Retained boundary times ["+N(Start)+", "+N(End)+"] s");
            foreach(var p in Rows)
            {
                text.AppendLine(p.Component+" / "+p.Program+" ["+p.Unit+"]: first / last actual "+N(p.FirstActual)+" / "+N(p.LastActual)+"; scalar before/during "+N(p.Before)+" / "+N(p.During)+"; declared edge count "+p.Edges);
                text.AppendLine("  "+p.Attribution);
            }
            text.AppendLine("The photovoltaic component's Drive is optical irradiance, not a hidden voltage source or current command. Only explicit primitive VoltageDriver components supply electrical EMF. A chamber temperature is an external thermal boundary, not an electrical node. Timeline programs are authoritative; scalar Before/During fields alone cannot encode their plateaus. Actual interval absorption uses midpoint irradiance; physical display uses endpoint irradiance. Both can differ exactly at an event boundary without replaying a fictitious optical history. No source stiffness, sink qualification, ambient heat-pump work or light-source wall-plug efficiency is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string v) => "\""+v.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("component,program,unit,before,during,declared_edges,first_actual,last_actual,attribution\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",Q(p.Component),Q(p.Program),Q(p.Unit),N(p.Before),N(p.During),p.Edges,N(p.FirstActual),N(p.LastActual),Q(p.Attribution)));
            return text.ToString();
        }
    }
}
