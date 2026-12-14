using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyIsolatedStamp
    {
        public static void Apply(AssemblyEvaluation x,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var e=part.Coupled;
            if(e.RelayContacts!=null) AssemblyRelayContactStamp.Apply(x,layout,part,interval);
            else if(e.Relay!=null) Relay(x,layout,part,interval);
            else if(e.Thyristor!=null) Thyristor(x,part,interval);
            else if(e.Optocoupler!=null) Optical(x,layout,part,interval);
            else Fuse(x,layout,part,interval);
            AssemblyDielectricStamp.Apply(x,layout,part,interval);
        }
        private static void Relay(AssemblyEvaluation x,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var m=part.Coupled.Relay;
            double lambda=x.State(part,"linkage"),position=x.State(part,"position"),velocity=x.State(part,"velocity");
            double oldLambda=layout.State(interval.Previous,part,"linkage"),oldPosition=layout.State(interval.Previous,part,"position"),oldVelocity=layout.State(interval.Previous,part,"velocity");
            double current=m.Current(lambda,position),force=m.Force(lambda),dt=interval.Step;
            double freeVelocity=(m.Value("mass")*oldVelocity/dt+force-m.Value("preload")-m.Value("spring")*position)/(m.Value("mass")/dt+m.Value("damping"));
            double freePosition=oldPosition+dt*freeVelocity,stopped=Math.Clamp(freePosition,0,m.Value("travel"));
            double expectedVelocity=freePosition<=0||freePosition>=m.Value("travel")?0:freeVelocity;
            x.Equation(part,"linkage",(lambda-oldLambda)/dt+m.CoilOhms*current-x.Voltage(part,"coil+","coil-"));
            x.Equation(part,"position",position-stopped);
            x.Equation(part,"velocity",velocity-expectedVelocity);
            x.Pair(part,"coil+","coil-",current);
            bool operated=interval.Memory.Get(part.Id+".operated")!=0;
            double noResistance=m.Value(operated?"closedOhms":"openOhms"),ncResistance=m.Value(operated?"openOhms":"closedOhms");
            double no=x.Voltage(part,"COM","NO")/noResistance,nc=x.Voltage(part,"COM","NC")/ncResistance;
            x.Pair(part,"COM","NO",no);
            x.Pair(part,"COM","NC",nc);
            if(x.Strict&&(Math.Abs(current)>m.Value("maximumCoilAmps")||Math.Abs(no)>m.Value("maximumContactAmps")||Math.Abs(nc)>m.Value("maximumContactAmps"))) throw new InvalidOperationException("Wired relay exceeds supported coil/contact currents.");
            x.Observe(part,"position","m",position);
            x.Observe(part,"velocity","m/s",velocity);
            x.Observe(part,"coil-current","A",current);
            x.Observe(part,"operated","1",operated?1:0);
            x.Observe(part,"magnetic-energy","J",m.MagneticEnergy(lambda,position));
            x.Observe(part,"mechanical-energy","J",m.SpringPotential(position)+.5*m.Value("mass")*velocity*velocity);
            x.Observe(part,"coil-heat","W",m.CoilOhms*current*current);
        }
        private static void Thyristor(AssemblyEvaluation x,AssemblyComponent part,AssemblyInterval interval)
        {
            var m=part.Coupled.Thyristor;
            string plus=m.Family==ThyristorFamily.Scr?"A":m.Family==ThyristorFamily.Triac?"MT2":"T2";
            string minus=m.Family==ThyristorFamily.Scr?"K":m.Family==ThyristorFamily.Triac?"MT1":"T1";
            double voltage=x.Voltage(part,plus,minus);
            var mode=(ThyristorMode)(int)interval.Memory.Get(part.Id+".mode");
            int direction=(int)interval.Memory.Get(part.Id+".direction",1);
            double gate=0;
            if(m.Family!=ThyristorFamily.Diac)
            {
                double vg=x.Voltage(part,"G",minus);
                if(m.Family==ThyristorFamily.Scr&&vg< -1e-9) throw new InvalidOperationException("Reverse SCR gate drive is unsupported.");
                gate=Math.Sign(vg)*Math.Max(0,Math.Abs(vg)-m.Value("gateDrop"))/m.Value("gateOhms");
                x.Pair(part,"G",minus,gate);
                if(x.Strict&&Math.Abs(gate)>m.Value("maximumGateAmps")) throw new InvalidOperationException("Wired thyristor gate current support exceeded.");
            }
            var intervalMode=mode==ThyristorMode.GateConducting&&m.Family!=ThyristorFamily.Diac&&!m.GateTriggers(gate,voltage)?ThyristorMode.Blocking:mode;
            double current=m.MainCurrent(voltage,intervalMode,direction);
            x.Pair(part,plus,minus,current);
            if(x.Strict&&Math.Abs(current)>m.Value("maximumAmps")) throw new InvalidOperationException("Wired thyristor main current support exceeded.");
            x.Observe(part,"main-voltage","V",voltage);
            x.Observe(part,"main-current","A",current);
            x.Observe(part,"gate-current","A",gate);
            x.Observe(part,"mode","1",(int)intervalMode);
            x.Observe(part,"direction","1",direction);
        }
        private static double Led(PhototransistorOptocouplerModel m,double volts)
        {
            if(volts< -1e-9||volts>m.Value("maximumLedVolts")) throw new InvalidOperationException("Optocoupler LED terminal voltage unsupported; no reverse-junction law guessed.");
            if(volts<=0) return 0;
            double nvt=m.Value("ledEmission")*8.617333262145e-5*m.Value("kelvin");
            double lo=0,hi=m.Value("maximumLedAmps");
            double Voltage(double amps) => nvt*Math.Log(1+amps/m.Value("ledIs"))+amps*m.Value("ledSeriesOhms");
            if(Voltage(hi)<volts) throw new InvalidOperationException("Optocoupler LED current support exceeded; add an actual external limiter.");
            for(int iteration=0;iteration<70;iteration++)
            {
                double mid=lo+(hi-lo)*.5;
                if(Voltage(mid)>volts) hi=mid; else lo=mid;
            }
            return lo+(hi-lo)*.5;
        }
        private static void Optical(AssemblyEvaluation x,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var m=part.Coupled.Optocoupler;
            double led=Led(m,x.Voltage(part,"A","K")),collector=x.Voltage(part,"C","E");
            double charge=x.State(part,"base-charge"),old=layout.State(interval.Previous,part,"base-charge");
            double output=m.CollectorCurrent(collector,charge);
            x.Pair(part,"A","K",led);
            x.Pair(part,"C","E",output);
            x.Equation(part,"base-charge",(charge-old)/interval.Step+charge/m.Lifetime(collector)-m.ChargeInjectionAmps(led));
            if(x.Strict&&output>m.Value("maximumCollectorAmps")) throw new InvalidOperationException("Wired optocoupler collector current exceeds support.");
            x.Observe(part,"led-current","A",led);
            x.Observe(part,"collector-current","A",output);
            x.Observe(part,"collector-voltage","V",collector);
            x.Observe(part,"base-charge","C",charge);
        }
        private static void Fuse(AssemblyEvaluation x,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var m=part.Coupled.Fuse;
            double h=x.State(part,"enthalpy"),old=layout.State(interval.Previous,part,"enthalpy"),volts=x.Voltage(part,"1","2");
            bool open=interval.Memory.Get(part.Id+".opened")!=0;
            double r=m.Resistance(h,open),current=volts/r,kelvin=m.Kelvin(h);
            x.Pair(part,"1","2",current);
            x.Equation(part,"enthalpy",(h-old)/interval.Step+m.Value("cooling")*(kelvin-m.Value("ambientKelvin"))-volts*current);
            if(x.Strict&&Math.Abs(current)>m.Value("maximumAmps")) throw new InvalidOperationException("Wired fuse current support exceeded.");
            x.Observe(part,"enthalpy","J",h);
            x.Observe(part,"temperature","K",kelvin);
            x.Observe(part,"opened","1",open?1:0);
            x.Observe(part,"melt-fraction","1",m.MeltFraction(h));
            x.Observe(part,"joule","W",volts*current);
        }
    }
}
