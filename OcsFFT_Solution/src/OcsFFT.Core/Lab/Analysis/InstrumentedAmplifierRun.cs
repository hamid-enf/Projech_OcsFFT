using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Analysis.InstrumentedNumerics;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class InstrumentedAmplifierRun
    {
        public static InstrumentedRun Solve(InstrumentedExperiment e,double maximumStep,CancellationToken cancellation)
        {
            var m=e.Amplifier;
            var p=m.Inputs;
            var f=e.Fixture;
            double negative=f["negativeRail"],positive=f["positiveRail"],cap=f["outputC"],load=f["loadR"];
            if(negative+p["outputHeadroom"]>0||positive-p["outputHeadroom"]<0) throw new ArgumentException("This zero-initial-state amplifier fixture requires rails straddling signal ground.");
            bool feedback=e.Family==InstrumentedFamily.HighSpeedAmplifier;
            double first=0,second=0,output=0,time=0,sourceWork=0,loadHeat=0,stageHeat=0,defect=0;
            double inputR=p["inputOhms"],bias=p["biasAmps"],signalReference=p["signalReference"];
            double reference=feedback?0:(f["referenceV"]/f["referenceR"]+signalReference/p["referenceOhms"])/(1/f["referenceR"]+1/p["referenceOhms"]);
            double plus=0,minus=0,target=0,source=0,firstResidual=0,secondResidual=0,kcl=0,energyResidual=0;
            var channels=new[] {
                Channel("plus","V","Actual loaded noninverting terminal"),
                Channel("minus","V","Actual loaded inverting terminal, including feedback if declared"),
                Channel("reference","V","Actual loaded instrumentation reference terminal, or zero for high-speed law"),
                Channel("differential","V","Actual noninverting minus inverting input"),
                Channel("target","V","Rail-clipped finite gain and common-mode target"),
                Channel("first-state","V","First pole / slew constrained accepted state"),
                Channel("second-state","V","Second physical macro pole, or first state for instrumentation"),
                Channel("output","V","Actual loaded output capacitor voltage"),
                Channel("output-current","A","Actual current-limited output-stage current"),
                Channel("plus-current","A","Actual input bias plus leakage current"),
                Channel("minus-current","A","Actual inverting input bias plus leakage current"),
                Channel("stage-heat","W","Output-stage controlled-source drop times current"),
                Channel("idle-power","W","Rail span times assumed idle current"),
                Channel("capacitor-energy","J","Actual external output capacitor energy"),
                Channel("output-kcl","A","Stage minus load minus feedback minus capacitor current"),
                Channel("plus-kcl","A","Noninverting source minus input current"),
                Channel("minus-kcl","A","Inverting source and feedback minus input current"),
                Channel("first-method-residual","V","Accepted slew-constrained first-pole update identity"),
                Channel("second-method-residual","V","Accepted implicit second-pole update identity"),
                Channel("output-energy-residual","J","Controlled-source work minus stage/load/feedback work, C and method defect")
            };
            var states=new List<InstrumentedSample>();
            double Minus(double v)
            {
                double rs=feedback?f["groundR"]+f["minusSourceR"]:f["minusSourceR"];
                double numerator=f["minusSource"]/rs+signalReference/inputR-bias;
                double denominator=1/rs+1/inputR;
                if(feedback)
                {
                    numerator+=v/f["feedbackR"];
                    denominator+=1/f["feedbackR"];
                }
                return numerator/denominator;
            }
            double Plus(double emf) => (emf/f["plusSourceR"]+signalReference/inputR-bias)/(1/f["plusSourceR"]+1/inputR);
            InstrumentedSample Sample(string mode)
            {
                double current=m.OutputCurrent(second,output),feedbackCurrent=feedback?(output-minus)/f["feedbackR"]:0;
                double plusResidual=(source-plus)/f["plusSourceR"]-m.InputCurrent(plus);
                double minusRs=feedback?f["groundR"]+f["minusSourceR"]:f["minusSourceR"];
                double minusResidual=(f["minusSource"]-minus)/minusRs+feedbackCurrent-m.InputCurrent(minus);
                return new InstrumentedSample(time,mode,("plus",plus),("minus",minus),("reference",reference),("differential",plus-minus),("target",target),("first-state",first),("second-state",second),("output",output),("output-current",current),("plus-current",m.InputCurrent(plus)),("minus-current",m.InputCurrent(minus)),("stage-heat",(second-output)*current),("idle-power",(positive-negative)*p["idleAmps"]),("capacitor-energy",.5*cap*output*output),("output-kcl",kcl),("plus-kcl",plusResidual),("minus-kcl",minusResidual),("first-method-residual",firstResidual),("second-method-residual",secondResidual),("output-energy-residual",energyResidual));
            }
            source=f["plusLow"];
            plus=Plus(source);
            minus=Minus(0);
            target=m.Target(plus,minus,reference,negative,positive);
            states.Add(Sample("initial-zero-internal-states"));
            while(time<f["duration"])
            {
                Budget(states.Count,cancellation);
                double next=e.Next(time,maximumStep),dt=next-time,oldOutput=output,oldFirst=first,oldSecond=second;
                source=e.Pulse(time+dt*.5)?f["plusHigh"]:f["plusLow"];
                plus=Plus(source);
                double PredictedSecond(double candidate)
                {
                    double vminus=Minus(candidate);
                    double desired=m.Target(plus,vminus,reference,negative,positive);
                    return m.NextSecond(oldSecond,m.NextFirst(oldFirst,desired,dt),dt);
                }
                double Residual(double candidate)
                {
                    double internalSource=PredictedSecond(candidate);
                    double feedbackCurrent=feedback?(candidate-Minus(candidate))/f["feedbackR"]:0;
                    return candidate/load+feedbackCurrent+cap*(candidate-oldOutput)/dt-m.OutputCurrent(internalSource,candidate);
                }
                // Validate input support at both bracket ends before accepting a monotonic negative-feedback root.
                // If endpoints are outside input support, use a tighter physically supported bracket instead of extrapolation.
                double lo=negative,hi=positive;
                if(feedback)
                {
                    double rs=f["groundR"]+f["minusSourceR"];
                    double denom=1/rs+1/inputR+1/f["feedbackR"];
                    double intercept=(f["minusSource"]/rs+signalReference/inputR-bias)/denom;
                    double slope=1/f["feedbackR"]/denom;
                    double minInput=Math.Max(negative+p["inputHeadroom"],plus-p["maximumDifferentialV"]);
                    double maxInput=Math.Min(positive-p["inputHeadroom"],plus+p["maximumDifferentialV"]);
                    lo=Math.Max(lo,(minInput-intercept)/slope);
                    hi=Math.Min(hi,(maxInput-intercept)/slope);
                    double roundingMargin=128*2.2204460492503131e-16*Math.Max(1,Math.Max(Math.Abs(lo),Math.Abs(hi)));
                    lo+=roundingMargin;
                    hi-=roundingMargin;
                    if(lo>=hi) throw new InvalidOperationException("No supported high-speed input/output bracket.");
                }
                output=Root(Residual,lo,hi);
                minus=Minus(output);
                target=m.Target(plus,minus,reference,negative,positive);
                first=m.NextFirst(oldFirst,target,dt);
                second=m.NextSecond(oldSecond,first,dt);
                firstResidual=first-m.NextFirst(oldFirst,target,dt);
                secondResidual=second-m.NextSecond(oldSecond,first,dt);
                double current=m.OutputCurrent(second,output),feedbackAmps=feedback?(output-minus)/f["feedbackR"]:0;
                kcl=current-output/load-feedbackAmps-cap*(output-oldOutput)/dt;
                double dissipated=(second-output)*current;
                if(dissipated< -1e-12) throw new InvalidOperationException("Output stage dissipation sign failed.");
                sourceWork+=dt*second*current;
                stageHeat+=dt*dissipated;
                // Feedback terminal work includes energy exported to the input/reference source network.
                loadHeat+=dt*(output*output/load+output*feedbackAmps);
                defect+=.5*cap*Math.Pow(output-oldOutput,2);
                energyResidual=sourceWork-stageHeat-loadHeat-.5*cap*output*output-defect;
                Balance(kcl,Math.Abs(current),"amplifier output KCL");
                Balance(energyResidual,Math.Abs(sourceWork)+stageHeat+Math.Abs(loadHeat),"amplifier controlled-source output");
                string mode=Math.Abs(current)>=p["currentLimit"]*(1-1e-10)?"current-limited":"linear-output-stage";
                if(Math.Abs(first-oldFirst)>=p["slewRate"]*dt*(1-1e-10)) mode+=" / slew-limited";
                if(target==negative+p["outputHeadroom"]||target==positive-p["outputHeadroom"]) mode+=" / target-clipped";
                time=next;
                states.Add(Sample(mode));
            }
            return new InstrumentedRun(e,maximumStep,channels,states,feedback?"Implicit negative-feedback two-pole/slew/current-limited high-speed macro and actual output RC. Finite loaded input impedances are solved inside feedback. No package transmission line, delay, noise, RF S-parameters, stability certificate or manufacturer calibration. Controlled-source output-work identity is NOT a complete rail-current energy model.":"Independent two-input instrumentation macro with external gain resistor, finite CMRR, loaded REF terminal, bandwidth/slew/current limits and actual output RC. Not a renamed op-amp. No three-internal-amplifier saturation diamond, noise or manufacturer calibration. Controlled-source output-work identity is NOT complete rail-current thermodynamics.");
        }
    }
}
