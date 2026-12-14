using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyInstrumentationStageStamp
    {
        public static void Apply(AssemblyEvaluation evaluation,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var model=part.Analog?.Instrumentation??throw new ArgumentException("Actual independent three-stage instrumentation construction required.");
            double V(string pin) => evaluation.Pin(part,pin);
            double O(string key) => layout.State(interval.Previous,part,key);
            double S(string key) => evaluation.State(part,key);
            void Observe(string key,string unit,double value) => evaluation.Observe(part,key,unit,value);
            double positive=V("V+"),negative=V("V-"),span=positive-negative;
            double plus=V("IN+"),minus=V("IN-"),rg1=V("RG1"),rg2=V("RG2"),reference=V("REF"),output=V("OUT");
            double frontPlus=negative+S(ThreeStageInstrumentationModel.PlusOutput);
            double frontMinus=negative+S(ThreeStageInstrumentationModel.MinusOutput);
            double commandPlus=S(ThreeStageInstrumentationModel.PlusCommand);
            double commandMinus=S(ThreeStageInstrumentationModel.MinusCommand);
            double commandOutput=S(ThreeStageInstrumentationModel.OutputCommand);
            if(evaluation.Strict)
            {
                model.RequireSignalInputs(plus,minus,positive,negative);
                model.RequireGainPins(rg1,rg2,positive,negative);
                model.RequireOutput(frontPlus,positive,negative);
                model.RequireOutput(frontMinus,positive,negative);
                model.RequireOutput(output,positive,negative);
                InstrumentedInputs.Range(reference,negative,positive,"Actual instrumentation REF domain");
                foreach(double command in new[] {commandPlus,commandMinus,commandOutput})
                    InstrumentedInputs.Range(command,model.Value("outputHeadroom")-1e-8,span-model.Value("outputHeadroom")+1e-8,"Retained instrumentation command source support; rail-collapse recovery is not modeled");
            }
            double error=model.InputError(plus,minus,positive,negative);
            double targetPlus=model.FrontTarget(plus,rg1,error*.5,positive,negative);
            double targetMinus=model.FrontTarget(minus,rg2,-error*.5,positive,negative);
            double targetOutput=model.DifferenceTarget(frontPlus,frontMinus,reference,positive,negative);
            double ratePlus=model.Rate(commandPlus,targetPlus,true);
            double rateMinus=model.Rate(commandMinus,targetMinus,true);
            double rateOutput=model.Rate(commandOutput,targetOutput,false);
            evaluation.Equation(part,ThreeStageInstrumentationModel.PlusCommand,commandPlus-O(ThreeStageInstrumentationModel.PlusCommand)-interval.Step*ratePlus);
            evaluation.Equation(part,ThreeStageInstrumentationModel.MinusCommand,commandMinus-O(ThreeStageInstrumentationModel.MinusCommand)-interval.Step*rateMinus);
            evaluation.Equation(part,ThreeStageInstrumentationModel.OutputCommand,commandOutput-O(ThreeStageInstrumentationModel.OutputCommand)-interval.Step*rateOutput);
            var stagePlus=model.Stage(commandPlus,frontPlus,positive,negative,true);
            var stageMinus=model.Stage(commandMinus,frontMinus,positive,negative,true);
            var stageOutput=model.Stage(commandOutput,output,positive,negative,false);
            double feedback=model.Value("feedbackOhms");
            double feedbackPlus=(frontPlus-rg1)/feedback;
            double feedbackMinus=(frontMinus-rg2)/feedback;
            evaluation.Equation(part,ThreeStageInstrumentationModel.PlusOutput,stagePlus.DeliveredAmps-feedbackPlus);
            evaluation.Equation(part,ThreeStageInstrumentationModel.MinusOutput,stageMinus.DeliveredAmps-feedbackMinus);
            evaluation.Current(part,"RG1",-feedbackPlus);
            evaluation.Current(part,"RG2",-feedbackMinus);
            evaluation.Current(part,"OUT",-stageOutput.DeliveredAmps);
            evaluation.Current(part,"V+",Math.Max(feedbackPlus,0)+Math.Max(feedbackMinus,0)+stageOutput.FromPositiveRail);
            evaluation.Current(part,"V-",Math.Min(feedbackPlus,0)+Math.Min(feedbackMinus,0)+stageOutput.FromNegativeRail);
            double resistorHeat=feedback*(feedbackPlus*feedbackPlus+feedbackMinus*feedbackMinus);
            double Resistor(string a,string b,double ohms,string key)
            {
                double voltage=V(a)-V(b);
                double current=voltage/ohms;
                evaluation.Pair(part,a,b,current);
                Observe(key+".current","A",current);
                Observe(key+".power","W",voltage*current);
                return voltage*current;
            }
            resistorHeat+=Resistor("IN+","IN-",model.Value("inputDifferentialOhms"),"input-differential");
            double commonOhms=2*model.Value("inputCommonOhms");
            resistorHeat+=Resistor("IN+","V+",commonOhms,"input-plus-positive");
            resistorHeat+=Resistor("IN+","V-",commonOhms,"input-plus-negative");
            resistorHeat+=Resistor("IN-","V+",commonOhms,"input-minus-positive");
            resistorHeat+=Resistor("IN-","V-",commonOhms,"input-minus-negative");
            resistorHeat+=Resistor("REF","V-",model.Value("referenceOhms"),"reference-load");
            double bias=model.Value("inputBiasAmps");
            evaluation.Pair(part,"IN+","V-",bias);
            evaluation.Pair(part,"IN-","V-",bias);
            evaluation.Pair(part,"V+","V-",model.Value("idleAmps"));
            double stored=0,priorStored=0,defect=0,capacitivePower=0;
            void Capacitor(string a,string b,string coefficient,string key)
            {
                double capacitance=model.Value(coefficient);
                double voltage=V(a)-V(b);
                double previous=layout.Pin(interval.Previous,part,a)-layout.Pin(interval.Previous,part,b);
                double change=voltage-previous;
                double current=capacitance*change/interval.Step;
                evaluation.Pair(part,a,b,current);
                double energy=.5*capacitance*voltage*voltage;
                double before=.5*capacitance*previous*previous;
                double numerical=.5*capacitance*change*change;
                stored+=energy;
                priorStored+=before;
                defect+=numerical;
                capacitivePower+=voltage*current;
                Observe(key+".charge","C",capacitance*voltage);
                Observe(key+".current","A",current);
                Observe(key+".stored","J",energy);
                Observe(key+".defect","J",numerical);
            }
            Capacitor("IN+","V-","inputCapacitance","input-plus-cap");
            Capacitor("IN-","V-","inputCapacitance","input-minus-cap");
            Capacitor("IN+","IN-","differentialCapacitance","input-differential-cap");
            Capacitor("RG1","V-","gainPinCapacitance","gain-plus-cap");
            Capacitor("RG2","V-","gainPinCapacitance","gain-minus-cap");
            Capacitor("OUT","V-","outputCapacitance","output-cap");
            void Stage(string name,InstrumentationStagePoint point,double target,double rate)
            {
                Observe(name+".internal-source","V",point.Source);
                Observe(name+".output","V",point.Terminal);
                Observe(name+".delivered","A",point.DeliveredAmps);
                Observe(name+".from-positive","A",point.FromPositiveRail);
                Observe(name+".from-negative","A",point.FromNegativeRail);
                Observe(name+".dissipation","W",point.DissipationWatts);
                Observe(name+".compliance","1",point.InCurrentCompliance?1:0);
                Observe(name+".target-relative-negative","V",target);
                Observe(name+".command-rate","V/s",rate);
            }
            Stage("front-plus",stagePlus,targetPlus,ratePlus);
            Stage("front-minus",stageMinus,targetMinus,rateMinus);
            Stage("difference",stageOutput,targetOutput,rateOutput);
            Observe("input-error","V",error);
            Observe("plus-virtual-error","V",plus-rg1+error*.5);
            Observe("minus-virtual-error","V",minus-rg2-error*.5);
            Observe("feedback-plus-current","A",feedbackPlus);
            Observe("feedback-minus-current","A",feedbackMinus);
            Observe("feedback-power","W",feedback*(feedbackPlus*feedbackPlus+feedbackMinus*feedbackMinus));
            Observe("passive-resistor-heat","W",resistorHeat);
            Observe("input-bias-work-rate","W",bias*(plus+minus-2*negative));
            Observe("idle-power","W",span*model.Value("idleAmps"));
            double frontHeat=(positive-frontPlus)*Math.Max(feedbackPlus,0)+(negative-frontPlus)*Math.Min(feedbackPlus,0)
                +(positive-frontMinus)*Math.Max(feedbackMinus,0)+(negative-frontMinus)*Math.Min(feedbackMinus,0);
            Observe("stage-dissipation","W",frontHeat+stageOutput.DissipationWatts);
            Observe("front-plus.balance-residual","A",stagePlus.DeliveredAmps-feedbackPlus);
            Observe("front-minus.balance-residual","A",stageMinus.DeliveredAmps-feedbackMinus);
            Observe("terminal-capacitor-stored","J",stored);
            Observe("terminal-capacitor-previous","J",priorStored);
            Observe("terminal-capacitor-defect","J",defect);
            Observe("terminal-capacitor-power","W",capacitivePower);
            Observe("actual-input-differential","V",plus-minus);
            Observe("actual-gain-port-differential","V",rg1-rg2);
            Observe("actual-front-differential","V",frontPlus-frontMinus);
            Observe("actual-output-relative-reference","V",output-reference);
            Observe("supply-span","V",span);
            Observe("command-is-not-physical-capacitor","1",1);
        }
    }
}
