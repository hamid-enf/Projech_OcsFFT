using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerNetworkRow
    {
        public double Start { get; }
        public double End { get; }
        public double EmfDelivered { get; }
        public double ExternalHeat { get; }
        public double ElectricalFieldIncrement { get; }
        public double OpticalIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double EscapedLight { get; }
        public double MethodDefect { get; }
        public double TerminalTellegen { get; }
        public double Closure => EmfDelivered-ExternalHeat-ElectricalFieldIncrement-OpticalIncrement-ThermalIncrement-AmbientWork-EscapedLight-MethodDefect;
        internal OpticalCouplerNetworkRow(PhysicalAssemblyRun run,int index)
        {
            var links=run.Document.Components.Where(p=>p.Analog?.OpticalCoupler!=null).ToArray();
            if(links.Length==0||run.Document.Components.Any(p=>p.Analog!=null&&p.Analog.OpticalCoupler==null)||run.Document.Components.Any(p=>p.Analog==null&&!p.Primitive.HasValue)) throw new ArgumentException("Independent optical network review supports actual optical links and explicit primitives only.");
            Start=run.Samples[index-1].Seconds;
            End=run.Samples[index].Seconds;
            double source=0,external=0,field=0,optical=0,thermal=0,ambient=0,escape=0,defect=0,terminal=0;
            foreach(var part in run.Document.Components)
            {
                if(part.Analog?.OpticalCoupler!=null)
                {
                    var p=new OpticalCouplerInterval(run,part.Id,index);
                    field+=p.FieldIncrement;
                    optical+=p.OpticalIncrement;
                    thermal+=p.ThermalIncrement;
                    ambient+=p.AmbientWork;
                    escape+=p.Step*p.Escaped;
                    defect+=p.FieldDefect;
                    terminal+=p.TerminalWork;
                }
                else
                {
                    var p=new PowerStageComponentWork(run,part,index);
                    source+=p.SourceEmfWork;
                    external+=p.HeatOrAmbientExport;
                    field+=p.FieldIncrement;
                    defect+=p.MethodDefect;
                    terminal+=p.TerminalWork;
                }
            }
            EmfDelivered=source;
            ExternalHeat=external;
            ElectricalFieldIncrement=field;
            OpticalIncrement=optical;
            ThermalIncrement=thermal;
            AmbientWork=ambient;
            EscapedLight=escape;
            MethodDefect=defect;
            TerminalTellegen=terminal;
        }
    }
    public sealed class OpticalCouplerNetworkReview
    {
        public IReadOnlyList<OpticalCouplerNetworkRow> Rows { get; }
        public double Closure => Rows.Sum(p=>p.Closure);
        public OpticalCouplerNetworkReview(PhysicalAssemblyRun run,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty optical network work window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new OpticalCouplerNetworkRow(run,i)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual complete external electrical / internal optical / two-die network energy\n");
            text.AppendLine("All finite source EMFs delivered "+N(Rows.Sum(p=>p.EmfDelivered))+" J; external resistor/source-series heat "+N(Rows.Sum(p=>p.ExternalHeat))+" J");
            text.AppendLine("Electrical field increment "+N(Rows.Sum(p=>p.ElectricalFieldIncrement))+" J; optical inventory increment "+N(Rows.Sum(p=>p.OpticalIncrement))+" J; die energy increment "+N(Rows.Sum(p=>p.ThermalIncrement))+" J");
            text.AppendLine("Signed chamber export "+N(Rows.Sum(p=>p.AmbientWork))+" J; escaped optical export "+N(Rows.Sum(p=>p.EscapedLight))+" J; numerical field BE defect "+N(Rows.Sum(p=>p.MethodDefect))+" J");
            text.AppendLine("Network closure "+N(Closure)+" J; maximum interval closure "+N(Rows.Max(p=>Math.Abs(p.Closure)))+" J; maximum absolute Tellegen terminal-work sum "+N(Rows.Max(p=>Math.Abs(p.TerminalTellegen)))+" J");
            text.AppendLine("Input LED source, output bias source and barrier-offset source are all included with their actual signs. Internal LED heat, detector heat and absorbed photons are not double-counted after sensible-energy/ambient exchange. Optical coupling does not supply unlimited output power: detector current requires actual detector-circuit work. Initial inventories are accounted through changes; mathematical source absorption is not hardware sink qualification.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,source_delivered_J,external_heat_J,electrical_field_increment_J,optical_increment_J,thermal_increment_J,ambient_J,escaped_light_J,BE_defect_J,network_closure_J,terminal_tellegen_J\n");
            foreach(var p in Rows)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.EmfDelivered),N(p.ExternalHeat),N(p.ElectricalFieldIncrement),N(p.OpticalIncrement),N(p.ThermalIncrement),N(p.AmbientWork),N(p.EscapedLight),N(p.MethodDefect),N(p.Closure),N(p.TerminalTellegen)));
            return text.ToString();
        }
    }
}
