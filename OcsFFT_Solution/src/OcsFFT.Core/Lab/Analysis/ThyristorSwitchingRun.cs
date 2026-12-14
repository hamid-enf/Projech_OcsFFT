using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThyristorFixtureSettings
    {
        public double SourcePeakVolts { get; }
        public double FrequencyHz { get; }
        public double SourceOhms { get; }
        public double LoadOhms { get; }
        public double SnubberFarads { get; }
        public double SnubberOhms { get; }
        public double GateVolts { get; }
        public double GateSourceOhms { get; }
        public double GateDelaySeconds { get; }
        public double GateWidthSeconds { get; }
        public ThyristorFixtureSettings(double sourcePeak,double frequency,double sourceOhms,double loadOhms,double snubber,double gateVolts,double gateOhms,double gateDelay,double gateWidth,double snubberOhms=1000)
        {
            if(!double.IsFinite(sourcePeak)||sourcePeak<=0||sourcePeak>2000||!double.IsFinite(frequency)||frequency<1||frequency>1e5) throw new ArgumentException("Bounded AC source required.");
            foreach(double r in new[] {sourceOhms,loadOhms,gateOhms,snubberOhms}) if(!double.IsFinite(r)||r<.001||r>1e9) throw new ArgumentException("Explicit positive source/load/gate resistance required.");
            if(!double.IsFinite(snubber)||snubber<1e-12||snubber>.01||!double.IsFinite(gateVolts)||gateVolts<0||gateVolts>100
                ||!double.IsFinite(gateDelay)||!double.IsFinite(gateWidth)||gateDelay<0||gateWidth<=0||gateDelay+gateWidth>=.5/frequency)
                throw new ArgumentException("Bounded explicit main-terminal snubber and gate pulse wholly inside each half-cycle required.");
            CoupledTimeGrid.RequirePulse(gateDelay,gateDelay+gateWidth);
            SourcePeakVolts=sourcePeak;
            FrequencyHz=frequency;
            SourceOhms=sourceOhms;
            LoadOhms=loadOhms;
            SnubberFarads=snubber;
            SnubberOhms=snubberOhms;
            GateVolts=gateVolts;
            GateSourceOhms=gateOhms;
            GateDelaySeconds=gateDelay;
            GateWidthSeconds=gateWidth;
        }
        public double Drive(double seconds) => SourcePeakVolts*Math.Sin(2*Math.PI*FrequencyHz*seconds);
        public double Gate(double seconds,ThyristorFamily family)
        {
            if(family==ThyristorFamily.Diac) return 0;
            double half=.5/FrequencyHz,index=Math.Floor(seconds/half),phase=seconds-index*half;
            if(phase<GateDelaySeconds||phase>=GateDelaySeconds+GateWidthSeconds) return 0;
            return family==ThyristorFamily.Triac&&((long)index&1)!=0?-GateVolts:GateVolts;
        }
        public double Split(double time,double candidate)
        {
            double half=.5/FrequencyHz,index=Math.Floor(time/half);
            foreach(double cycle in new[] {index,index+1})
                foreach(double offset in new[] {0.0,GateDelaySeconds,GateDelaySeconds+GateWidthSeconds,half})
                {
                    double edge=cycle*half+offset;
                    if(edge>time+CoupledTimeGrid.Resolution(time,Math.Max(time,candidate))&&edge<candidate) candidate=edge;
                }
            return candidate;
        }
        public static ThyristorFixtureSettings Educational() => new ThyristorFixtureSettings(40,50,10,100,1e-7,3,330,.003,.001);
    }
    public sealed class ThyristorSwitchingSample
    {
        public double Seconds { get; internal set; }
        public ThyristorMode Mode { get; internal set; }
        public int ConductionDirection { get; internal set; }
        public bool Transition { get; internal set; }
        public double TerminalVolts { get; internal set; }
        public double MainAmps { get; internal set; }
        public double GateSourceVolts { get; internal set; }
        public double GateAmps { get; internal set; }
        public double SourceAmps { get; internal set; }
        public double LoadVolts { get; internal set; }
        public double MainDeviceWatts { get; internal set; }
        public double GateDeviceWatts { get; internal set; }
        public double MainResistorWatts { get; internal set; }
        public double CapacitorVolts { get; internal set; }
        public double SnubberAmps { get; internal set; }
        public double SnubberResistorWatts { get; internal set; }
        public double CapacitorJoules { get; internal set; }
        public double CapacitorNumericalDefectJoules { get; internal set; }
        public double CumulativeMainEnergyResidualJoules { get; internal set; }
        public double KclResidualAmps { get; internal set; }
        public double BelowHoldingSeconds { get; internal set; }
        public double RecoveryRemainingSeconds { get; internal set; }
    }
    public sealed class ThyristorSwitchingRun
    {
        public ThyristorModel Model { get; }
        public ThyristorFixtureSettings Fixture { get; }
        public double MaximumStep { get; }
        public IReadOnlyList<ThyristorSwitchingSample> Samples { get; }
        private ThyristorSwitchingRun(ThyristorModel model,ThyristorFixtureSettings fixture,double step,List<ThyristorSwitchingSample> samples)
        {
            Model=model;
            Fixture=fixture;
            MaximumStep=step;
            Samples=samples.AsReadOnly();
        }
        public static ThyristorSwitchingRun Solve(ThyristorModel model,ThyristorFixtureSettings fixture,double step,double duration,CancellationToken cancellation=default(CancellationToken))
        {
            if(model==null||fixture==null||!double.IsFinite(step)||!double.IsFinite(duration)||step<=0||duration<=0||duration>10||step>1/fixture.FrequencyHz/64)
                throw new ArgumentException("Bounded thyristor fixture, step <= period/64 and at most 16000 nominal intervals required.");
            CoupledTimeGrid.RequireRun(step,duration,16000);
            double passiveCurrentEnvelope=fixture.SourcePeakVolts/(fixture.SourceOhms+fixture.LoadOhms)+fixture.SourcePeakVolts/fixture.SnubberOhms;
            if(passiveCurrentEnvelope>model.Value("maximumAmps"))
                throw new ArgumentException("Passive source/snubber instantaneous-current envelope exceeds model support. Reduce source or add resistance; the conservative envelope may refuse a safe phase-limited case rather than silently missing a substep discharge peak.");
            double time=0,capacitorVolts=0,lowTime=0,recovery=0,work=0,heat=0,numerical=0;
            var mode=ThyristorMode.Blocking;
            int direction=1;
            var samples=new List<ThyristorSwitchingSample> {new ThyristorSwitchingSample {Seconds=0,Mode=mode,ConductionDirection=1}};
            int count=0;
            while(time<duration)
            {
                cancellation.ThrowIfCancellationRequested();
                if(++count>17000) throw new InvalidOperationException("Thyristor interval/edge sample budget exhausted.");
                double candidate=CoupledTimeGrid.Next(time,duration,step);
                double next=model.Family==ThyristorFamily.Diac?candidate:fixture.Split(time,candidate),dt=next-time;
                double source=fixture.Drive(next),gateSource=fixture.Gate(time+.5*dt,model.Family),gate=model.GateCurrent(gateSource,fixture.GateSourceOhms);
                if(model.Family!=ThyristorFamily.Diac&&Math.Abs(gate)>model.Value("maximumGateAmps")) throw new InvalidOperationException("Gate current exceeds model support.");
                var previousMode=mode;
                if(mode==ThyristorMode.Recovering)
                {
                    recovery=Math.Max(0,recovery-dt);
                    if(recovery==0) mode=ThyristorMode.Blocking;
                }
                double SolveFor(ThyristorMode state,int sign)
                {
                    double lo=-model.Value("maximumVolts"),hi=model.Value("maximumVolts"),g=1/(fixture.SourceOhms+fixture.LoadOhms),gc=fixture.SnubberFarads/(dt+fixture.SnubberOhms*fixture.SnubberFarads);
                    double Residual(double v) => g*(v-source)+gc*(v-capacitorVolts)+model.MainCurrent(v,state,sign);
                    if(Residual(lo)>0||Residual(hi)<0) throw new InvalidOperationException("Main-terminal voltage exceeds explicit thyristor support.");
                    for(int iteration=0;iteration<85;iteration++)
                    {
                        double mid=lo+(hi-lo)*.5;
                        if(Residual(mid)>0) hi=mid; else lo=mid;
                    }
                    return lo+(hi-lo)*.5;
                }
                double solved=SolveFor(mode,direction);
                bool gated=model.GateTriggers(gate,solved);
                if(mode==ThyristorMode.Blocking&&(gated||model.BreaksOver(solved)))
                {
                    direction=model.Family==ThyristorFamily.Scr?1:solved>=0?1:-1;
                    if(model.Family!=ThyristorFamily.Scr||solved>0)
                    {
                        mode=ThyristorMode.GateConducting;
                        solved=SolveFor(mode,direction);
                        lowTime=0;
                    }
                }
                double current=model.MainCurrent(solved,mode,direction);
                if(mode==ThyristorMode.GateConducting&&direction*current>=model.Value("latchingAmps")) mode=ThyristorMode.Latched;
                else if(mode==ThyristorMode.GateConducting&&!gated&&model.Family!=ThyristorFamily.Diac)
                {
                    mode=ThyristorMode.Recovering;
                    recovery=model.Value("recoverySeconds");
                    solved=SolveFor(mode,direction);
                    current=model.MainCurrent(solved,mode,direction);
                }
                if(mode==ThyristorMode.Latched||mode==ThyristorMode.GateConducting&&model.Family==ThyristorFamily.Diac)
                {
                    lowTime=direction*current<model.Value("holdingAmps")?lowTime+dt:0;
                    if(lowTime>=model.Value("belowHoldingSeconds")&&direction*current<model.Value("holdingAmps"))
                    {
                        mode=gated?ThyristorMode.GateConducting:ThyristorMode.Recovering;
                        recovery=gated?0:model.Value("recoverySeconds");
                        solved=SolveFor(mode,direction);
                        current=model.MainCurrent(solved,mode,direction);
                    }
                }
                if(Math.Abs(current)>model.Value("maximumAmps")) throw new InvalidOperationException("Main thyristor current exceeds support; no surge/failure waveform guessed.");
                double input=(source-solved)/(fixture.SourceOhms+fixture.LoadOhms);
                double cap=fixture.SnubberFarads*(solved-capacitorVolts)/(dt+fixture.SnubberOhms*fixture.SnubberFarads);
                double newCapacitorVolts=capacitorVolts+dt*cap/fixture.SnubberFarads;
                double snubberHeat=cap*cap*fixture.SnubberOhms;
                double device=solved*current,resistors=input*input*(fixture.SourceOhms+fixture.LoadOhms),energy=.5*fixture.SnubberFarads*newCapacitorVolts*newCapacitorVolts;
                double defect=.5*fixture.SnubberFarads*Math.Pow(newCapacitorVolts-capacitorVolts,2),gateHeat=gateSource*gate-gate*gate*fixture.GateSourceOhms;
                work+=dt*source*input;
                heat+=dt*(device+resistors+snubberHeat);
                numerical+=defect;
                double residual=work-heat-numerical-energy;
                if(Math.Abs(residual)>1e-11+1e-7*(Math.Abs(work)+heat+energy)||device< -1e-12||gateHeat< -1e-12)
                    throw new InvalidOperationException("Thyristor accepted RC terminal-energy bookkeeping failed.");
                samples.Add(new ThyristorSwitchingSample {
                    Seconds=next,Mode=mode,ConductionDirection=direction,Transition=mode!=previousMode,TerminalVolts=solved,MainAmps=current,GateSourceVolts=gateSource,GateAmps=gate,
                    SourceAmps=input,LoadVolts=input*fixture.LoadOhms,MainDeviceWatts=device,GateDeviceWatts=gateHeat,MainResistorWatts=resistors,CapacitorVolts=newCapacitorVolts,SnubberAmps=cap,SnubberResistorWatts=snubberHeat,CapacitorJoules=energy,
                    CapacitorNumericalDefectJoules=defect,CumulativeMainEnergyResidualJoules=residual,KclResidualAmps=input-current-cap,BelowHoldingSeconds=lowTime,RecoveryRemainingSeconds=recovery
                });
                capacitorVolts=newCapacitorVolts;
                time=next;
            }
            return new ThyristorSwitchingRun(model,fixture,step,samples);
        }
        public string Csv()
        {
            var text=new StringBuilder("# Endpoint-detected hybrid mode changes; capacitor states accepted by implicit BE. Gate source is midpoint/left-interval pulse value. Numeric capacitor defect is not device heat.\ntime_s,mode,direction,transition,device_V,main_A,gate_source_V,gate_A,source_A,load_V,device_W,gate_device_W,main_resistors_W,capacitor_V,snubber_A,snubber_R_W,capacitor_J,numeric_cap_defect_J,cumulative_energy_residual_J,KCL_A,below_holding_s,recovery_remaining_s\n");
            foreach(var s in Samples)
                text.Append(N(s.Seconds)).Append(',').Append(s.Mode).Append(',').Append(s.ConductionDirection).Append(',').Append(s.Transition?"true":"false").Append(',')
                    .Append(string.Join(",",new[] {s.TerminalVolts,s.MainAmps,s.GateSourceVolts,s.GateAmps,s.SourceAmps,s.LoadVolts,s.MainDeviceWatts,s.GateDeviceWatts,s.MainResistorWatts,s.CapacitorVolts,s.SnubberAmps,s.SnubberResistorWatts,
                        s.CapacitorJoules,s.CapacitorNumericalDefectJoules,s.CumulativeMainEnergyResidualJoules,s.KclResidualAmps,s.BelowHoldingSeconds,s.RecoveryRemainingSeconds}.Select(N))).AppendLine();
            return text.ToString();
        }
        public string Describe()
        {
            return Model.Describe()+"\nConnected sine source + source R + load R feed the actual main-terminal device || series snubber R+C. A real snubber resistor limits capacitor-discharge current; no capacitor is instantaneously shorted by a mode change. Actual gate source/R references cathode or MT1. Accepted samples "+Samples.Count+
                "; mode transitions "+Samples.Count(s=>s.Transition)+"; max |main energy residual| "+N(Samples.Max(s=>Math.Abs(s.CumulativeMainEnergyResidualJoules)))+
                " J. Latching/commutation thresholds are endpoint-detected hybrid events, not a semiconductor carrier PDE or exact continuous event solve. Initial main capacitor is explicitly uncharged. The passive source/snubber instantaneous-current envelope is conservatively checked, independently of accepted sample peaks. Pulse edges split integration intervals. Holding/recovery are phenomenological timing assumptions; no Qrr or avalanche energy is fabricated. Standalone fixture only, not arbitrary general-project thyristor stamping.";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
