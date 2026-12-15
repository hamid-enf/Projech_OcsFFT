using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalSettingsTimeSupportTests
    {
        public static void Run()
        {
            DefaultConstructor();
            MinimumStep();
            BelowMinimumStep();
            NegativeStep();
            NonfiniteStep();
            DurationEqualsStep();
            DurationBelowStep();
            ZeroDuration();
            NegativeDuration();
            NonfiniteDuration();
            MaximumDuration();
            AboveMaximumDuration();
            ExactIntervalBudget();
            AboveIntervalBudget();
            FractionalIntervalBudget();
            TimingBeforeEnumeration();
            InvalidDurationBeforeEnumeration();
            ValidTimingConsumesOnce();
            UpdateTimingIsFunctional();
            UpdateDurationRefusal();
            UpdateStepRefusal();
            PolicyRetainedAcrossUpdates();
            ExplicitZeroRetainedAcrossUpdates();
            IdentityRetainedAcrossUpdates();
            NoImplicitGround();
            UpdateComposition();
        }
        private static void DefaultConstructor()
        {
            var source=new ProjectPhysicalSettings();
            Check(source.Step==.00001,"default main-project integration step explicit");
            Check(source.Duration==.001,"default main-project duration explicit");
            Check(source.InitialVolts.Count==0,"default constructor contains no implicit initial inventory");
            Check(!source.UseNominalInfrastructure,"default constructor does not silently enable nominal infrastructure");
        }
        private static void MinimumStep()
        {
            var source=new ProjectPhysicalSettings(1e-10,1e-9);
            Check(source.Step==1e-10,"minimum configured physical clock step accepted");
            Check(source.Duration==1e-9,"minimum-step run retains explicit duration");
            Check(source.InitialVolts.Count==0,"minimum-step setup cannot synthesize state");
        }
        private static void BelowMinimumStep()
        {
            Reject(()=>new ProjectPhysicalSettings(1e-11,1e-9),"step below declared physical clock support refused");
            Reject(()=>new ProjectPhysicalSettings(double.Epsilon,1e-9),"subnormal positive step not treated as usable numerical resolution");
            Check(new ProjectPhysicalSettings(1e-10,1e-9).Step==1e-10,"minimum valid step remains usable after refusal");
        }
        private static void NegativeStep()
        {
            Reject(()=>new ProjectPhysicalSettings(-.00001,.001),"negative configured step refused");
            Reject(()=>new ProjectPhysicalSettings(0,.001),"zero configured step refused");
            Reject(()=>new ProjectPhysicalSettings(-double.Epsilon,.001),"negative subnormal configured step refused");
        }
        private static void NonfiniteStep()
        {
            Reject(()=>new ProjectPhysicalSettings(double.NaN,.001),"NaN configured step refused");
            Reject(()=>new ProjectPhysicalSettings(double.PositiveInfinity,.001),"infinite configured step refused");
            Reject(()=>new ProjectPhysicalSettings(double.NegativeInfinity,.001),"negative infinite configured step refused");
        }
        private static void DurationEqualsStep()
        {
            var source=new ProjectPhysicalSettings(.001,.001);
            Check(source.Step==source.Duration,"single nominal interval setup accepted");
            Check(source.Step==.001,"single interval keeps owner step not substituted default");
            source.Validate(Graph());
            Check(source.InitialVolts.Count==0,"timing setup validates without inventing graph nets");
        }
        private static void DurationBelowStep()
        {
            Reject(()=>new ProjectPhysicalSettings(.002,.001),"duration shorter than configured step refused");
            Reject(()=>new ProjectPhysicalSettings(1e-9,1e-10),"short supported-scale duration still must cover step");
            Check(new ProjectPhysicalSettings(.001,.001).Duration==.001,"equal duration remains supported");
        }
        private static void ZeroDuration()
        {
            Reject(()=>new ProjectPhysicalSettings(.00001,0),"zero duration cannot become empty accepted run");
            Reject(()=>new ProjectPhysicalSettings(1e-10,0),"zero duration refused at minimum supported step too");
        }
        private static void NegativeDuration()
        {
            Reject(()=>new ProjectPhysicalSettings(.00001,-.001),"negative configured duration refused");
            Reject(()=>new ProjectPhysicalSettings(.00001,-double.Epsilon),"negative subnormal duration refused");
        }
        private static void NonfiniteDuration()
        {
            Reject(()=>new ProjectPhysicalSettings(.00001,double.NaN),"NaN duration refused");
            Reject(()=>new ProjectPhysicalSettings(.00001,double.PositiveInfinity),"infinite duration refused");
            Reject(()=>new ProjectPhysicalSettings(.00001,double.NegativeInfinity),"negative infinite duration refused");
        }
        private static void MaximumDuration()
        {
            var source=new ProjectPhysicalSettings(.001,10);
            Check(source.Duration==10,"maximum supported duration accepted within interval budget");
            Check(source.Step==.001,"maximum duration does not force hidden integration step");
            Check(source.InitialVolts.Count==0,"maximum duration cannot create implicit state");
        }
        private static void AboveMaximumDuration()
        {
            Reject(()=>new ProjectPhysicalSettings(.001,10.000001),"duration above ten-second support refused");
            Reject(()=>new ProjectPhysicalSettings(1,11),"small interval count does not bypass duration support");
        }
        private static void ExactIntervalBudget()
        {
            var source=new ProjectPhysicalSettings(.00001,.16);
            Check(source.Step==.00001,"exact shared nominal interval budget keeps configured step");
            Check(source.Duration==.16,"exact 16000-interval setup accepted");
            Check(source.InitialVolts.Count==0,"budget acceptance cannot invent state");
        }
        private static void AboveIntervalBudget()
        {
            Reject(()=>new ProjectPhysicalSettings(.00001,.16001),"16001 nominal intervals refused");
            Reject(()=>new ProjectPhysicalSettings(1e-10,.001),"minimum supported step does not bypass shared interval budget");
        }
        private static void FractionalIntervalBudget()
        {
            Reject(()=>new ProjectPhysicalSettings(.00001,.160001),"fractional excess interval still exceeds nominal budget");
            var source=new ProjectPhysicalSettings(.00001,.159999);
            Check(source.Duration==.159999,"last partial interval accepted within rounded-up budget");
            Check(source.Step==.00001,"partial final interval does not rewrite configured nominal step");
        }
        private static void TimingBeforeEnumeration()
        {
            var source=new Producer<System.Collections.Generic.KeyValuePair<string,double>>(i=>Initial("net."+i,i));
            Reject(()=>new ProjectPhysicalSettings(0,.001,source),"invalid timing refused before unbounded initial producer");
            Check(source.Enumerations==0,"invalid timing does not open initial producer");
            Check(source.Reads==0,"invalid timing consumes no initial item");
        }
        private static void InvalidDurationBeforeEnumeration()
        {
            var source=new Producer<System.Collections.Generic.KeyValuePair<string,double>>(i=>Initial("net."+i,i));
            Reject(()=>new ProjectPhysicalSettings(.00001,double.NaN,source),"invalid duration refused before initial enumeration");
            Check(source.Enumerations==0,"invalid duration does not open initial producer");
            Check(source.Reads==0,"invalid duration consumes no initial item");
        }
        private static void ValidTimingConsumesOnce()
        {
            var source=new Producer<System.Collections.Generic.KeyValuePair<string,double>>(i=>Initial("net."+i,i),2);
            var settings=new ProjectPhysicalSettings(.00002,.002,source,true);
            Check(source.Enumerations==1,"valid timing setup materializes initial producer once");
            Check(source.Disposed,"valid timed setup disposes initial producer");
            Check(settings.Initial(new NetId("net.1"))==1,"valid timed setup retains explicit potential");
            Check(settings.UseNominalInfrastructure,"valid timed setup retains explicit policy");
        }
        private static void UpdateTimingIsFunctional()
        {
            var source=Settings(new[] {Initial("node",2)});
            var next=source.WithTiming(.00002,.002);
            Check(source.Step==.00001&&source.Duration==.001,"functional timing update leaves prior clock configuration");
            Check(next.Step==.00002&&next.Duration==.002,"functional timing update returns new clock configuration");
            Check(!ReferenceEquals(source,next),"timing update owns independent settings value");
            Check(next.Initial(new NetId("node"))==2,"timing update retains initial scalar");
        }
        private static void UpdateDurationRefusal()
        {
            var source=Settings(new[] {Initial("node",2)});
            Reject(()=>source.WithTiming(.00001,0),"functional timing update refuses zero duration");
            Check(source.Duration==.001,"refused duration update leaves old duration");
            Check(source.Initial(new NetId("node"))==2,"refused duration update leaves explicit initial");
        }
        private static void UpdateStepRefusal()
        {
            var source=Settings(new[] {Initial("node",2)});
            Reject(()=>source.WithTiming(1e-11,.001),"functional timing update refuses unsupported step");
            Check(source.Step==.00001,"refused step update leaves old step");
            Check(source.InitialVolts.Count==1,"refused step update leaves old inventory");
        }
        private static void PolicyRetainedAcrossUpdates()
        {
            var source=Settings(new[] {Initial("node",2)},true);
            var timed=source.WithTiming(.00002,.002);
            var initialized=timed.WithInitial(new NetId("node"),3);
            Check(timed.UseNominalInfrastructure,"timing update keeps explicit nominal policy");
            Check(initialized.UseNominalInfrastructure,"subsequent state update keeps explicit nominal policy");
            Check(initialized.Step==.00002,"state update does not revert updated step");
            Check(initialized.Duration==.002,"state update does not revert updated duration");
        }
        private static void ExplicitZeroRetainedAcrossUpdates()
        {
            var source=Settings(new[] {Initial("zero",0)});
            var next=source.WithTiming(.00002,.002);
            Check(next.InitialVolts.ContainsKey("zero"),"timing update cannot omit explicit zero record");
            Check(next.Initial(new NetId("zero"))==0,"timing update retains zero potential");
            Check(source.InitialVolts.Count==1,"timing update cannot erase old zero record");
        }
        private static void IdentityRetainedAcrossUpdates()
        {
            var source=Settings(new[] {Initial("Net",1),Initial("net",2)});
            var next=source.WithTiming(.00002,.002);
            Check(next.InitialVolts.Count==2,"timing update retains case-distinct stable identities");
            Check(next.Initial(new NetId("Net"))==1,"timing update keeps upper-case value association");
            Check(next.Initial(new NetId("net"))==2,"timing update keeps lower-case value association");
        }
        private static void NoImplicitGround()
        {
            var graph=Graph("node");
            var source=new ProjectPhysicalSettings(.00001,.001,new[] {Initial("node",2)});
            source.Validate(graph);
            Check(!graph.Net(new NetId("node")).IsGround,"timing setup cannot invent reference designation");
            Check(graph.NetCount==1,"timing setup cannot append implicit reference net");
            Check(source.Initial(new NetId("node"))==2,"nonreference initial not forced to zero");
        }
        private static void UpdateComposition()
        {
            var source=Settings(new[] {Initial("node",1)});
            var first=source.WithTiming(.00002,.002).WithInitial(new NetId("node"),2);
            var second=source.WithInitial(new NetId("node"),2).WithTiming(.00002,.002);
            Check(first.Step==second.Step&&first.Duration==second.Duration,"independent timing/state edits commute for valid supported inputs");
            Check(first.Initial(new NetId("node"))==second.Initial(new NetId("node")),"independent edit order retains same explicit potential");
            Check(source.Initial(new NetId("node"))==1,"composed updates leave original state");
            Check(source.Duration==.001,"composed updates leave original duration");
        }
    }
}
