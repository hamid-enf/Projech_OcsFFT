using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyDigitalPotAdapter
    {
        public static Dictionary<string,DigitalPotentiometerIc> Prepare(AssemblyUnknownLayout layout,double time,double[] previous,AssemblyMemory memory)
        {
            var result=memory.CopyDigital();
            foreach(var p in layout.Document.Components)
            {
                var spec=p.Analog?.DigitalPot;
                if(spec==null) continue;
                var ic=memory.Digital(p.Id)??new DigitalPotentiometerIc(spec);
                double vdd=layout.Pin(previous,p,"VDD"),vss=layout.Pin(previous,p,"VSS");
                double supply=vdd-vss;
                bool Logic(string pin)
                {
                    double input=layout.Pin(previous,p,pin)-vss;
                    if(supply==0)
                    {
                        if(Math.Abs(input)>1e-12) throw new InvalidOperationException("Unpowered digital-pot logic back-power is not modeled.");
                        return false;
                    }
                    if(input< -1e-9||input>supply+1e-9) throw new InvalidOperationException("Digital-pot logic input is outside its actual supply rails.");
                    if(input<=supply*.3) return false;
                    if(input>=supply*.7) return true;
                    throw new InvalidOperationException("Digital-pot sampled logic input is in the undefined threshold interval.");
                }
                if(ic.Pins==null||time>ic.Pins.Seconds)
                {
                    bool sampledCs=Logic("CS");
                    bool cs=supply==0?true:sampledCs;
                    ic.Apply(new DigitalPotentiometerPins(time,vdd,vss,cs,Logic("SCLK"),Logic("SDI")));
                }
                result[p.Id]=ic;
            }
            return result;
        }
        public static void Stamp(AssemblyEvaluation e,AssemblyComponent p,AssemblyInterval t)
        {
            var spec=p.Analog.DigitalPot;
            var ic=t.Memory.Digital(p.Id)??throw new InvalidOperationException("Missing prepared digital-pot frame state.");
            double vdd=e.Pin(p,"VDD"),vss=e.Pin(p,"VSS"),span=vdd-vss;
            bool validPower=span>=spec.MinimumSupplyVolts&&span<=spec.MaximumSupplyVolts;
            if(e.Strict)
            {
                if(!validPower&&Math.Abs(span)>1e-12) throw new InvalidOperationException("Digital-pot supply is in unknown brownout/overvoltage domain.");
                if(validPower!=ic.Powered) throw new InvalidOperationException("Digital-pot power changes inside an interval; use an explicit settled boundary/initial condition.");
                foreach(string pin in new[] {"A","W","B","CS","SCLK","SDI"})
                    if(e.Pin(p,pin)<vss-1e-9||e.Pin(p,pin)>vdd+1e-9) throw new InvalidOperationException("Digital-pot external terminal exceeds supply rails.");
            }
            double fraction=(double)ic.Code/(spec.Codes-1);
            double upper=ic.Powered?spec.EndOhms+spec.TrackOhms*(1-fraction):spec.OffOhms;
            double lower=ic.Powered?spec.EndOhms+spec.TrackOhms*fraction:spec.OffOhms;
            double contact=ic.Powered&&!ic.Shutdown?spec.WiperOhms:spec.OffOhms;
            double a=e.Pin(p,"A"),w=e.Pin(p,"W"),b=e.Pin(p,"B");
            double tap=(a/upper+w/contact+b/lower)/(1/upper+1/contact+1/lower);
            double ia=(a-tap)/upper,iw=(w-tap)/contact,ib=(b-tap)/lower;
            e.Current(p,"A",ia);
            e.Current(p,"W",iw);
            e.Current(p,"B",ib);
            double supplyCurrent=ic.Powered?spec.QuiescentAmps:0;
            e.Pair(p,"VDD","VSS",supplyCurrent);
            double track=ia*ia*upper+ib*ib*lower;
            double contactPower=iw*iw*contact;
            e.Observe(p,"register-code","1",ic.Code);
            e.Observe(p,"captured-frame-bits","1",ic.CapturedBits);
            e.Observe(p,"committed-commands","1",ic.CommittedCommands);
            e.Observe(p,"powered","1",ic.Powered?1:0);
            e.Observe(p,"shutdown","1",ic.Shutdown?1:0);
            e.Observe(p,"tap-voltage","V",tap);
            e.Observe(p,"track-power","W",track);
            e.Observe(p,"contact-power","W",contactPower);
            e.Observe(p,"supply-power","W",span*supplyCurrent);
            if(e.Strict&&(track>spec.MaximumTrackWatts||Math.Max(Math.Abs(ia),Math.Max(Math.Abs(iw),Math.Abs(ib)))>spec.MaximumAnalogAmps))
                throw new InvalidOperationException("Digital-pot analog current/track-power validity exceeded.");
        }
    }
}
