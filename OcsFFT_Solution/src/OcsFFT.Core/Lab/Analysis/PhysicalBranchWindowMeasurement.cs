using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalBranchWindowMeasurement
    {
        public string Component { get; }
        public string Branch { get; }
        public double From { get; }
        public double To { get; }
        public double Coverage { get; }
        public int ContributingIntervals { get; }
        public double MeanVoltage { get; }
        public double MeanCurrent { get; }
        public double RmsVoltage { get; }
        public double RmsCurrent { get; }
        public double MinimumVoltage { get; }
        public double MaximumVoltage { get; }
        public double MinimumCurrent { get; }
        public double MaximumCurrent { get; }
        public double Charge { get; }
        public double AbsorbedWork { get; }
        public double DeliveredWork { get; }
        public double NetWork => AbsorbedWork-DeliveredWork;
        public double CurrentThreshold { get; }
        public double TimeAboveCurrentMagnitude { get; }
        public double LongestAboveCurrentMagnitude { get; }
        public double? FirstAboveCurrentMagnitude { get; }
        public double? LastAboveCurrentMagnitude { get; }
        public bool StartsInsideAcceptedInterval { get; }
        public bool EndsInsideAcceptedInterval { get; }
        private PhysicalBranchWindowMeasurement(ProjectPhysicalRun run,string componentId,string branchId,double from,double to,double currentThreshold)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted infrastructure intervals required.");
            if(!double.IsFinite(from)||!double.IsFinite(to)||from<run.Samples[0].Seconds||to>run.Samples.Last().Seconds||to<=from)
                throw new ArgumentException("Explicit strictly increasing window entirely inside accepted history required.");
            if(!double.IsFinite(currentThreshold)||currentThreshold<0) throw new ArgumentException("Finite nonnegative current magnitude threshold required.");
            var component=run.Run.Document.Components.SingleOrDefault(c=>c.Id==componentId&&c.Infrastructure!=null)??throw new ArgumentException("Select an actual retained infrastructure/passive-equivalent solver component.");
            var branch=component.Infrastructure.Branches.SingleOrDefault(b=>b.Id==branchId)??throw new ArgumentException("Select an actual attributed retained branch.");
            Component=componentId;
            Branch=branchId;
            From=from;
            To=to;
            CurrentThreshold=currentThreshold;
            double integralV=0,integralI=0,integralV2=0,integralI2=0,absorbed=0,delivered=0,above=0,longest=0,streak=0,coverage=0;
            double minV=double.PositiveInfinity,maxV=double.NegativeInfinity,minI=double.PositiveInfinity,maxI=double.NegativeInfinity;
            double? firstAbove=null,lastAbove=null;
            int intervals=0;
            bool startsInside=false,endsInside=false;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var before=run.Run.Samples[index-1];
                var after=run.Run.Samples[index];
                double left=Math.Max(from,before.Seconds),right=Math.Min(to,after.Seconds);
                if(right<=left) continue;
                var receipt=new PhysicalBranchReceipt(component,branch,before,after);
                double duration=right-left;
                if(intervals==0) startsInside=left>before.Seconds;
                endsInside=right<after.Seconds;
                intervals++;
                coverage+=duration;
                integralV+=receipt.Voltage*duration;
                integralI+=receipt.Current*duration;
                integralV2+=receipt.Voltage*receipt.Voltage*duration;
                integralI2+=receipt.Current*receipt.Current*duration;
                double work=receipt.Power*duration;
                if(work>=0) absorbed+=work;
                else delivered-=work;
                minV=Math.Min(minV,receipt.Voltage);
                maxV=Math.Max(maxV,receipt.Voltage);
                minI=Math.Min(minI,receipt.Current);
                maxI=Math.Max(maxI,receipt.Current);
                if(Math.Abs(receipt.Current)>currentThreshold)
                {
                    firstAbove??=left;
                    lastAbove=right;
                    above+=duration;
                    streak+=duration;
                    longest=Math.Max(longest,streak);
                }
                else streak=0;
            }
            if(intervals==0||coverage<=0) throw new ArgumentException("Window has no accepted interval coverage.");
            double tolerance=1e-12*Math.Max(1,to-from);
            if(Math.Abs(coverage-(to-from))>tolerance) throw new ArgumentException("Accepted history leaves a gap in the requested measurement window.");
            foreach(double value in new[] {integralV,integralI,integralV2,integralI2,absorbed,delivered,above,longest})
                if(!double.IsFinite(value)) throw new ArgumentException("Branch-window accumulation exceeds finite arithmetic support.");
            Coverage=coverage;
            ContributingIntervals=intervals;
            MeanVoltage=integralV/coverage;
            MeanCurrent=integralI/coverage;
            RmsVoltage=Math.Sqrt(integralV2/coverage);
            RmsCurrent=Math.Sqrt(integralI2/coverage);
            MinimumVoltage=minV;
            MaximumVoltage=maxV;
            MinimumCurrent=minI;
            MaximumCurrent=maxI;
            Charge=integralI;
            AbsorbedWork=absorbed;
            DeliveredWork=delivered;
            TimeAboveCurrentMagnitude=above;
            LongestAboveCurrentMagnitude=longest;
            FirstAboveCurrentMagnitude=firstAbove;
            LastAboveCurrentMagnitude=lastAbove;
            StartsInsideAcceptedInterval=startsInside;
            EndsInsideAcceptedInterval=endsInside;
        }
        public static PhysicalBranchWindowMeasurement Measure(ProjectPhysicalRun run,string component,string branch,double from,double to,double currentThreshold)
        {
            return new PhysicalBranchWindowMeasurement(run,component,branch,from,to,currentThreshold);
        }
        public string Describe()
        {
            var text=new StringBuilder("Infrastructure branch accepted-interval window measurement\n");
            text.Append(Component).Append('/').AppendLine(Branch);
            Line("Window start",From,"s");
            Line("Window end",To,"s");
            Line("Represented coverage",Coverage,"s");
            text.Append("Contributing accepted intervals: ").Append(ContributingIntervals).AppendLine();
            Line("Mean voltage",MeanVoltage,"V");
            Line("RMS voltage",RmsVoltage,"V");
            Line("Minimum voltage",MinimumVoltage,"V");
            Line("Maximum voltage",MaximumVoltage,"V");
            Line("Mean into-positive current",MeanCurrent,"A");
            Line("RMS current",RmsCurrent,"A");
            Line("Minimum signed current",MinimumCurrent,"A");
            Line("Maximum signed current",MaximumCurrent,"A");
            Line("Signed charge",Charge,"C");
            Line("Absorbed work",AbsorbedWork,"J");
            Line("Delivered work",DeliveredWork,"J");
            Line("Net absorbed work",NetWork,"J");
            Line("Absolute-current strict threshold",CurrentThreshold,"A");
            Line("Represented time above threshold",TimeAboveCurrentMagnitude,"s");
            Line("Longest represented above-threshold streak",LongestAboveCurrentMagnitude,"s");
            text.Append("First above threshold: ").AppendLine(FirstAboveCurrentMagnitude.HasValue?N(FirstAboveCurrentMagnitude.Value)+" s":"none in accepted window");
            text.Append("Last above-threshold endpoint: ").AppendLine(LastAboveCurrentMagnitude.HasValue?N(LastAboveCurrentMagnitude.Value)+" s":"none in accepted window");
            text.Append("Window starts inside accepted interval: ").Append(StartsInsideAcceptedInterval).Append("; ends inside: ").Append(EndsInsideAcceptedInterval).AppendLine();
            text.AppendLine("Voltage, branch current and power are represented as held accepted-endpoint values over each preceding interval. Partial edge intervals are weighted by overlap duration, not interpolated or re-solved. Threshold times are boundaries of that representation, not localized analog crossing times or device safe-operating-area qualification. Stored-energy differences are intentionally not prorated across partial intervals.");
            return text.ToString();
            void Line(string label,double value,string unit) => text.Append(label).Append(": ").Append(N(value)).Append(' ').AppendLine(unit);
        }
        public string Csv()
        {
            return "component,branch,from_s,to_s,coverage_s,intervals,mean_V,RMS_V,min_V,max_V,mean_A,RMS_A,min_A,max_A,charge_C,absorbed_J,delivered_J,net_J,abs_current_threshold_A,time_above_s,longest_above_s,first_above_s,last_above_s\n"
                +string.Join(",",Q(Component),Q(Branch),N(From),N(To),N(Coverage),ContributingIntervals.ToString(CultureInfo.InvariantCulture),N(MeanVoltage),N(RmsVoltage),N(MinimumVoltage),N(MaximumVoltage),N(MeanCurrent),N(RmsCurrent),N(MinimumCurrent),N(MaximumCurrent),N(Charge),N(AbsorbedWork),N(DeliveredWork),N(NetWork),N(CurrentThreshold),N(TimeAboveCurrentMagnitude),N(LongestAboveCurrentMagnitude),FirstAboveCurrentMagnitude.HasValue?N(FirstAboveCurrentMagnitude.Value):"",LastAboveCurrentMagnitude.HasValue?N(LastAboveCurrentMagnitude.Value):"")+"\n";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
    }
}
