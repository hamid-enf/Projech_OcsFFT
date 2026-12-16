using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchPotentiometerEditTests
    {
        public static void Run()
        {
            Steps();
            InvalidSteps();
            RetainedEdit();
            EndStops();
        }

        private static void Steps()
        {
            SelfTestHost.Check(WorkbenchPotentiometerEdit.Destination(.5,1,false)==.51,
                "shaft key: normal right step is one percent");
            SelfTestHost.Check(WorkbenchPotentiometerEdit.Destination(.5,-1,false)==.49,
                "shaft key: normal left step is one percent");
            SelfTestHost.Check(WorkbenchPotentiometerEdit.Destination(.5,1,true)==.501,
                "shaft key: fine right step is one tenth percent");
            SelfTestHost.Check(WorkbenchPotentiometerEdit.Destination(.5,-1,true)==.499,
                "shaft key: fine left step is one tenth percent");
            foreach(bool fine in new[] {false,true})
            {
                double value=0;
                int count=fine?1000:100;
                for(int i=0;i<count;i++)
                    value=WorkbenchPotentiometerEdit.Destination(value,1,fine);
                SelfTestHost.Check(value==1,"shaft key: repeated increments reach exact top stop");
                for(int i=0;i<count;i++)
                    value=WorkbenchPotentiometerEdit.Destination(value,-1,fine);
                SelfTestHost.Check(value==0,"shaft key: repeated decrements reach exact bottom stop");
            }
        }

        private static void InvalidSteps()
        {
            foreach(double invalid in new[] {double.NaN,double.PositiveInfinity,
                double.NegativeInfinity,-.001,1.001})
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>
                    WorkbenchPotentiometerEdit.Destination(invalid,1,false),
                    "shaft key: invalid source position rejected");
            foreach(int invalid in new[] {int.MinValue,-2,0,2,int.MaxValue})
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>
                    WorkbenchPotentiometerEdit.Destination(.5,invalid,false),
                    "shaft key: direction is not an arbitrary multiplier");
        }

        private static void RetainedEdit()
        {
            var original=PhysicalPersistenceFixture.Project();
            var owner=original.PhysicalParts.Ids.Single(id=>
                original.PhysicalParts.Require(id).Construction().Analog?.Potentiometer!=null);
            string saved=original.ToJson();
            var model=original.PhysicalParts.Require(owner).Construction().Analog.Potentiometer;
            SelfTestHost.Check(WorkbenchPotentiometerEdit.TryPosition(original,owner,out var position)
                &&position==model.Position,"shaft key: retained mechanical position resolved");
            var candidate=WorkbenchPotentiometerEdit.Prepare(original,owner,1);
            var changed=candidate.PhysicalParts.Require(owner).Construction().Analog.Potentiometer;
            SelfTestHost.Check(changed.Position==WorkbenchPotentiometerEdit.Destination(position,1,false),
                "shaft key: private retained candidate carries requested mechanical step");
            SelfTestHost.Check(original.ToJson()==saved,
                "shaft key: preparation does not mutate authoritative project");
            foreach(var rule in PotentiometerModel.Rules.Where(r=>r.Key!="position"))
                SelfTestHost.Check(changed.Value(rule.Key)==model.Value(rule.Key),
                    "shaft key: unrelated material coefficient preserved: "+rule.Key);
            foreach(string pin in original.PhysicalParts.Require(owner).Pins)
                SelfTestHost.Check(original.Graph.NetOf(PinId.Of(owner,pin))==
                    candidate.Graph.NetOf(PinId.Of(owner,pin)),
                    "shaft key: no implicit terminal strap or rewiring: "+pin);
            SelfTestHost.Check(candidate.Placements.TryGet(owner,out var after)
                &&original.Placements.TryGet(owner,out var before)&&after.Equals(before),
                "shaft key: turning shaft does not move package");
            SelfTestHost.Check(LabProject.FromJson(candidate.ToJson()).Ok,
                "shaft key: candidate remains independently reopenable");
        }

        private static void EndStops()
        {
            SelfTestHost.Check(WorkbenchPotentiometerEdit.Destination(1,1,false)==1,
                "shaft key: upper stop clamps without wrap");
            SelfTestHost.Check(WorkbenchPotentiometerEdit.Destination(0,-1,false)==0,
                "shaft key: lower stop clamps without wrap");
            SelfTestHost.Check(WorkbenchPotentiometerEdit.Destination(.9999,1,true)==1,
                "shaft key: partial final upper increment clamps");
            SelfTestHost.Check(WorkbenchPotentiometerEdit.Destination(.0001,-1,true)==0,
                "shaft key: partial final lower increment clamps");
        }
    }
}
