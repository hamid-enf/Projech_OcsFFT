using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TransformerPeriodChannel
    {
        public string Name { get; internal set; }
        public string Unit { get; internal set; }
        public double LastPeriodRms { get; internal set; }
        public double PeriodDifferenceRms { get; internal set; }
        public double EndpointDifference { get; internal set; }
        public double? RelativeRmsDifference => LastPeriodRms>0?(double?)(PeriodDifferenceRms/LastPeriodRms):null;
    }
    public sealed class TransformerPeriodComparison
    {
        public double PeriodSeconds { get; }
        public double LastPeriodStartSeconds { get; }
        public double EndSeconds { get; }
        public int MatchedPiecewiseIntervals { get; }
        public IReadOnlyList<TransformerPeriodChannel> Channels { get; }
        public TransformerPeriodComparison(TransformerFixtureRun run)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            double period=1/run.Fixture.Settings.FrequencyHz,end=run.Samples.Last().Seconds,start=end-period;
            if(end<2*period) throw new ArgumentException("At least two complete source periods are required for a periodicity comparison.");
            var boundaries=new SortedSet<double> {start,end};
            foreach(var sample in run.Samples)
            {
                if(sample.Seconds>start&&sample.Seconds<end) boundaries.Add(sample.Seconds);
                double shifted=sample.Seconds+period;
                if(shifted>start&&shifted<end) boundaries.Add(shifted);
            }
            var times=boundaries.ToList();
            var definitions=new List<(string Name,string Unit,Func<TransformerFixtureSample,double> Value)> {
                ("core-B","T",s=>s.CoreFluxDensityTesla)
            };
            for(int winding=0;winding<run.Fixture.Value.Magnetic.WindingCount;winding++)
            {
                int index=winding;
                definitions.Add(("w"+(winding+1)+"-current","A",s=>s.Windings[index].CurrentAmps));
                definitions.Add(("w"+(winding+1)+"-terminal-voltage","V",s=>s.Windings[index].TerminalVolts));
            }
            if(run.Fixture.Rectifier!=null) definitions.Add(("bridge-output","V",s=>s.Rectifier.OutputVolts));
            var channels=new List<TransformerPeriodChannel>();
            foreach(var definition in definitions)
            {
                double square=0,differenceSquare=0;
                for(int interval=1;interval<times.Count;interval++)
                {
                    double a=times[interval-1],b=times[interval],dt=b-a;
                    double currentA=Represented(run,a,definition.Value),currentB=Represented(run,b,definition.Value);
                    double priorA=Represented(run,a-period,definition.Value),priorB=Represented(run,b-period,definition.Value);
                    double da=currentA-priorA,db=currentB-priorB;
                    square+=dt*(currentA*currentA+currentA*currentB+currentB*currentB)/3;
                    differenceSquare+=dt*(da*da+da*db+db*db)/3;
                }
                if(!double.IsFinite(square)||!double.IsFinite(differenceSquare)||square<0||differenceSquare<0)
                    throw new ArgumentException("Nonfinite period-comparison representation integral.");
                channels.Add(new TransformerPeriodChannel {
                    Name=definition.Name,Unit=definition.Unit,LastPeriodRms=Math.Sqrt(square/period),PeriodDifferenceRms=Math.Sqrt(differenceSquare/period),
                    EndpointDifference=Represented(run,end,definition.Value)-Represented(run,end-period,definition.Value)
                });
            }
            PeriodSeconds=period;
            LastPeriodStartSeconds=start;
            EndSeconds=end;
            MatchedPiecewiseIntervals=times.Count-1;
            Channels=channels.AsReadOnly();
        }
        private static double Represented(TransformerFixtureRun run,double seconds,Func<TransformerFixtureSample,double> value)
        {
            if(seconds<0&&seconds> -1e-14) seconds=0;
            if(seconds<0||seconds>run.Samples.Last().Seconds) throw new ArgumentException("Period comparison cannot extrapolate outside accepted history.");
            var samples=run.Samples;
            int low=0,high=samples.Count-1;
            while(low<high)
            {
                int middle=(low+high+1)/2;
                if(samples[middle].Seconds<=seconds) low=middle; else high=middle-1;
            }
            if(samples[low].Seconds==seconds||low==samples.Count-1) return value(samples[low]);
            var a=samples[low];
            var b=samples[low+1];
            double fraction=(seconds-a.Seconds)/(b.Seconds-a.Seconds);
            return value(a)+(value(b)-value(a))*fraction;
        }
        public string Report()
        {
            var text=new StringBuilder("TWO-CONSECUTIVE-PERIOD REPRESENTATION COMPARISON\n");
            text.Append("Source period ").Append(N(PeriodSeconds)).Append(" s; last period [").Append(N(LastPeriodStartSeconds)).Append(", ").Append(N(EndSeconds))
                .Append("] s; matched piecewise intervals ").Append(MatchedPiecewiseIntervals).AppendLine();
            foreach(var channel in Channels)
                text.Append(channel.Name).Append(": last-period RMS ").Append(N(channel.LastPeriodRms)).Append(' ').Append(channel.Unit)
                    .Append("; difference RMS ").Append(N(channel.PeriodDifferenceRms)).Append(' ').Append(channel.Unit).Append("; relative ")
                    .Append(channel.RelativeRmsDifference.HasValue?N(channel.RelativeRmsDifference.Value):"Unknown (zero reference RMS)")
                    .Append("; endpoint drift ").Append(N(channel.EndpointDifference)).Append(' ').AppendLine(channel.Unit);
            text.AppendLine("Exact polynomial integration on the union of both periods' PIECEWISE-LINEAR accepted-sample representations. This is an explicitly defined comparison statistic, not newly accepted interpolated physics or proof of asymptotic periodic stability.");
            text.AppendLine("No automatic steady-state threshold is supplied. Small cycle differences do not establish temporal convergence; large differences can reflect startup, reservoir charging, DC flux drift or actual nonperiodic response. Compare a smaller integration step independently.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# Piecewise-linear history representation comparison; no automatic periodic-steady-state certificate.\nchannel,unit,period_s,last_start_s,end_s,last_RMS,difference_RMS,relative_RMS_difference,endpoint_difference\n");
            foreach(var channel in Channels)
                text.Append(channel.Name).Append(',').Append(channel.Unit).Append(',').Append(N(PeriodSeconds)).Append(',').Append(N(LastPeriodStartSeconds)).Append(',')
                    .Append(N(EndSeconds)).Append(',').Append(N(channel.LastPeriodRms)).Append(',').Append(N(channel.PeriodDifferenceRms)).Append(',')
                    .Append(channel.RelativeRmsDifference.HasValue?N(channel.RelativeRmsDifference.Value):"").Append(',').Append(N(channel.EndpointDifference)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
