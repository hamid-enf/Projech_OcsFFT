using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OptocouplerFixtureSettings
    {
        public double LedSourceVolts { get; }
        public double LedSourceOhms { get; }
        public double CollectorSupplyVolts { get; }
        public double PullupOhms { get; }
        public double CollectorLoadOhms { get; }
        public double CollectorFarads { get; }
        public double TurnOnSeconds { get; }
        public double TurnOffSeconds { get; }
        public OptocouplerFixtureSettings(double ledVolts,double ledOhms,double collectorVolts,double pullupOhms,double loadOhms,double farads,double turnOn,double turnOff)
        {
            if(!double.IsFinite(ledVolts)||ledVolts<0||ledVolts>100||!double.IsFinite(collectorVolts)||collectorVolts<=0||collectorVolts>2000)
                throw new ArgumentException("Nonnegative bounded independent LED and collector supplies required.");
            foreach(double r in new[] {ledOhms,pullupOhms,loadOhms}) if(!double.IsFinite(r)||r<.001||r>1e12) throw new ArgumentException("Positive bounded independent optocoupler source/load R required.");
            if(!double.IsFinite(farads)||farads<1e-12||farads>.01||!double.IsFinite(turnOn)||!double.IsFinite(turnOff)||turnOn<0||turnOff<=turnOn||turnOff>1)
                throw new ArgumentException("Bounded collector C and ordered LED pulse edges required.");
            CoupledTimeGrid.RequirePulse(turnOn,turnOff);
            LedSourceVolts=ledVolts;
            LedSourceOhms=ledOhms;
            CollectorSupplyVolts=collectorVolts;
            PullupOhms=pullupOhms;
            CollectorLoadOhms=loadOhms;
            CollectorFarads=farads;
            TurnOnSeconds=turnOn;
            TurnOffSeconds=turnOff;
        }
        public double LedDrive(double time) => time>=TurnOnSeconds&&time<TurnOffSeconds?LedSourceVolts:0;
        public static OptocouplerFixtureSettings Educational() => new OptocouplerFixtureSettings(3.3,470,5,4700,1e6,1e-8,.0002,.001);
    }
    public sealed class OptocouplerChargeSample
    {
        public double Seconds { get; internal set; }
        public double LedVolts { get; internal set; }
        public double LedAmps { get; internal set; }
        public double CollectorVolts { get; internal set; }
        public double CollectorAmps { get; internal set; }
        public double PullupAmps { get; internal set; }
        public double BaseChargeCoulombs { get; internal set; }
        public double EffectiveLifetimeSeconds { get; internal set; }
        public double ChargeEquationResidualCoulombs { get; internal set; }
        public double KclResidualAmps { get; internal set; }
        public double InternalEmittedRadiantWatts { get; internal set; }
        public double InternalReceivedRadiantWatts { get; internal set; }
        public double EscapingRadiantWatts { get; internal set; }
        public double LedAlgebraicHeatWatts { get; internal set; }
        public double ReceiverAlgebraicHeatWatts { get; internal set; }
        public double CollectorCapacitorJoules { get; internal set; }
        public double CollectorCapacitorDefectJoules { get; internal set; }
        public double CumulativeCollectorEnergyResidualJoules { get; internal set; }
        public double? InstantaneousCurrentTransfer => LedAmps>0?(double?)(CollectorAmps/LedAmps):null;
    }
    public sealed class OptocouplerChargeRun
    {
        public PhototransistorOptocouplerModel Model { get; }
        public OptocouplerFixtureSettings Fixture { get; }
        public double MaximumStep { get; }
        public IReadOnlyList<OptocouplerChargeSample> Samples { get; }
        public int MonotonicitySubdivisions { get; }
        private OptocouplerChargeRun(PhototransistorOptocouplerModel model,OptocouplerFixtureSettings fixture,double step,List<OptocouplerChargeSample> samples,int subdivisions)
        {
            Model=model;
            Fixture=fixture;
            MaximumStep=step;
            Samples=samples.AsReadOnly();
            MonotonicitySubdivisions=subdivisions;
        }
        public static OptocouplerChargeRun Solve(PhototransistorOptocouplerModel model,OptocouplerFixtureSettings fixture,double step,double duration,CancellationToken cancellation=default(CancellationToken))
        {
            if(model==null||fixture==null||!double.IsFinite(step)||!double.IsFinite(duration)||step<=0||duration<=0||duration>1)
                throw new ArgumentException("Bounded optocoupler charge fixture with at most 20000 nominal intervals required.");
            CoupledTimeGrid.RequireRun(step,duration,20000);
            model.RequireCollectorVolts(fixture.CollectorSupplyVolts);
            double g=1/fixture.PullupOhms,gl=1/fixture.CollectorLoadOhms,gd=1/model.Value("darkOhms");
            double initial=fixture.CollectorSupplyVolts*g/(g+gl+gd),oldVolts=initial,charge=0,time=0,work=0,heat=0,numeric=0;
            double initialEnergy=.5*fixture.CollectorFarads*initial*initial;
            var samples=new List<OptocouplerChargeSample> {new OptocouplerChargeSample {
                Seconds=0,CollectorVolts=initial,CollectorAmps=initial*gd,PullupAmps=(fixture.CollectorSupplyVolts-initial)*g,
                EffectiveLifetimeSeconds=model.Lifetime(initial),CollectorCapacitorJoules=initialEnergy
            }};
            int count=0,subdivisions=0;
            while(time<duration)
            {
                cancellation.ThrowIfCancellationRequested();
                if(++count>40000) throw new InvalidOperationException("Optocoupler accepted substep budget exhausted; no partial run published as complete.");
                double next=CoupledTimeGrid.Next(time,duration,step,fixture.TurnOnSeconds,fixture.TurnOffSeconds);
                double ledSource=fixture.LedDrive(time+.5*(next-time)),led=model.LedCurrent(ledSource,fixture.LedSourceOhms),injection=model.ChargeInjectionAmps(led),dt=next-time;
                for(int retry=0;;retry++)
                {
                    double a=charge+dt*injection,tf=model.Value("forwardLifetime"),difference=model.Value("saturatedLifetime")-tf;
                    double negativeSlopeBound=a*dt*difference/(model.Value("collectionVolts")*Math.Pow(tf+dt,2)*model.Value("transportSeconds"));
                    if(g+gl+gd+fixture.CollectorFarads/dt>negativeSlopeBound) break;
                    if(retry>=28) throw new InvalidOperationException("No supported monotone implicit optocoupler collector/charge step found.");
                    dt*=.5;
                    if(dt<=CoupledTimeGrid.Resolution(time,duration)) throw new InvalidOperationException("Monotone optocoupler step would be below supported clock resolution.");
                    next=time+dt;
                    subdivisions++;
                }
                double ChargeAt(double v) => (charge+dt*injection)/(1+dt/model.Lifetime(v));
                double Residual(double v) => g*(v-fixture.CollectorSupplyVolts)+gl*v+fixture.CollectorFarads*(v-oldVolts)/dt+model.CollectorCurrent(v,ChargeAt(v));
                double lo=0,hi=fixture.CollectorSupplyVolts;
                if(Residual(lo)>0||Residual(hi)<0) throw new InvalidOperationException("Implicit collector state not bracketed by actual supply rails.");
                for(int iteration=0;iteration<85;iteration++)
                {
                    double mid=lo+(hi-lo)*.5;
                    if(Residual(mid)>0) hi=mid; else lo=mid;
                }
                double volts=lo+(hi-lo)*.5,newCharge=ChargeAt(volts),collector=model.CollectorCurrent(volts,newCharge),pullup=(fixture.CollectorSupplyVolts-volts)*g;
                if(collector>model.Value("maximumCollectorAmps")) throw new InvalidOperationException("Actual optocoupler collector current exceeds supported boundary.");
                double cap=.5*fixture.CollectorFarads*volts*volts,defect=.5*fixture.CollectorFarads*(volts-oldVolts)*(volts-oldVolts);
                work+=dt*fixture.CollectorSupplyVolts*pullup;
                heat+=dt*(pullup*pullup*fixture.PullupOhms+volts*volts*gl+volts*collector);
                numeric+=defect;
                double energyResidual=work-heat-numeric-cap+initialEnergy;
                if(Math.Abs(energyResidual)>1e-12+1e-7*(Math.Abs(work)+heat+initialEnergy)) throw new InvalidOperationException("Collector source/load/C energy bookkeeping failed.");
                double ledVolts=ledSource-led*fixture.LedSourceOhms,junction=ledVolts-led*model.Value("ledSeriesOhms");
                double emitted=model.Value("radiantEfficiency")*junction*led,received=emitted*model.Value("opticalCoupling");
                samples.Add(new OptocouplerChargeSample {
                    Seconds=next,LedVolts=ledVolts,LedAmps=led,CollectorVolts=volts,CollectorAmps=collector,PullupAmps=pullup,BaseChargeCoulombs=newCharge,EffectiveLifetimeSeconds=model.Lifetime(volts),
                    ChargeEquationResidualCoulombs=newCharge-charge-dt*(injection-newCharge/model.Lifetime(volts)),KclResidualAmps=Residual(volts),
                    InternalEmittedRadiantWatts=emitted,InternalReceivedRadiantWatts=received,EscapingRadiantWatts=emitted-received,
                    LedAlgebraicHeatWatts=ledVolts*led-emitted,ReceiverAlgebraicHeatWatts=volts*collector+received,
                    CollectorCapacitorJoules=cap,CollectorCapacitorDefectJoules=defect,CumulativeCollectorEnergyResidualJoules=energyResidual
                });
                time=next;
                oldVolts=volts;
                charge=newCharge;
            }
            return new OptocouplerChargeRun(model,fixture,step,samples,subdivisions);
        }
        public string Csv()
        {
            var text=new StringBuilder("# Independent LED and collector circuits; no conductive barrier connection. Lumped photo-base charge is not stored thermal energy. Pulse-boundary LED values use accepted left-interval drive.\ntime_s,LED_V,LED_A,VCE_V,collector_A,pullup_A,photo_base_Q_C,effective_lifetime_s,charge_equation_residual_C,collector_KCL_A,internal_emitted_W,internal_received_W,escaping_W,LED_algebraic_heat_W,receiver_algebraic_heat_W,collector_cap_J,cap_numeric_defect_J,collector_energy_residual_J,instantaneous_CTR\n");
            foreach(var s in Samples)
                text.Append(string.Join(",",new[] {s.Seconds,s.LedVolts,s.LedAmps,s.CollectorVolts,s.CollectorAmps,s.PullupAmps,s.BaseChargeCoulombs,s.EffectiveLifetimeSeconds,s.ChargeEquationResidualCoulombs,
                    s.KclResidualAmps,s.InternalEmittedRadiantWatts,s.InternalReceivedRadiantWatts,s.EscapingRadiantWatts,s.LedAlgebraicHeatWatts,s.ReceiverAlgebraicHeatWatts,
                    s.CollectorCapacitorJoules,s.CollectorCapacitorDefectJoules,s.CumulativeCollectorEnergyResidualJoules}.Select(N))).Append(',')
                    .Append(s.InstantaneousCurrentTransfer.HasValue?N(s.InstantaneousCurrentTransfer.Value):"").AppendLine();
            return text.ToString();
        }
        public string Describe()
        {
            return Model.Describe()+"\nAccepted samples "+Samples.Count+"; monotonicity-only substep halvings "+MonotonicitySubdivisions+"; maximum |collector energy residual| "+N(Samples.Max(s=>Math.Abs(s.CumulativeCollectorEnergyResidualJoules)))+
                " J. Subdivision guarantees a monotone bracketed implicit collector/charge root under a conservative slope bound; it is not local-truncation-error control. Collector startup is its dark resistive DC equilibrium and initial photo-base charge is exactly zero. Current-transfer ratio is Unknown when LED current is zero; it is never extrapolated by dividing dark/tail current by zero. Internal emitted/received light is an assumed radiant-power partition; receiver algebraic heat is not calibrated transient calorimetry or a photon-derived CTR law. Standalone fixture, not arbitrary general-project optocoupler stamping.";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
