using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Analysis.InstrumentedNumerics;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class InstrumentedSensorRun
    {
        public static InstrumentedRun Temperature(InstrumentedExperiment e,double maximumStep,CancellationToken cancellation)
        {
            var m=e.Temperature;
            var p=m.Inputs;
            var f=e.Fixture;
            double t=f["ambientLow"],time=0,heat=0,cooling=0;
            double initial=t,source=f["sourceV"],series=f["seriesR"];
            double slope=m.MaximumPowerSlope(source,series);
            double safeStep=slope>p["thermalConductance"]?p["heatCapacity"]/(2*(slope-p["thermalConductance"])):maximumStep;
            double step=Math.Min(maximumStep,safeStep);
            if(step<1e-10) throw new InvalidOperationException("Sensor electrothermal uniqueness subdivision exceeds supported clock resolution.");
            var channels=new[] {
                Channel("temperature","K","Actual sensing-element temperature including self heating"),
                Channel("ambient","K","Imposed thermal environment over the accepted interval"),
                Channel("resistance","ohm","Independent temperature-dependent material law"),
                Channel("current","A","Actual divider loop current"),
                Channel("terminal","V","Actual sensing element terminal voltage"),
                Channel("joule","W","I squared R in sensing element"),
                Channel("cooling","W","Signed element-to-environment heat flow"),
                Channel("stored","J","Sensible energy relative to initial element temperature"),
                Channel("thermal-residual","J","Cumulative Joule minus cooling minus sensible energy"),
                Channel("indicated","K","Inverted same material law, not independent calibration proof")
            };
            var states=new List<InstrumentedSample>();
            InstrumentedSample Sample(double ambient,double residual)
            {
                double r=m.Resistance(t),i=m.DividerCurrent(source,series,t);
                return new InstrumentedSample(time,ambient==f["ambientHigh"]&&ambient!=f["ambientLow"]?"driven-environment-interval":"base-environment-interval",("temperature",t),("ambient",ambient),("resistance",r),("current",i),("terminal",i*r),("joule",i*i*r),("cooling",p["thermalConductance"]*(t-ambient)),("stored",p["heatCapacity"]*(t-initial)),("thermal-residual",residual),("indicated",m.IndicatedKelvin(r)));
            }
            states.Add(Sample(initial,0));
            while(time<f["duration"])
            {
                Budget(states.Count,cancellation);
                double next=e.Next(time,step),dt=next-time,ambient=e.Pulse(time+dt*.5)?f["ambientHigh"]:f["ambientLow"],old=t;
                double Residual(double candidate)
                {
                    double r=m.Resistance(candidate),i=source/(series+r);
                    return p["heatCapacity"]*(candidate-old)/dt+p["thermalConductance"]*(candidate-ambient)-i*i*r;
                }
                t=Root(Residual,p["minimumKelvin"],p["maximumKelvin"]);
                double current=m.DividerCurrent(source,series,t),power=current*current*m.Resistance(t);
                heat+=dt*power;
                cooling+=dt*p["thermalConductance"]*(t-ambient);
                double residual=heat-cooling-p["heatCapacity"]*(t-initial);
                Balance(residual,heat+Math.Abs(cooling),"sensing-element thermal");
                time=next;
                states.Add(Sample(ambient,residual));
            }
            return new InstrumentedRun(e,maximumStep,channels,states,"Implicit unique electrothermal divider solve; conservative power-slope subdivision, not LTE control. Prescribed environment, no radiative/distributed thermal model or calibrated sensor class.");
        }
        public static InstrumentedRun Optical(InstrumentedExperiment e,double maximumStep,CancellationToken cancellation)
        {
            var m=e.Photodiode;
            var p=m.Inputs;
            var f=e.Fixture;
            double time=0,anode=0,photo=0,bias=f["biasV"],cap=p["junctionC"],load=f["loadR"];
            double initialEnergy=.5*cap*bias*bias,work=0,deviceWork=0,loadHeat=0,defect=0;
            var channels=new[] {
                Channel("anode","V","Actual anode potential with cathode at fixed bias"),
                Channel("junction","V","Anode minus cathode junction voltage"),
                Channel("incident","W","Imposed optical power, independent of electrical bias"),
                Channel("photocurrent","A","Accepted first-order collected carrier current"),
                Channel("conductive-current","A","Signed anode-to-cathode Shockley/leakage/photo current"),
                Channel("capacitor-current","A","Junction capacitor current anode to cathode"),
                Channel("load-current","A","Anode-to-ground load current"),
                Channel("capacitor-energy","J","Actual junction capacitor energy"),
                Channel("method-defect","J","Cumulative backward-Euler capacitor defect, not heat"),
                Channel("kcl-residual","A","Anode conductive plus capacitor plus load current"),
                Channel("electrical-residual","J","Bias work minus signed conductive work, load heat, capacitor delta and defect"),
                Channel("carrier-residual","A","Implicit first-order collection-state equation")
            };
            var states=new List<InstrumentedSample>();
            InstrumentedSample Sample(double watts,double ic,double kcl,double residual,double carrier)
            {
                double v=anode-bias,j=m.ConductiveCurrent(v,photo);
                return new InstrumentedSample(time,watts>0?"illuminated":"dark",("anode",anode),("junction",v),("incident",watts),("photocurrent",photo),("conductive-current",j),("capacitor-current",ic),("load-current",anode/load),("capacitor-energy",.5*cap*v*v),("method-defect",defect),("kcl-residual",kcl),("electrical-residual",residual),("carrier-residual",carrier));
            }
            states.Add(Sample(0,0,0,0,0));
            while(time<f["duration"])
            {
                Budget(states.Count,cancellation);
                double next=e.Next(time,maximumStep),dt=next-time,watts=e.Pulse(time+dt*.5)?f["incidentW"]:0;
                double oldAnode=anode,oldPhoto=photo;
                photo=m.CollectedCurrent(photo,watts,dt);
                double Residual(double a) => a/load+m.TrialCurrent(a-bias,photo)+cap*(a-oldAnode)/dt;
                // Keep the subtracted junction endpoints representably inside support.
                double lower=bias-p["maximumReverseV"],upper=bias+p["maximumForwardV"];
                while(lower-bias< -p["maximumReverseV"]) lower=Math.BitIncrement(lower);
                while(upper-bias>p["maximumForwardV"]) upper=Math.BitDecrement(upper);
                anode=Root(Residual,lower,upper);
                double v=anode-bias,j=m.ConductiveCurrent(v,photo),ic=cap*(anode-oldAnode)/dt,kcl=anode/load+j+ic;
                double inputCurrent=-(j+ic);
                work+=dt*bias*inputCurrent;
                deviceWork+=dt*v*j;
                loadHeat+=dt*anode*anode/load;
                defect+=.5*cap*Math.Pow(anode-oldAnode,2);
                double residual=work-deviceWork-loadHeat-(.5*cap*v*v-initialEnergy)-defect;
                double carrier=(photo-oldPhoto)/dt-(m.PhotoTarget(watts)-photo)/p["collectionTau"];
                Balance(kcl,Math.Abs(j)+Math.Abs(ic),"photodiode KCL");
                Balance(residual,Math.Abs(work)+Math.Abs(deviceWork)+loadHeat,"photodiode electrical");
                time=next;
                states.Add(Sample(watts,ic,kcl,residual,carrier));
            }
            return new InstrumentedRun(e,maximumStep,channels,states,"Implicit photodiode carrier and loaded junction-capacitance solve. Signed conductive electrical work can be negative under illumination; it is NOT heat or an optical conversion-efficiency certificate. Initial reverse-biased junction capacitor energy is explicit. Initial algebraic KCL is not an interval receipt.");
        }
        public static InstrumentedRun Magnetic(InstrumentedExperiment e,double maximumStep,CancellationToken cancellation)
        {
            var m=e.Hall;
            var p=m.Inputs;
            var f=e.Fixture;
            double supply=f["supplyV"],load=f["loadR"],cap=f["outputC"],time=0;
            double source=m.Target(f["fieldLow"],supply),output=source/(1+p["outputOhms"]/load),initial=.5*cap*output*output;
            double work=0,heat=0,defect=0;
            var channels=new[] {
                Channel("field","T","Signed imposed field normal to Hall plate"),
                Channel("internal-source","V","Accepted internal response state"),
                Channel("output","V","Actual loaded output capacitor potential"),
                Channel("output-current","A","Finite output-stage source current"),
                Channel("idle-power","W","Actual imposed supply times assumed idle current"),
                Channel("output-stage-heat","W","Output-stage resistance dissipation only"),
                Channel("capacitor-energy","J","Output capacitor energy"),
                Channel("kcl-residual","A","Output stage minus load minus capacitor current"),
                Channel("response-residual","V/s","First-order internal response equation"),
                Channel("output-energy-residual","J","Internal ideal-source work minus output R/load/C and method defect")
            };
            var states=new List<InstrumentedSample>();
            InstrumentedSample Sample(double field,double kcl,double response,double residual)
            {
                double current=m.OutputCurrent(source,output);
                return new InstrumentedSample(time,"powered-magnetic-response",("field",field),("internal-source",source),("output",output),("output-current",current),("idle-power",supply*p["supplyAmps"]),("output-stage-heat",current*current*p["outputOhms"]),("capacitor-energy",.5*cap*output*output),("kcl-residual",kcl),("response-residual",response),("output-energy-residual",residual));
            }
            states.Add(Sample(f["fieldLow"],0,0,0));
            while(time<f["duration"])
            {
                Budget(states.Count,cancellation);
                double next=e.Next(time,maximumStep),dt=next-time,field=e.Pulse(time+dt*.5)?f["fieldHigh"]:f["fieldLow"];
                double oldSource=source,oldOutput=output;
                source=m.Advance(source,field,supply,dt);
                output=(source/p["outputOhms"]+cap*oldOutput/dt)/(1/p["outputOhms"]+1/load+cap/dt);
                double current=m.OutputCurrent(source,output),ic=cap*(output-oldOutput)/dt,kcl=current-output/load-ic;
                double response=(source-oldSource)/dt-(m.Target(field,supply)-source)/p["responseTau"];
                work+=dt*source*current;
                heat+=dt*(current*current*p["outputOhms"]+output*output/load);
                defect+=.5*cap*Math.Pow(output-oldOutput,2);
                double residual=work-heat-(.5*cap*output*output-initial)-defect;
                Balance(kcl,Math.Abs(current),"Hall output KCL");
                Balance(residual,Math.Abs(work)+heat,"Hall output RC");
                time=next;
                states.Add(Sample(field,kcl,response,residual));
            }
            return new InstrumentedRun(e,maximumStep,channels,states,"Ratiometric signed-field sensor with internal first-order state and actual loaded output RC. Output identity references the internal controlled source, not a complete supply-rail energy model. No magnetic hysteresis, noise spectrum, cross-axis error or calibration class is inferred.");
        }
    }
}
