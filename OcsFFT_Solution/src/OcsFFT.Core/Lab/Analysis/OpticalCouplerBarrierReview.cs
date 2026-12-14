using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerBarrierRow
    {
        public double Start { get; }
        public double End { get; }
        public string From { get; }
        public string To { get; }
        public double Volts { get; }
        public double LeakageAmps { get; }
        public double DisplacementAmps { get; }
        public double TotalAmps => LeakageAmps+DisplacementAmps;
        public double FieldJoules { get; }
        public double FieldIncrement { get; }
        public double FieldDefect { get; }
        public double HeatJoules { get; }
        public double WorkJoules => (End-Start)*Volts*TotalAmps;
        public double Closure => WorkJoules-HeatJoules-FieldIncrement-FieldDefect;
        internal OpticalCouplerBarrierRow(PhysicalAssemblyRun run,string component,int index,string from,string to)
        {
            var part=run.Document.Components.Single(candidate=>candidate.Id==component);
            var m=part.Analog.OpticalCoupler;
            var p=run.Samples[index];
            var previous=run.Samples[index-1];
            From=from;
            To=to;
            Start=previous.Seconds;
            End=p.Seconds;
            Volts=p.NodeVolts[part.Node(from)]-p.NodeVolts[part.Node(to)];
            double old=previous.NodeVolts[part.Node(from)]-previous.NodeVolts[part.Node(to)],farads=m.V("isolationFarads");
            LeakageAmps=Volts/m.V("isolationOhms");
            DisplacementAmps=farads*(Volts-old)/(End-Start);
            FieldJoules=.5*farads*Volts*Volts;
            FieldIncrement=.5*farads*(Volts*Volts-old*old);
            FieldDefect=.5*farads*(Volts-old)*(Volts-old);
            HeatJoules=(End-Start)*Volts*LeakageAmps;
        }
    }
    public sealed class OpticalCouplerBarrierReview
    {
        public IReadOnlyList<OpticalCouplerBarrierRow> Paths { get; }
        public double NetInputToOutputCharge { get; }
        public double LeakageCharge { get; }
        public double DisplacementCharge { get; }
        public double MaximumSideCurrentResidual { get; }
        public double WorkJoules => Paths.Sum(p=>p.WorkJoules);
        public double HeatJoules => Paths.Sum(p=>p.HeatJoules);
        public double FieldIncrement => Paths.Sum(p=>p.FieldIncrement);
        public double FieldDefect => Paths.Sum(p=>p.FieldDefect);
        public OpticalCouplerBarrierReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty finite-barrier window required.");
            var part=run.Document.Components.Single(candidate=>candidate.Id==component);
            if(part.Analog?.OpticalCoupler==null) throw new ArgumentException("Actual optical device with explicit barrier leakage/C required.");
            var rows=new List<OpticalCouplerBarrierRow>();
            double leakage=0,displacement=0,residual=0;
            for(int index=first+1;index<=end;index++)
            {
                double sum=0;
                foreach(string left in new[] {"A","K"})
                    foreach(string right in new[] {"C","E"})
                    {
                        var row=new OpticalCouplerBarrierRow(run,component,index,left,right);
                        rows.Add(row);
                        double dt=row.End-row.Start;
                        leakage+=dt*row.LeakageAmps;
                        displacement+=dt*row.DisplacementAmps;
                        sum+=row.TotalAmps;
                    }
                var p=run.Samples[index];
                double actualInput=p.TerminalCurrents[component+":A"]+p.TerminalCurrents[component+":K"];
                double actualOutput=p.TerminalCurrents[component+":C"]+p.TerminalCurrents[component+":E"];
                residual=Math.Max(residual,Math.Max(Math.Abs(actualInput-sum),Math.Abs(actualOutput+sum)));
            }
            LeakageCharge=leakage;
            DisplacementCharge=displacement;
            NetInputToOutputCharge=leakage+displacement;
            MaximumSideCurrentResidual=residual;
            Paths=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual finite electrical barrier, NOT an isolation rating\n");
            text.AppendLine("Signed A/K-to-C/E charge "+N(NetInputToOutputCharge)+" C = leakage "+N(LeakageCharge)+" C + displacement "+N(DisplacementCharge)+" C");
            text.AppendLine("All four barrier paths actual work "+N(WorkJoules)+" J; leakage heat "+N(HeatJoules)+" J; field increment "+N(FieldIncrement)+" J; numerical BE defect "+N(FieldDefect)+" J");
            text.AppendLine("Maximum path work closure "+N(Paths.Max(p=>Math.Abs(p.Closure)))+" J; maximum A+K / C+E side-current reconstruction residual "+N(MaximumSideCurrentResidual)+" A");
            text.AppendLine("A/K pair current sum need not be zero because real modeled leakage/displacement crosses the barrier. Only all-four-terminal KCL closes. Light transfers energy without transferring modeled terminal charge, while the explicit barrier R/C does transfer charge. Large leakage resistance is not ideal isolation, certified dielectric withstand, creepage, CMTI or safety. Barrier source work is part of the external network balance; pin common-mode offsets are not discarded.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,from_pin,to_pin,volts,leakage_A,displacement_A,field_J,field_increment_J,BE_defect_J,heat_J,work_J,closure_J\n");
            foreach(var p in Paths)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),p.From,p.To,N(p.Volts),N(p.LeakageAmps),N(p.DisplacementAmps),N(p.FieldJoules),N(p.FieldIncrement),N(p.FieldDefect),N(p.HeatJoules),N(p.WorkJoules),N(p.Closure)));
            return text.ToString();
        }
    }
}
