using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static class ProjectPhysicalSchedule
    {
        public static AssemblyDrive Timeline(string text,string attribution)
        {
            var rows=Rows(text);
            if(rows.Count<2) throw new ArgumentException("Timeline requires initial,value followed by one or more time,value rows.");
            var first=Fields(rows[0],2);
            if(first[0]!="initial") throw new ArgumentException("Timeline begins with exactly initial,value; no initial boundary is inferred from the first edge.");
            double initial=Number(first[1]);
            var edges=new List<AssemblyDriveEdge>();
            for(int i=1;i<rows.Count;i++)
            {
                var fields=Fields(rows[i],2);
                edges.Add(new AssemblyDriveEdge(Number(fields[0]),Number(fields[1])));
            }
            var source=Evidence(attribution);
            return new AssemblyDrive(new AssemblyDriveTimeline(initial,edges,source));
        }
        public static AssemblyDrive Pulse(double before,double during,double on,double off,double ramp,string attribution)
        {
            return new AssemblyDrive(before,during,on,off,Evidence(attribution),ramp);
        }
        public static string Export(AssemblyDrive drive)
        {
            if(drive==null) throw new ArgumentNullException(nameof(drive));
            var text=new StringBuilder();
            if(drive.Timeline!=null)
            {
                text.Append("initial,").AppendLine(N(drive.Timeline.Initial));
                foreach(var edge in drive.Timeline.Edges) text.Append(N(edge.Seconds)).Append(',').AppendLine(N(edge.ValueAfter));
            }
            else
            {
                text.AppendLine("# A pulse/ramp is retained, not flattened into a staircase timeline.");
                text.Append("# before=").Append(N(drive.Before)).Append(" during=").Append(N(drive.During)).Append(" on=").Append(N(drive.On)).Append(" off=").Append(N(drive.Off)).Append(" ramp=").AppendLine(N(drive.RampSeconds));
                text.Append("initial,").AppendLine(N(drive.Before));
                if(drive.RampSeconds==0&&drive.On>0)
                {
                    text.Append(N(drive.On)).Append(',').AppendLine(N(drive.During));
                    text.Append(N(drive.Off)).Append(',').AppendLine(N(drive.Before));
                }
                else text.AppendLine("# Use the pulse/ramp editor to retain edge ramps or a time-zero pulse; this template is intentionally not directly importable.");
            }
            return text.ToString();
        }
        public static IReadOnlyList<SwitchActuationCommand> SwitchCommands(string text)
        {
            var rows=Rows(text);
            if(rows.Count>256) throw new ArgumentException("At most 256 explicit mechanical commands supported; an empty list retains the rest state.");
            var result=new List<SwitchActuationCommand>();
            for(int i=0;i<rows.Count;i++)
            {
                var fields=Fields(rows[i],6);
                if(!Enum.TryParse(fields[2],false,out SwitchCommandKind kind)||!Enum.IsDefined(kind)) throw new ArgumentException("Unknown switch command kind on row "+(i+1));
                int position=Integer(fields[3]);
                int? pole=fields[4]=="all"?null:Integer(fields[4]);
                double field=Number(fields[5]);
                result.Add(new SwitchActuationCommand(fields[0],Number(fields[1]),kind,position,pole,field));
            }
            return result.AsReadOnly();
        }
        public static string ExportCommands(SwitchActuationPlan plan)
        {
            if(plan==null) throw new ArgumentNullException(nameof(plan));
            var text=new StringBuilder("# id,time_s,kind,position,pole_or_all,field_T\n");
            foreach(var command in plan.Commands)
                text.Append(command.Id).Append(',').Append(N(command.Seconds)).Append(',').Append(command.Kind).Append(',').Append(command.Position).Append(',')
                    .Append(command.Pole.HasValue?command.Pole.Value.ToString(CultureInfo.InvariantCulture):"all").Append(',').AppendLine(N(command.FieldTesla));
            return text.ToString();
        }
        public static AssemblyDrive Square(double initial,double active,double firstEdge,double highSeconds,double lowSeconds,int cycles,string attribution)
        {
            if(cycles<1||cycles>1024) throw new ArgumentException("One to 1024 complete explicit source cycles supported.");
            if(!double.IsFinite(firstEdge)||firstEdge<1e-10||!double.IsFinite(highSeconds)||highSeconds<1e-10||!double.IsFinite(lowSeconds)||lowSeconds<1e-10)
                throw new ArgumentException("Representable positive explicit square-wave timing required.");
            var edges=new List<AssemblyDriveEdge>();
            for(int i=0;i<cycles;i++)
            {
                double start=firstEdge+i*(highSeconds+lowSeconds);
                edges.Add(new AssemblyDriveEdge(start,active));
                edges.Add(new AssemblyDriveEdge(start+highSeconds,initial));
            }
            return new AssemblyDrive(new AssemblyDriveTimeline(initial,edges,Evidence(attribution)));
        }
        public static AssemblyDrive Shift(AssemblyDrive source,double seconds)
        {
            if(source==null||!double.IsFinite(seconds)) throw new ArgumentException("Retained boundary and finite explicit clock shift required.");
            if(source.Timeline!=null)
                return new AssemblyDrive(new AssemblyDriveTimeline(source.Timeline.Initial,source.Timeline.Edges.Select(e=>new AssemblyDriveEdge(e.Seconds+seconds,e.ValueAfter)),source.Evidence));
            return new AssemblyDrive(source.Before,source.During,source.On+seconds,source.Off+seconds,source.Evidence,source.RampSeconds);
        }
        public static string Review(AssemblyDrive source,double duration,string unit)
        {
            if(source==null||!double.IsFinite(duration)||duration<=0||duration>10||string.IsNullOrWhiteSpace(unit)) throw new ArgumentException("Explicit retained boundary, duration and unit required.");
            var text=new StringBuilder("Prescribed external boundary review\n");
            text.Append("Initial boundary: ").Append(N(source.At(0))).Append(' ').AppendLine(unit);
            text.Append("Final boundary: ").Append(N(source.At(duration))).Append(' ').AppendLine(unit);
            if(source.Timeline!=null)
            {
                foreach(var edge in source.Timeline.Edges)
                    text.Append(edge.Seconds<=duration?"IN RUN ":"AFTER RUN ").Append(N(edge.Seconds)).Append(" s → ").Append(N(edge.ValueAfter)).Append(' ').AppendLine(unit);
            }
            else
            {
                text.Append("Pulse on/off: ").Append(N(source.On)).Append(" / ").Append(N(source.Off)).Append(" s; ramp ").Append(N(source.RampSeconds)).AppendLine(" s");
                if(source.Off+source.RampSeconds>duration) text.AppendLine("Run ends before the prescribed return edge/ramp has completed. The schedule is retained, not silently shortened.");
            }
            text.Append("Attribution: ").AppendLine(source.Evidence.Reference);
            text.AppendLine("This is an external prescribed source/environment, not a measured response or a replacement for the device's internal thermal/mechanical/electrical dynamics.");
            return text.ToString();
        }
        private static Provenance Evidence(string attribution)
        {
            if(string.IsNullOrWhiteSpace(attribution)||attribution.Length>1500) throw new ArgumentException("Explicit bounded user schedule attribution required; manufacturer evidence is not fabricated.");
            return new Provenance(SourceKind.UserDefined,attribution);
        }
        private static List<string> Rows(string text)
        {
            if(text==null||text.Length>131072) throw new ArgumentException("Bounded plain-text physical schedule required.");
            var result=text.Replace("\r\n","\n").Replace("\r","\n").Split('\n').Select(s=>s.Trim()).Where(s=>s.Length>0&&!s.StartsWith("#",StringComparison.Ordinal)).ToList();
            if(result.Count>2049) throw new ArgumentException("Physical schedule exceeds bounded explicit edge inventory.");
            return result;
        }
        private static string[] Fields(string row,int count)
        {
            var fields=row.Split(',').Select(s=>s.Trim()).ToArray();
            if(fields.Length!=count||fields.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Physical schedule row requires exactly "+count+" nonempty unquoted fields.");
            return fields;
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI schedule value required: "+text);
            return value;
        }
        private static int Integer(string text)
        {
            if(!int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)) throw new ArgumentException("Explicit integer schedule position/pole required.");
            return value;
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
