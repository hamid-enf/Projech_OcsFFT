using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class CoupledSignalSeries
    {
        private readonly double[] _time;
        private readonly double[] _values;
        public string Key { get; }
        public string Unit { get; }
        public IReadOnlyList<double> Times { get; }
        public IReadOnlyList<double> Values { get; }
        public double Mean { get; }
        public double Rms { get; }
        public double SampledMinimum { get; }
        public double SampledMaximum { get; }
        public double Endpoint => _values[_values.Length-1];
        public CoupledSignalSeries(string key,string unit,IEnumerable<double> times,IEnumerable<double> values)
        {
            if(string.IsNullOrWhiteSpace(key)||unit==null) throw new ArgumentException("Named signal channel and explicit unit required.");
            _time=times?.ToArray()??throw new ArgumentNullException(nameof(times));
            _values=values?.ToArray()??throw new ArgumentNullException(nameof(values));
            if(_time.Length<2||_time.Length!=_values.Length||_time[0]!=0||_time.Any(t=>!double.IsFinite(t))||_values.Any(v=>!double.IsFinite(v)))
                throw new ArgumentException("Complete bounded finite accepted history representation required.");
            double integral=0,square=0;
            for(int index=1;index<_time.Length;index++)
            {
                double dt=_time[index]-_time[index-1],a=_values[index-1],b=_values[index];
                if(dt<=0) throw new ArgumentException("Signal representation timestamps must strictly increase.");
                integral+=dt*(a*.5+b*.5);
                square+=dt*(a*a+a*b+b*b)/3;
            }
            if(!double.IsFinite(integral)||!double.IsFinite(square)||square<0) throw new ArgumentException("Signal representation integral overflow.");
            Key=key;
            Unit=unit;
            Mean=integral/_time.Last();
            Rms=Math.Sqrt(square/_time.Last());
            SampledMinimum=_values.Min();
            SampledMaximum=_values.Max();
            Times=Array.AsReadOnly(_time);
            Values=Array.AsReadOnly(_values);
        }
        public double RepresentedAt(double seconds)
        {
            if(!double.IsFinite(seconds)||seconds<0||seconds>_time.Last()) throw new ArgumentException("Representation cannot extrapolate beyond accepted history.");
            int low=0,high=_time.Length-1;
            while(low<high)
            {
                int mid=(low+high+1)/2;
                if(_time[mid]<=seconds) low=mid; else high=mid-1;
            }
            if(low==_time.Length-1||seconds==_time[low]) return _values[low];
            double f=(seconds-_time[low])/(_time[low+1]-_time[low]);
            return _values[low]+f*(_values[low+1]-_values[low]);
        }
    }
    public static class CoupledRunStatistics
    {
        public static IReadOnlyList<CoupledSignalSeries> Channels(CoupledFamilyResult run)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var result=new List<CoupledSignalSeries>();
            void Add<T>(string key,string unit,IEnumerable<T> samples,Func<T,double> time,Func<T,double> value) => result.Add(new CoupledSignalSeries(key,unit,samples.Select(time),samples.Select(value)));
            if(run.Relay!=null)
            {
                var samples=run.Relay.Samples;
                Add("armature-position","m",samples,s=>s.Seconds,s=>s.PositionMetres);
                Add("armature-velocity","m/s",samples,s=>s.Seconds,s=>s.VelocityMetresPerSecond);
                Add("coil-current","A",samples,s=>s.Seconds,s=>s.CoilAmps);
                Add("core-flux-density","T",samples,s=>s.Seconds,s=>s.CoreTesla);
                Add("magnetic-energy","J",samples,s=>s.Seconds,s=>s.MagneticJoules);
                Add("mechanical-energy","J",samples,s=>s.Seconds,s=>s.MechanicalJoules);
                Add("NO-load-voltage","V",samples,s=>s.Seconds,s=>s.Contacts.NormallyOpenVolts);
                Add("NC-load-voltage","V",samples,s=>s.Seconds,s=>s.Contacts.NormallyClosedVolts);
                Add("signed-numerical-balance-defect","J",samples,s=>s.Seconds,s=>s.CumulativeNumericalDefectJoules);
            }
            else if(run.Thyristor!=null)
            {
                var samples=run.Thyristor.Samples;
                Add("main-voltage","V",samples,s=>s.Seconds,s=>s.TerminalVolts);
                Add("main-current","A",samples,s=>s.Seconds,s=>s.MainAmps);
                Add("gate-current","A",samples,s=>s.Seconds,s=>s.GateAmps);
                Add("load-voltage","V",samples,s=>s.Seconds,s=>s.LoadVolts);
                Add("capacitor-energy","J",samples,s=>s.Seconds,s=>s.CapacitorJoules);
                Add("main-device-work-rate","W",samples,s=>s.Seconds,s=>s.MainDeviceWatts);
                Add("main-KCL-residual","A",samples,s=>s.Seconds,s=>s.KclResidualAmps);
            }
            else if(run.Optocoupler!=null)
            {
                var samples=run.Optocoupler.Samples;
                Add("LED-current","A",samples,s=>s.Seconds,s=>s.LedAmps);
                Add("collector-voltage","V",samples,s=>s.Seconds,s=>s.CollectorVolts);
                Add("collector-current","A",samples,s=>s.Seconds,s=>s.CollectorAmps);
                Add("photo-base-charge","C",samples,s=>s.Seconds,s=>s.BaseChargeCoulombs);
                Add("received-internal-radiation","W",samples,s=>s.Seconds,s=>s.InternalReceivedRadiantWatts);
                Add("collector-KCL-residual","A",samples,s=>s.Seconds,s=>s.KclResidualAmps);
            }
            else
            {
                var samples=run.Fuse.Samples;
                Add("link-temperature","K",samples,s=>s.Seconds,s=>s.Kelvin);
                Add("enthalpy","J",samples,s=>s.Seconds,s=>s.EnthalpyJoules);
                Add("melt-fraction","1",samples,s=>s.Seconds,s=>s.MeltFraction);
                Add("interval-current","A",samples,s=>s.Seconds,s=>s.IntervalAmps);
                Add("next-state-current","A",samples,s=>s.Seconds,s=>s.NextStateAmps);
                Add("integrated-current-squared","A2.s",samples,s=>s.Seconds,s=>s.CumulativeCurrentSquaredSeconds);
                Add("thermal-energy-residual","J",samples,s=>s.Seconds,s=>s.EnergyResidualJoules);
            }
            return result.AsReadOnly();
        }
        public static string Describe(CoupledFamilyResult run)
        {
            var text=new StringBuilder(run.Describe()+"\nACCEPTED-HISTORY REPRESENTATION STATISTICS\n");
            foreach(var signal in Channels(run))
                text.Append(signal.Key).Append(": mean ").Append(N(signal.Mean)).Append("; RMS ").Append(N(signal.Rms)).Append("; sampled range [")
                    .Append(N(signal.SampledMinimum)).Append(", ").Append(N(signal.SampledMaximum)).Append("]; endpoint ").Append(N(signal.Endpoint)).Append(' ').AppendLine(signal.Unit);
            text.AppendLine("Means/RMS integrate the defined piecewise-linear endpoint history representation exactly; they are not new accepted physical states or exact continuous-time waveform statistics. This matters particularly at hybrid contact, gate, pulse and fuse-opening events. Sample extrema do not bound unsampled extrema.");
            if(run.Relay!=null)
            {
                foreach(var sample in run.Relay.Samples.Where(s=>s.ContactChanged))
                    text.Append("Detected contact transfer at accepted t=").Append(N(sample.Seconds)).Append(" s; NO closed=").Append(sample.NormallyOpenClosed).AppendLine();
                text.Append("Contact-boundary exceedance samples: ").Append(run.Relay.Samples.Count(s=>!s.Contacts.WithinContactCurrentBoundary)).AppendLine("; not a safety qualification.");
            }
            if(run.Thyristor!=null)
                foreach(var sample in run.Thyristor.Samples.Where(s=>s.Transition))
                    text.Append("Detected mode ").Append(sample.Mode).Append(" at accepted t=").Append(N(sample.Seconds)).AppendLine(" s");
            if(run.Fuse!=null)
                foreach(var sample in run.Fuse.Samples.Where(s=>s.OpenedThisStep))
                    text.Append("Detected irreversible opening at accepted t=").Append(N(sample.Seconds)).Append(" s; actual integrated trajectory I²t=")
                        .Append(N(sample.CumulativeCurrentSquaredSeconds)).AppendLine(" A².s, not a manufacturer rating");
            return text.ToString();
        }
        public static string DescribeSample(object sample)
        {
            if(sample is ElectromechanicalRelaySample relay)
                return "Actual accepted t="+N(relay.Seconds)+" s; armature "+N(relay.PositionMetres)+" m, velocity "+N(relay.VelocityMetresPerSecond)+" m/s; coil "+N(relay.CoilAmps)+
                    " A; NO closed="+relay.NormallyOpenClosed+"; core B="+N(relay.CoreTesla)+" T; signed numerical balance defect="+N(relay.CumulativeNumericalDefectJoules)+" J (not heat).";
            if(sample is ThyristorSwitchingSample thyristor)
                return "Actual accepted t="+N(thyristor.Seconds)+" s; "+thyristor.Mode+", direction "+thyristor.ConductionDirection+"; main "+N(thyristor.TerminalVolts)+
                    " V / "+N(thyristor.MainAmps)+" A; actual gate "+N(thyristor.GateAmps)+" A; snubber field "+N(thyristor.CapacitorJoules)+" J. No geometry-driven electrical coefficient.";
            if(sample is OptocouplerChargeSample opto)
                return "Actual accepted t="+N(opto.Seconds)+" s; LED "+N(opto.LedAmps)+" A; collector "+N(opto.CollectorVolts)+" V / "+N(opto.CollectorAmps)+
                    " A; photo-base charge "+N(opto.BaseChargeCoulombs)+" C; instantaneous CTR="+(opto.InstantaneousCurrentTransfer.HasValue?N(opto.InstantaneousCurrentTransfer.Value):"Unknown (LED off)")+". No conductive barrier bridge.";
            if(sample is ProtectiveFuseSample fuse)
                return "Actual accepted t="+N(fuse.Seconds)+" s; link "+N(fuse.Kelvin)+" K; enthalpy "+N(fuse.EnthalpyJoules)+" J; opened="+fuse.Opened+
                    "; interval current "+N(fuse.IntervalAmps)+" A; separate next-state current "+N(fuse.NextStateAmps)+" A. Opening is endpoint-detected; no arc-clearing claim.";
            throw new ArgumentException("Unknown accepted coupled-family sample type.");
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
    public sealed class CoupledChannelDifference
    {
        public string Key { get; internal set; }
        public string Unit { get; internal set; }
        public double EndpointFineMinusCoarse { get; internal set; }
        public double SampledMaximumFineMinusCoarse { get; internal set; }
        public double RepresentationDifferenceRms { get; internal set; }
        public double? RelativeDifferenceRms { get; internal set; }
    }
    public sealed class CoupledRunComparison
    {
        public IReadOnlyList<CoupledChannelDifference> Channels { get; }
        public double CoarseStep { get; }
        public double FineStep { get; }
        public CoupledRunComparison(CoupledFamilyResult coarse,CoupledFamilyResult fine)
        {
            if(coarse==null||fine==null||!ReferenceEquals(coarse.Experiment,fine.Experiment)||fine.Step>=coarse.Step)
                throw new ArgumentException("Temporal comparison requires the exact same retained experiment and a strictly smaller maximum step.");
            var a=CoupledRunStatistics.Channels(coarse);
            var b=CoupledRunStatistics.Channels(fine);
            if(a.Count!=b.Count) throw new ArgumentException("Comparison channel inventory differs.");
            var differences=new List<CoupledChannelDifference>();
            for(int channel=0;channel<a.Count;channel++)
            {
                var x=a[channel];
                var y=b[channel];
                if(x.Key!=y.Key||x.Unit!=y.Unit||x.Times.Last()!=y.Times.Last()) throw new ArgumentException("Temporal comparison channels must share identities, units and exact end time.");
                var grid=new SortedSet<double>(x.Times);
                grid.UnionWith(y.Times);
                var times=grid.ToList();
                double square=0;
                for(int index=1;index<times.Count;index++)
                {
                    double lo=times[index-1],hi=times[index],d0=y.RepresentedAt(lo)-x.RepresentedAt(lo),d1=y.RepresentedAt(hi)-x.RepresentedAt(hi);
                    square+=(hi-lo)*(d0*d0+d0*d1+d1*d1)/3;
                }
                double rms=Math.Sqrt(square/times.Last());
                differences.Add(new CoupledChannelDifference {Key=x.Key,Unit=x.Unit,EndpointFineMinusCoarse=y.Endpoint-x.Endpoint,
                    SampledMaximumFineMinusCoarse=y.SampledMaximum-x.SampledMaximum,RepresentationDifferenceRms=rms,RelativeDifferenceRms=x.Rms>0?(double?)(rms/x.Rms):null});
            }
            CoarseStep=coarse.Step;
            FineStep=fine.Step;
            Channels=differences.AsReadOnly();
        }
        public string Describe()
        {
            var text=new StringBuilder("EXACT RETAINED EXPERIMENT: TEMPORAL REFINEMENT DIFFERENCES\n");
            text.Append("Maximum intervals ").Append(N(CoarseStep)).Append(" -> ").Append(N(FineStep)).AppendLine(" s; fixture, model and physical package retained unchanged");
            foreach(var c in Channels)
                text.Append(c.Key).Append(": endpoint fine−coarse ").Append(N(c.EndpointFineMinusCoarse)).Append("; sampled-max difference ").Append(N(c.SampledMaximumFineMinusCoarse))
                    .Append("; piecewise representation difference RMS ").Append(N(c.RepresentationDifferenceRms)).Append(' ').Append(c.Unit).Append("; relative RMS ")
                    .AppendLine(c.RelativeDifferenceRms.HasValue?N(c.RelativeDifferenceRms.Value):"Unknown (zero coarse reference RMS)");
            text.AppendLine("Difference RMS is exact polynomial integration of the piecewise-linear sample representations on the union of their breakpoints. It is not an interpolated accepted physics trajectory, a convergence order, an automatic tolerance pass or a continuous-event accuracy certificate. Hybrid threshold timing, impact projection and monotonicity-only adaptive steps can dominate these differences. Original accepted trace remains retained.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
