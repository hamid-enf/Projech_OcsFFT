using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Analysis.InstrumentedNumerics;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class InstrumentedBuckRun
    {
        public static InstrumentedRun Solve(InstrumentedExperiment e,double maximumStep,CancellationToken cancellation)
        {
            var m=e.Buck;
            var p=m.Inputs;
            var f=e.Fixture;
            double time=0,current=0,output=0,kelvin=f["ambientK"],ambient=kelvin;
            double supply=f["inputV"],period=m.Period;
            double sourceWork=0,loadHeat=0,constructionHeat=0,thermalLoss=0,methodDefect=0;
            double oldIntegrator=0;
            int cycle=0;
            var control=m.SampleControl(oldIntegrator,output,supply);
            oldIntegrator=control.IntegratorDuty;
            var states=new List<InstrumentedSample>();
            var channels=new[] {
                Channel("input","V","Fixed positive input; ideal source is explicitly able to absorb regenerated energy"),
                Channel("output","V","Actual output capacitor voltage"),
                Channel("inductor-current","A","Signed synchronous output inductor current"),
                Channel("input-current","A","Actual high-switch branch current, zero during low phase"),
                Channel("switch-node","V","Inductor input after actual high/low switch voltage drop"),
                Channel("high-phase","1","Actual switch state used over accepted interval"),
                Channel("cycle","1","Integer cycle whose sampled controller determined applied duty"),
                Channel("duty","1","Cycle-held PWM duty, not an averaged converter gain"),
                Channel("integrator","1","Conditional-antiwindup controller state"),
                Channel("control-error","V","Error sampled at start of this PWM cycle"),
                Channel("control-limited","1","Cycle duty clipping receipt"),
                Channel("load-resistance","ohm","Actual pulse-selected output load"),
                Channel("construction-temperature","K","Combined switch/inductor lumped temperature"),
                Channel("construction-heat","W","High/low switch plus inductor DCR Joule heat"),
                Channel("magnetic-energy","J","Actual output-inductor field energy"),
                Channel("capacitor-energy","J","Actual output capacitor energy"),
                Channel("method-defect","J","Cumulative inductor/capacitor implicit-step defect, not heat"),
                Channel("inductor-residual","V","Source drive minus path drop, output and actual L derivative"),
                Channel("output-kcl","A","Inductor minus actual load and output-C history current"),
                Channel("electrical-residual","J","Signed input work minus load/metal heat, field/C energy and numerical defect"),
                Channel("thermal-residual","J","Actual metal heat minus ambient loss and stored sensible energy")
            };
            InstrumentedSample Sample(bool high,double load,double power,double kvl,double kcl,double er,double tr,string mode)
            {
                double switchResistance=p[high?"highOhms":"lowOhms"];
                double node=(high?supply:0)-switchResistance*current;
                return new InstrumentedSample(time,mode,("input",supply),("output",output),("inductor-current",current),("input-current",high?current:0),("switch-node",node),("high-phase",high?1:0),("cycle",cycle),("duty",control.AppliedDuty),("integrator",control.IntegratorDuty),("control-error",control.ErrorVolts),("control-limited",control.Limited?1:0),("load-resistance",load),("construction-temperature",kelvin),("construction-heat",power),("magnetic-energy",m.MagneticEnergy(current)),("capacitor-energy",m.CapacitorEnergy(output)),("method-defect",methodDefect),("inductor-residual",kvl),("output-kcl",kcl),("electrical-residual",er),("thermal-residual",tr));
            }
            states.Add(Sample(true,f["loadBaseR"],0,0,0,0,0,"initial-zero-field-and-charge"));
            while(time<f["duration"])
            {
                Budget(states.Count,cancellation);
                double resolution=CoupledTimeGrid.Resolution(time,f["duration"]);
                double cycleEnd=(cycle+1)*period;
                if(time>=cycleEnd-resolution)
                {
                    cycle++;
                    control=m.SampleControl(oldIntegrator,output,supply);
                    oldIntegrator=control.IntegratorDuty;
                    cycleEnd=(cycle+1)*period;
                }
                double highEnd=(cycle+control.AppliedDuty)*period;
                bool high=time<highEnd-resolution;
                double next=CoupledTimeGrid.Next(time,f["duration"],maximumStep,f["on"],f["off"],highEnd,cycleEnd),dt=next-time;
                double load=e.Pulse(time+dt*.5)?f["loadPulseR"]:f["loadBaseR"];
                double oldCurrent=current,oldOutput=output,drive=high?supply:0,path=m.PathResistance(high);
                double inductive=p["inductance"]/dt,capacitive=p["outputC"]/dt,admittance=capacitive+1/load;
                // Simultaneous backward-Euler inductor KVL and output-node KCL; no averaged duty-to-output shortcut.
                double denominator=(inductive+path)*admittance+1;
                current=((drive+inductive*oldCurrent)*admittance-capacitive*oldOutput)/denominator;
                output=(current+capacitive*oldOutput)/admittance;
                double inputCurrent=high?current:0,power=current*current*path;
                kelvin=(p["heatCapacity"]*kelvin/dt+ambient/p["thermalResistance"]+power)/(p["heatCapacity"]/dt+1/p["thermalResistance"]);
                m.RequireState(current,output,kelvin);
                sourceWork+=dt*supply*inputCurrent;
                loadHeat+=dt*output*output/load;
                constructionHeat+=dt*power;
                thermalLoss+=dt*(kelvin-ambient)/p["thermalResistance"];
                methodDefect+=.5*p["inductance"]*Math.Pow(current-oldCurrent,2)+.5*p["outputC"]*Math.Pow(output-oldOutput,2);
                double kvl=drive-current*path-output-p["inductance"]*(current-oldCurrent)/dt;
                double kcl=current-output/load-p["outputC"]*(output-oldOutput)/dt;
                double er=sourceWork-loadHeat-constructionHeat-m.MagneticEnergy(current)-m.CapacitorEnergy(output)-methodDefect;
                double tr=constructionHeat-thermalLoss-p["heatCapacity"]*(kelvin-ambient);
                Balance(kvl,Math.Abs(drive)+Math.Abs(output),"buck switched inductor KVL");
                Balance(kcl,Math.Abs(current),"buck actual output KCL");
                Balance(er,Math.Abs(sourceWork)+loadHeat+constructionHeat,"buck signed electrical energy");
                Balance(tr,constructionHeat+Math.Abs(thermalLoss),"buck lumped construction thermal");
                string mode=high?"high-switch-on":"low-switch-on";
                if(current<0) mode+=" / negative-synchronous-current";
                if(control.Limited) mode+=" / duty-limited";
                time=next;
                states.Add(Sample(high,load,power,kvl,kcl,er,tr,mode));
            }
            return new InstrumentedRun(e,maximumStep,channels,states,"Explicit per-cycle PI/conditional antiwindup PWM and actual switched L/R/C synchronous-buck solve. Both switches are bidirectional while on; fixed source MUST support regeneration. No deadtime, diode recovery, switch charge/loss, inductor saturation, capacitor ESR, input impedance/filter, gate-drive power, soft start or cycle current limit is inferred. Current/temperature limits refuse rather than pretending to protect. Implicit field/C defects are numerical, not heat; event edges are known PWM boundaries, not a continuous-control stability certificate.");
        }
    }
}
