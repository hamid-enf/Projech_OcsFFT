using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchedPowerStageTests
    {
        public static void Run()
        {
            foreach(var topology in Enum.GetValues<SwitchedPowerTopology>())
            {
                var design=SwitchedPowerStageDesign.Educational(topology);
                string json=SwitchedPowerStageJson.Write(design);
                SelfTestHost.Check(SwitchedPowerStageJson.Write(SwitchedPowerStageJson.Read(json))==json,"complete independently attributed actual stage design roundtrips exactly");
                var clock=new PowerStageClockProgram(design);
                SelfTestHost.Check(!clock.HasSourceOverlap()&&clock.TotalDeadSeconds>0,"source two-phase clock has explicit nonoverlapping windows and positive dead exposure");
                var graph=SwitchedPowerStageRecipes.Create(design);
                SelfTestHost.Check(graph.Components.Single(p=>p.Id=="load").Primitive==AssemblyPrimitive.Resistor,"stage output is loaded by an independent actual resistor, never an output voltage source");
                SelfTestHost.Check(!graph.Components.Any(p=>p.Primitive==AssemblyPrimitive.VoltageDriver&&p.Node("P")=="output"),"no hidden forced output voltage in any converter topology");
                SelfTestHost.Check(graph.Components.Any(p=>p.Primitive==AssemblyPrimitive.Capacitor&&p.Id=="output-capacitor"),"reservoir storage remains an independently wired field component");
                string complete=PhysicalAssemblyJson.Write(graph);
                SelfTestHost.Check(PhysicalAssemblyJson.Write(PhysicalAssemblyJson.Read(complete))==complete,"new signed power-pin construction survives strict full actual graph interchange");
            }
            Rectifier();
            StateAndSupport();
            FeedbackPersistence();
            NetworkReceipts();
        }
        private static void Rectifier()
        {
            var d=SwitchedPowerStageDesign.Educational(SwitchedPowerTopology.Boost);
            var m=SwitchedPowerStageRecipes.Transfer(d,true).GeneralIc;
            double t=m.V("referenceKelvin"),knee=PowerTransferDefinition.Knee(m,t);
            double low=PowerTransferBranches.RectifierCurrent(m,-5,t);
            double high=PowerTransferBranches.RectifierCurrent(m,knee+1,t);
            SelfTestHost.Check(low<0&&Math.Abs(low+5/m.V("offOhms"))<1e-15,"reverse rectifier conduction is only explicitly retained finite leakage");
            SelfTestHost.Check(Math.Abs(high-((knee+1)/m.V("offOhms")+1/m.V("rectifierSlopeOhms")))<1e-12,"forward rectifier current comes from actual terminal voltage above independent knee and slope");
            foreach(double v in new[] {-80.0,-1,0,knee,knee+.1,40})
                SelfTestHost.Check(v*PowerTransferBranches.RectifierCurrent(m,v,t)>=0,"piecewise rectifier dissipates rather than generating branch energy at supported signed bias");
            m.RequirePin("A",-30,5);
            Reject(()=>m.RequirePin("A",101,5));
            Reject(()=>m.RequirePin("UNKNOWN",-1,5));
        }
        private static void StateAndSupport()
        {
            var d=SwitchedPowerStageDesign.Educational(SwitchedPowerTopology.Buck);
            var m=SwitchedPowerStageRecipes.Transfer(d,false).GeneralIc;
            var pins=new Dictionary<string,double> {{"VDD",5},{"VSS",0},{"EN",0},{"P",12},{"N",-4}};
            var memory=new Dictionary<string,double>();
            GeneralIcHybrid.Initialize(m,"switch",p=>pins[p],memory);
            pins["EN"]=4.5;
            GeneralIcHybrid.Commit(m,"switch",1e-5,p=>pins[p],298.15,memory);
            SelfTestHost.Check(memory[GeneralIcHybrid.Key("switch","pending")]==1&&memory[GeneralIcHybrid.Key("switch","driven")]==0,"actual gate requests delayed finite bilateral conduction, not immediate hidden voltage enforcement");
            double due=memory[GeneralIcHybrid.Key("switch","due")];
            GeneralIcHybrid.Commit(m,"switch",due,p=>pins[p],298.15,memory);
            SelfTestHost.Check(memory[GeneralIcHybrid.Key("switch","driven")]==1,"scheduled power path commit belongs to the following actual interval");
            pins["VDD"]=0;
            GeneralIcHybrid.Commit(m,"switch",2e-5,p=>pins[p],298.15,memory);
            SelfTestHost.Check(memory[GeneralIcHybrid.Key("switch","driven")]==0,"loss of actual control supply opens active power switch while explicit leakage remains");
        }
        private static void FeedbackPersistence()
        {
            var control=PowerStageControlDesign.Educational();
            string json=PowerStageControlJson.Write(control);
            SelfTestHost.Check(PowerStageControlJson.Write(PowerStageControlJson.Read(json))==json,"complete control plus independent power-stage assumptions roundtrip without discarding attribution");
            var graph=ControlledBoostStageRecipes.Create(control);
            var pwm=graph.Components.Single(p=>p.Id=="controller");
            SelfTestHost.Check(pwm.Node("RAMP")==graph.Components.Single(p=>p.Id=="feedback-summing").Node("N"),"boost feedback reaches actual external summing resistor and controller terminal");
            SelfTestHost.Check(pwm.Node("CS")==graph.Components.Single(p=>p.Id=="sense-shunt").Node("P"),"current fault senses an actual resistor voltage rather than hidden output current");
            SelfTestHost.Check(graph.Components.Single(p=>p.Id=="main-switch").Node("EN")==pwm.Node("GATE"),"controller finite electrical output actually drives independent power switch EN");
        }
        private static void NetworkReceipts()
        {
            foreach(var topology in Enum.GetValues<SwitchedPowerTopology>())
            {
                var d=SwitchedPowerStageDesign.Educational(topology);
                var run=PhysicalAssemblyRun.Solve(SwitchedPowerStageRecipes.Create(d));
                SelfTestHost.Check(run.IsComplete,"owner-run stage must finish before its full-run result is accepted");
                var ports=PowerStagePorts.RecipeDefaults(run,d.Period);
                var review=new PowerStageReview(run,ports);
                var energy=new PowerStageEnergyLedger(run,ports);
                SelfTestHost.Check(review.MaximumNodeResidual<1e-7&&Math.Abs(energy.CombinedClosure)<1e-6,"actual switched stage closes common-node KCL and independent whole field/thermal/ambient/BE work");
                SelfTestHost.Check(new PowerStageSupportReview(run,ports).OutsideCount==0,"actual signed pins current and linear core remain within retained educational support");
                var switching=new PowerStageSwitchingLedger(run,ports);
                SelfTestHost.Check(switching.MaximumCurrentResidual<1e-8&&switching.MaximumHeatResidual<1e-7,"actual nonlinear rectifier and finite switch currents/heat reconstruct independently");
                SelfTestHost.Check(new PowerStageReservoirReview(run,ports).Reservoirs.All(p=>Math.Abs(p.EnergyClosure)<1e-7),"external flying/output/clamp capacitor and inductor receipts remain independent and close");
                SelfTestHost.Check(new PowerStageSourceReview(run,ports).Sources.All(p=>Math.Abs(p.WorkClosure)<1e-7),"all actual finite drivers retain signed regenerative EMF/terminal/resistor work closure");
                var cycles=new PowerStageCycleReview(review);
                SelfTestHost.Check(cycles.Cycles.Count==(int)d.V("cycles"),"explicit source period boundary markers retain complete accepted cycle windows without interpolation");
                var initial=new PowerStageReservoirSnapshot(run,0);
                SelfTestHost.Check(initial.IsInitialization&&initial.TotalFieldEnergy>=0,"explicit initial electrical fields are reported separately from nonexistent initial work/current receipts");
                if(d.HasNegativeOutput) SelfTestHost.Check(review.Points.Last().OutputVolts<0,"negative conversion emerges from actual charge/magnetic transfer wiring");
                var sources=run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver).ToDictionary(p=>p.Id,p=>p.Id=="input-source"?Complex.One:Complex.Zero);
                var ambient=run.Document.Components.Where(p=>p.Analog?.GeneralIc!=null).ToDictionary(p=>p.Id,p=>Complex.Zero);
                var local=new PowerStageFrozenResponse(run,run.Samples.Count-1,1000,sources,ambient,true);
                SelfTestHost.Check(local.MaximumKclResidual<1e-7&&local.MaximumThermalResidual<1e-7&&local.MaximumWindingResidual<1e-7,"separate whole frozen-stage local system closes electrical thermal and mutual-winding equations");
            }
            var control=PowerStageControlDesign.Educational();
            var feedbackRun=PhysicalAssemblyRun.Solve(ControlledBoostStageRecipes.Create(control));
            SelfTestHost.Check(feedbackRun.IsComplete,"owner-run actual feedback experiment must complete");
            var feedback=new PowerStageFeedbackReview(feedbackRun);
            SelfTestHost.Check(feedback.FaultMismatchCount==0&&feedback.MaximumSummingResidual<1e-7&&feedback.MaximumSenseResidual<1e-7,"independent actual ramp feedback and shunt fault reconstruction agree with accepted circuit evidence");
        }
        private static void Reject(Action action)
        {
            bool rejected=false;
            try {action();}
            catch(ArgumentException) {rejected=true;}
            SelfTestHost.Check(rejected,"unsupported actual signed/control pin envelope is refused instead of inventing isolation or clamps");
        }
    }
}
