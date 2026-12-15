using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class GeneralIcHybridTests
    {
        public static void Run()
        {
            foreach(var function in Enum.GetValues<GeneralIcFunction>().Where(CircuitLabScope.Includes))
            {
                var model=GeneralIcModel.Educational(function);
                string json=GeneralIcJson.Write(model);
                SelfTestHost.Check(GeneralIcJson.Write(GeneralIcJson.Read(json))==json,"complete general IC function and all independent thermal/electrical/timing inputs roundtrip exactly");
                var construction=GeneralIcRecipes.Construction(function);
                string analog=AssemblyAnalogJson.Write(construction);
                SelfTestHost.Check(AssemblyAnalogJson.Write(AssemblyAnalogJson.Read(analog))==analog,"nested analog format four preserves exact package pins and independent general IC model");
                SelfTestHost.Check(construction.Package.Pins.Select(p=>p.Id).OrderBy(p=>p).SequenceEqual(model.Pins.OrderBy(p=>p)),"actual electrical and physical pin inventories agree without inventing a commercial PN pinout");
                Reject(()=>AssemblyAnalogJson.Read(analog.Replace("\"Version\": 4","\"Version\": 3")));
            }
            if(!CircuitLabScope.AnalogOnly)
            {
            var nand=GeneralIcModel.Educational(GeneralIcFunction.Nand);
            SelfTestHost.Check(nand.Gate(false,false)&&nand.Gate(true,false)&&!nand.Gate(true,true),"independent NAND stable truth contract");
            }
            bool logic=GeneralIcHybrid.Logic(2.5,5,.3,.7,true,out bool gray);
            SelfTestHost.Check(logic&&gray,"gray-band input preserves prior sampled state with explicit ambiguity rather than fabricated analog metastability resolution");
            var timer=GeneralIcModel.Educational(GeneralIcFunction.TimerLatch);
            var timerPins=new Dictionary<string,double> { ["VDD"]=5,["VSS"]=0,["CTRL"]=10.0/3,["TRIG"]=0,["THRESH"]=0,["RESET"]=5,["DISCH"]=0,["OUT"]=0 };
            var memory=new Dictionary<string,double>();
            GeneralIcHybrid.Initialize(timer,"timer",pin=>timerPins[pin],memory);
            GeneralIcHybrid.Commit(timer,"timer",.00001,pin=>timerPins[pin],298.15,memory);
            SelfTestHost.Check(memory[GeneralIcHybrid.Key("timer","latch")]==1&&memory[GeneralIcHybrid.Key("timer","driven")]==0,"actual external trigger requests latch state without prematurely driving delayed output");
            double due=memory[GeneralIcHybrid.Key("timer","due")];
            GeneralIcHybrid.Commit(timer,"timer",due,pin=>timerPins[pin],298.15,memory);
            SelfTestHost.Check(memory[GeneralIcHybrid.Key("timer","driven")]==1,"accepted scheduled event commits the output for the following interval");
            timerPins["THRESH"]=4;
            GeneralIcHybrid.Commit(timer,"timer",.00002,pin=>timerPins[pin],298.15,memory);
            SelfTestHost.Check(memory[GeneralIcHybrid.Key("timer","latch")]==0,"threshold reset dominates simultaneous timer trigger request");
            if(!CircuitLabScope.AnalogOnly)
            {
            var ff=GeneralIcModel.Educational(GeneralIcFunction.DFlipFlop);
            var pins=new Dictionary<string,double> { ["VDD"]=5,["VSS"]=0,["D"]=0,["CLK"]=0,["RESETN"]=5,["SETN"]=5,["Q"]=0,["QN"]=5 };
            memory.Clear();
            GeneralIcHybrid.Initialize(ff,"ff",pin=>pins[pin],memory);
            pins["D"]=4.5;
            GeneralIcHybrid.Commit(ff,"ff",.00001,pin=>pins[pin],298.15,memory);
            pins["CLK"]=4.5;
            GeneralIcHybrid.Commit(ff,"ff",.00002,pin=>pins[pin],298.15,memory);
            SelfTestHost.Check(memory[GeneralIcHybrid.Key("ff","latch")]==1,"DFF captures actual sampled data only on represented active clock edge after setup");
            RejectInvalid(()=> {pins["RESETN"]=0;pins["SETN"]=0;GeneralIcHybrid.Commit(ff,"ff",.00003,pin=>pins[pin],298.15,memory);});
            }
            foreach(var function in new[] {GeneralIcFunction.TimerLatch,GeneralIcFunction.OpenDrainComparator,GeneralIcFunction.Nand,GeneralIcFunction.DFlipFlop,GeneralIcFunction.ShiftRegister8,GeneralIcFunction.BilateralSwitch,GeneralIcFunction.AnalogMux4}.Where(CircuitLabScope.Includes))
            {
                var document=GeneralIcRecipes.Wired(function);
                var run=PhysicalAssemblyRun.Solve(document);
                var history=new GeneralIcHistory(run,"ic");
                SelfTestHost.Check(history.Intervals.Count==run.Samples.Count-1,"every actual general IC receipt belongs to an accepted interval, not initialization");
                SelfTestHost.Check(Math.Abs(history.CombinedClosure)<1e-7&&history.MaximumPinResidual<1e-8,"independent actual pin reconstruction and combined field/thermal/ambient work close: "+function+"; closure_J="+history.CombinedClosure+"; max_pin_A="+history.MaximumPinResidual);
                var support=new GeneralIcSupportAudit(run,"ic");
                SelfTestHost.Check(support.OutsideCount==0,"actual educational IC pin/thermal/step values stay within explicit retained support");
                var part=document.Components.Single(p=>p.Id=="ic");
                var terms=part.PinIds.Where(p=>p!="VSS").Select(p=>new GeneralIcLocalTermination(p,p=="VDD"?1000:null,p=="VDD"?Complex.One:Complex.Zero));
                var local=new GeneralIcFrozenResponse(run,"ic",run.Samples.Count-1,1000,terms,Complex.Zero);
                SelfTestHost.Check(local.MaximumElectricalResidual<1e-8&&local.ThermalResidual<1e-8,"separate local frozen-logic response satisfies its explicitly terminated electrical/thermal system");
                var receipts=AssemblyAnalogReceipts.Reconstruct(run).Where(p=>p.Component=="ic").ToArray();
                SelfTestHost.Check(receipts.Length==history.Intervals.Count,"new IC energy adapter cannot fall through to an unrelated opamp or regulator law");
                if(function==GeneralIcFunction.TimerLatch||function==GeneralIcFunction.OpenDrainComparator) SelfTestHost.Check(new GeneralIcAnalogDecisionReview(run,"ic").MismatchCount==0,"independent actual analog threshold decisions reproduce accepted latch evidence");
            }
        }
        private static void Reject(Action action)
        {
            bool rejected=false;
            try {action();}
            catch(ArgumentException) {rejected=true;}
            SelfTestHost.Check(rejected,"incomplete/version-downgraded IC construction is explicitly refused");
        }
        private static void RejectInvalid(Action action)
        {
            bool rejected=false;
            try {action();}
            catch(InvalidOperationException) {rejected=true;}
            SelfTestHost.Check(rejected,"unsupported simultaneous asynchronous controls are refused rather than assigned a fabricated valid state");
        }
    }
}
