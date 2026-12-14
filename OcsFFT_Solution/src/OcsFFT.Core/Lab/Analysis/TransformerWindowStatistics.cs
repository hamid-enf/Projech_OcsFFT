using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TransformerWindingStatistics
    {
        public int Winding { get; internal set; }
        public double MeanAmps { get; internal set; }
        public double RmsAmps { get; internal set; }
        public double AcRmsAmps { get; internal set; }
        public double MeanVolts { get; internal set; }
        public double RmsVolts { get; internal set; }
        public double AcRmsVolts { get; internal set; }
        public double MinimumAmps { get; internal set; }
        public double MaximumAmps { get; internal set; }
        public double MeanWindingTerminalWatts { get; internal set; }
        public double EstimatedCopperWatts { get; internal set; }
    }
    public sealed class TransformerWindowStatistics
    {
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public int IntersectedAcceptedIntervals { get; }
        public double MaximumAcceptedIntervalSeconds { get; }
        public double MeanCoreTesla { get; }
        public double RmsCoreTesla { get; }
        public double CoreEndMinusStartTesla { get; }
        public IReadOnlyList<TransformerWindingStatistics> Windings { get; }
        public TransformerWindowStatistics(TransformerFixtureRun run,double startSeconds,double endSeconds)
        {
            if(run==null||!double.IsFinite(startSeconds)||!double.IsFinite(endSeconds)||startSeconds<0||endSeconds>run.Samples.Last().Seconds||endSeconds<=startSeconds)
                throw new ArgumentException("Nonempty statistics interval inside the full accepted transformer history required.");
            StartSeconds=startSeconds;
            EndSeconds=endSeconds;
            int count=run.Fixture.Value.Magnetic.WindingCount;
            var iIntegral=new double[count];
            var iSquared=new double[count];
            var vIntegral=new double[count];
            var vSquared=new double[count];
            var power=new double[count];
            var minimum=Enumerable.Repeat(double.PositiveInfinity,count).ToArray();
            var maximum=Enumerable.Repeat(double.NegativeInfinity,count).ToArray();
            double core=0,coreSquared=0,coverage=0,largest=0;
            double? firstCore=null,lastCore=null;
            int intervals=0;
            for(int sample=1;sample<run.Samples.Count;sample++)
            {
                var a=run.Samples[sample-1];
                var b=run.Samples[sample];
                double left=Math.Max(startSeconds,a.Seconds),right=Math.Min(endSeconds,b.Seconds);
                if(right<=left) continue;
                double whole=b.Seconds-a.Seconds,dt=right-left;
                double f0=(left-a.Seconds)/whole,f1=(right-a.Seconds)/whole;
                double ba=Mix(a.CoreFluxDensityTesla,b.CoreFluxDensityTesla,f0),bb=Mix(a.CoreFluxDensityTesla,b.CoreFluxDensityTesla,f1);
                firstCore=firstCore??ba;
                lastCore=bb;
                core+=dt*(ba+bb)*.5;
                coreSquared+=ProductIntegral(ba,bb,ba,bb,dt);
                for(int winding=0;winding<count;winding++)
                {
                    double ia=Mix(a.Windings[winding].CurrentAmps,b.Windings[winding].CurrentAmps,f0);
                    double ib=Mix(a.Windings[winding].CurrentAmps,b.Windings[winding].CurrentAmps,f1);
                    double va=Mix(a.Windings[winding].TerminalVolts,b.Windings[winding].TerminalVolts,f0);
                    double vb=Mix(a.Windings[winding].TerminalVolts,b.Windings[winding].TerminalVolts,f1);
                    iIntegral[winding]+=dt*(ia+ib)*.5;
                    vIntegral[winding]+=dt*(va+vb)*.5;
                    iSquared[winding]+=ProductIntegral(ia,ib,ia,ib,dt);
                    vSquared[winding]+=ProductIntegral(va,vb,va,vb,dt);
                    power[winding]+=ProductIntegral(va,vb,ia,ib,dt);
                    minimum[winding]=Math.Min(minimum[winding],Math.Min(ia,ib));
                    maximum[winding]=Math.Max(maximum[winding],Math.Max(ia,ib));
                }
                intervals++;
                coverage+=dt;
                largest=Math.Max(largest,whole);
            }
            double duration=endSeconds-startSeconds;
            if(!firstCore.HasValue||!lastCore.HasValue||Math.Abs(coverage-duration)>1e-12*Math.Max(1,duration))
                throw new ArgumentException("Transformer statistics window lacks complete accepted-interval coverage.");
            var windings=new List<TransformerWindingStatistics>();
            for(int winding=0;winding<count;winding++)
            {
                double meanI=iIntegral[winding]/duration,meanV=vIntegral[winding]/duration;
                double meanSquareI=Nonnegative(iSquared[winding]/duration),meanSquareV=Nonnegative(vSquared[winding]/duration);
                windings.Add(new TransformerWindingStatistics {
                    Winding=winding+1,MeanAmps=meanI,RmsAmps=Math.Sqrt(meanSquareI),AcRmsAmps=Math.Sqrt(Nonnegative(meanSquareI-meanI*meanI)),
                    MeanVolts=meanV,RmsVolts=Math.Sqrt(meanSquareV),AcRmsVolts=Math.Sqrt(Nonnegative(meanSquareV-meanV*meanV)),
                    MinimumAmps=minimum[winding],MaximumAmps=maximum[winding],MeanWindingTerminalWatts=power[winding]/duration,
                    EstimatedCopperWatts=run.Fixture.Value.Magnetic.Resistance(winding).Typ*meanSquareI
                });
            }
            Windings=windings.AsReadOnly();
            IntersectedAcceptedIntervals=intervals;
            MaximumAcceptedIntervalSeconds=largest;
            MeanCoreTesla=core/duration;
            RmsCoreTesla=Math.Sqrt(Nonnegative(coreSquared/duration));
            CoreEndMinusStartTesla=lastCore.Value-firstCore.Value;
        }
        private static double Mix(double a,double b,double fraction) => a+(b-a)*fraction;
        private static double ProductIntegral(double a0,double a1,double b0,double b1,double dt)
        {
            return dt*(2*a0*b0+a0*b1+a1*b0+2*a1*b1)/6;
        }
        private static double Nonnegative(double value)
        {
            if(!double.IsFinite(value)) throw new ArgumentException("Nonfinite statistics arithmetic.");
            if(value< -1e-12) throw new ArgumentException("Negative squared statistic beyond rounding tolerance.");
            return Math.Max(0,value);
        }
        public string Report()
        {
            var text=new StringBuilder("ACCEPTED-SAMPLE WINDOW STATISTICS\n");
            text.Append("Window [").Append(N(StartSeconds)).Append(", ").Append(N(EndSeconds)).Append("] s; covered intervals ").Append(IntersectedAcceptedIntervals)
                .Append("; largest accepted interval ").Append(N(MaximumAcceptedIntervalSeconds)).AppendLine(" s");
            text.Append("Mean B ").Append(N(MeanCoreTesla)).Append(" T; RMS B ").Append(N(RmsCoreTesla)).Append(" T; endpoint B drift ").Append(N(CoreEndMinusStartTesla)).AppendLine(" T");
            foreach(var w in Windings)
                text.Append("Winding ").Append(w.Winding).Append(": mean I ").Append(N(w.MeanAmps)).Append(" A; RMS I ").Append(N(w.RmsAmps)).Append(" A; AC-only RMS I ")
                    .Append(N(w.AcRmsAmps)).Append(" A; RMS V ").Append(N(w.RmsVolts)).Append(" V; winding terminal mean power ").Append(N(w.MeanWindingTerminalWatts)).AppendLine(" W");
            text.AppendLine("Defined by exact integration of the PIECEWISE-LINEAR REPRESENTATION of accepted samples, not exact continuous-time physics. Clipped window endpoints are interpolation for this statistical definition only; no interpolated accepted device state is published.");
            text.AppendLine("Winding terminal power here excludes parallel core-loss/capacitive paths. Copper estimate is R times this representation's mean I-squared, not the solver's independent endpoint quadrature ledger. A one-cycle window is not proof of periodic steady state.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# Piecewise-linear accepted-sample representation; not exact continuous-time RMS or a rating.\nstart_s,end_s,winding,mean_A,RMS_A,AC_RMS_A,mean_V,RMS_V,AC_RMS_V,min_A,max_A,mean_winding_W,estimated_copper_W\n");
            foreach(var w in Windings)
                text.Append(N(StartSeconds)).Append(',').Append(N(EndSeconds)).Append(',').Append(w.Winding).Append(',').Append(N(w.MeanAmps)).Append(',').Append(N(w.RmsAmps)).Append(',')
                    .Append(N(w.AcRmsAmps)).Append(',').Append(N(w.MeanVolts)).Append(',').Append(N(w.RmsVolts)).Append(',').Append(N(w.AcRmsVolts)).Append(',')
                    .Append(N(w.MinimumAmps)).Append(',').Append(N(w.MaximumAmps)).Append(',').Append(N(w.MeanWindingTerminalWatts)).Append(',').Append(N(w.EstimatedCopperWatts)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
