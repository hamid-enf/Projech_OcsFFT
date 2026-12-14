using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class FuseFixtureSettings
    {
        public double SourceVolts { get; }
        public double SourceOhms { get; }
        public double LoadOhms { get; }
        public double TurnOnSeconds { get; }
        public double TurnOffSeconds { get; }
        public FuseFixtureSettings(double source,double sourceOhms,double loadOhms,double turnOn,double turnOff)
        {
            if(!double.IsFinite(source)||Math.Abs(source)>1000||!double.IsFinite(sourceOhms)||sourceOhms<.001||sourceOhms>1e9
                ||!double.IsFinite(loadOhms)||loadOhms<.001||loadOhms>1e12||!double.IsFinite(turnOn)||!double.IsFinite(turnOff)||turnOn<0||turnOff<=turnOn||turnOff>10)
                throw new ArgumentException("Bounded explicit resistive fuse fixture and ordered source pulse edges required.");
            CoupledTimeGrid.RequirePulse(turnOn,turnOff);
            SourceVolts=source;
            SourceOhms=sourceOhms;
            LoadOhms=loadOhms;
            TurnOnSeconds=turnOn;
            TurnOffSeconds=turnOff;
        }
        public double Drive(double seconds) => seconds>=TurnOnSeconds&&seconds<TurnOffSeconds?SourceVolts:0;
        public static FuseFixtureSettings Educational() => new FuseFixtureSettings(5,.1,1,.001,.1);
    }
    public sealed class ProtectiveFuseSample
    {
        public double Seconds { get; internal set; }
        public double Kelvin { get; internal set; }
        public double EnthalpyJoules { get; internal set; }
        public double MeltFraction { get; internal set; }
        public bool Opened { get; internal set; }
        public bool OpenedThisStep { get; internal set; }
        public double IntervalResistanceOhms { get; internal set; }
        public double IntervalAmps { get; internal set; }
        public double IntervalFuseVolts { get; internal set; }
        public double IntervalLoadVolts { get; internal set; }
        public double IntervalFuseWatts { get; internal set; }
        public double IntervalCoolingWatts { get; internal set; }
        public double NextStateResistanceOhms { get; internal set; }
        public double NextStateAmps { get; internal set; }
        public double SourceCircuitPowerResidualWatts { get; internal set; }
        public double CumulativeJouleInputJoules { get; internal set; }
        public double CumulativeCoolingJoules { get; internal set; }
        public double EnergyResidualJoules { get; internal set; }
        public double CumulativeCurrentSquaredSeconds { get; internal set; }
    }
    public sealed class ProtectiveFuseRun
    {
        public ProtectiveFuseModel Model { get; }
        public FuseFixtureSettings Fixture { get; }
        public double MaximumStep { get; }
        public IReadOnlyList<ProtectiveFuseSample> Samples { get; }
        private ProtectiveFuseRun(ProtectiveFuseModel model,FuseFixtureSettings fixture,double step,List<ProtectiveFuseSample> samples)
        {
            Model=model;
            Fixture=fixture;
            MaximumStep=step;
            Samples=samples.AsReadOnly();
        }
        public static ProtectiveFuseRun Solve(ProtectiveFuseModel model,FuseFixtureSettings fixture,double step,double duration,CancellationToken cancellation=default(CancellationToken))
        {
            if(model==null||fixture==null||!double.IsFinite(step)||!double.IsFinite(duration)||step<=0||duration<=0||duration>10)
                throw new ArgumentException("Bounded fuse fixture and at most 16000 nominal thermal intervals required.");
            CoupledTimeGrid.RequireRun(step,duration,16000);
            double external=fixture.SourceOhms+fixture.LoadOhms;
            double maximumHeatingSlope=fixture.SourceVolts*fixture.SourceVolts*model.Value("coldOhms")*model.Value("alpha")/
                (model.Value("heatCapacity")*Math.Pow(external+model.Value("coldOhms"),2));
            if(step*maximumHeatingSlope>=1) throw new ArgumentException("Fuse implicit thermal step lacks a monotone residual bound; reduce timestep.");
            double time=0,enthalpy=0,input=0,loss=0,iSquared=0;
            bool opened=false;
            var samples=new List<ProtectiveFuseSample> {new ProtectiveFuseSample {
                Seconds=0,Kelvin=model.Value("ambientKelvin"),IntervalResistanceOhms=model.Resistance(0,false),NextStateResistanceOhms=model.Resistance(0,false)
            }};
            int count=0;
            while(time<duration)
            {
                cancellation.ThrowIfCancellationRequested();
                if(++count>16003) throw new InvalidOperationException("Fuse accepted thermal interval budget exhausted.");
                double next=CoupledTimeGrid.Next(time,duration,step,fixture.TurnOnSeconds,fixture.TurnOffSeconds);
                double dt=next-time,source=fixture.Drive(time+.5*dt),lo=0,hi=model.MaximumEnthalpy;
                if(Math.Abs(source/(external+model.Resistance(enthalpy,opened)))>model.Value("maximumAmps"))
                    throw new InvalidOperationException("Fuse interval-start current exceeds support, including source turn-on inrush.");
                double Residual(double heat)
                {
                    double r=model.Resistance(heat,opened),i=source/(external+r);
                    return heat-enthalpy-dt*(i*i*r-model.Value("cooling")*(model.Kelvin(heat)-model.Value("ambientKelvin")));
                }
                if(Residual(lo)>1e-15||Residual(hi)<0) throw new InvalidOperationException("Fuse accepted enthalpy exceeds declared temperature support.");
                for(int iteration=0;iteration<90;iteration++)
                {
                    double mid=lo+(hi-lo)*.5;
                    if(Residual(mid)>0) hi=mid; else lo=mid;
                }
                double heatNew=lo+(hi-lo)*.5,resistance=model.Resistance(heatNew,opened),current=source/(external+resistance),power=current*current*resistance;
                if(Math.Abs(current)>model.Value("maximumAmps")) throw new InvalidOperationException("Fuse interval current exceeds support; no rated breaking capacity extrapolated.");
                double cooling=model.Value("cooling")*(model.Kelvin(heatNew)-model.Value("ambientKelvin"));
                bool openNow=!opened&&heatNew>=model.FinishMeltingJoules;
                opened|=openNow;
                input+=dt*power;
                loss+=dt*cooling;
                iSquared+=dt*current*current;
                double residual=input-loss-heatNew,nextResistance=model.Resistance(heatNew,opened),nextCurrent=source/(external+nextResistance);
                if(Math.Abs(residual)>1e-12+1e-7*Math.Max(input,heatNew)) throw new InvalidOperationException("Fuse sensible/latent enthalpy balance failed.");
                samples.Add(new ProtectiveFuseSample {
                    Seconds=next,Kelvin=model.Kelvin(heatNew),EnthalpyJoules=heatNew,MeltFraction=model.MeltFraction(heatNew),Opened=opened,OpenedThisStep=openNow,
                    IntervalResistanceOhms=resistance,IntervalAmps=current,IntervalFuseVolts=current*resistance,IntervalLoadVolts=current*fixture.LoadOhms,
                    IntervalFuseWatts=power,IntervalCoolingWatts=cooling,NextStateResistanceOhms=nextResistance,NextStateAmps=nextCurrent,
                    SourceCircuitPowerResidualWatts=source*current-current*current*external-power,CumulativeJouleInputJoules=input,CumulativeCoolingJoules=loss,
                    EnergyResidualJoules=residual,CumulativeCurrentSquaredSeconds=iSquared
                });
                time=next;
                enthalpy=heatNew;
            }
            return new ProtectiveFuseRun(model,fixture,step,samples);
        }
        public string Csv()
        {
            var text=new StringBuilder("# Resistive-only source/load. Opening is endpoint-detected: interval conduction and next-state post-opening leakage are distinct columns. I²t is measured from this trajectory, NOT a manufacturer pre-arcing/clearing rating.\ntime_s,T_K,enthalpy_J,melt_fraction,opened,opened_this_step,interval_R_ohm,interval_A,interval_fuse_V,interval_load_V,interval_link_W,cooling_W,next_R_ohm,next_A,electrical_residual_W,input_J,cooling_J,energy_residual_J,integrated_I2t_A2s\n");
            foreach(var s in Samples)
                text.Append(N(s.Seconds)).Append(',').Append(N(s.Kelvin)).Append(',').Append(N(s.EnthalpyJoules)).Append(',').Append(N(s.MeltFraction)).Append(',')
                    .Append(s.Opened?"true":"false").Append(',').Append(s.OpenedThisStep?"true":"false").Append(',')
                    .Append(string.Join(",",new[] {s.IntervalResistanceOhms,s.IntervalAmps,s.IntervalFuseVolts,s.IntervalLoadVolts,s.IntervalFuseWatts,s.IntervalCoolingWatts,s.NextStateResistanceOhms,
                        s.NextStateAmps,s.SourceCircuitPowerResidualWatts,s.CumulativeJouleInputJoules,s.CumulativeCoolingJoules,s.EnergyResidualJoules,s.CumulativeCurrentSquaredSeconds}.Select(N))).AppendLine();
            return text.ToString();
        }
        public string Describe()
        {
            var opening=Samples.FirstOrDefault(s=>s.OpenedThisStep);
            return Model.Describe()+"\nAccepted samples "+Samples.Count+"; opening "+(opening==null?"not reached":N(opening.Seconds)+" s at accepted endpoint")+
                "; max |thermal balance residual| "+N(Samples.Max(s=>Math.Abs(s.EnergyResidualJoules)))+" J. Interval current/heat obey pre-opening conduction through the final opening step; separate next-state columns show post-opening leakage. Threshold localization and arc clearing are not solved. The discrete energy balance does not prove temperature/time accuracy. A fresh Solve constructs a new unblown specimen; it is not automatic electrical reset of a cooled fuse. Standalone fixture only.";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
