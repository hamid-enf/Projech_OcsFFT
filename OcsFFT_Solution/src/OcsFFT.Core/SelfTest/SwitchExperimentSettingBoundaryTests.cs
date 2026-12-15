using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Solver;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchExperimentSettingBoundaryTests
    {
        public static void Run()
        {
            Exact();
            Voltage();
            SourceResistance();
            LoadResistance();
            Storage();
            Bleeder();
            Ambient();
            Step();
            Duration();
            IntervalBudget();
            UnknownEnums();
            Nonfinite();
            PortableLoad();
            PortableMethod();
            PortableSource();
            PortableStorage();
            PortableClock();
            MissingSetting();
            UnknownSetting();
            WrongShape();
            ImmutableSettings();
        }
        private static SwitchExperimentSettings Make(double voltage=5,double source=1,double load=100,double storage=.000001,double bleeder=100000,double ambient=25,double step=.0001,double duration=.5)
        {
            return new SwitchExperimentSettings(SwitchExperimentLoad.ResistorCapacitor,voltage,source,load,storage,bleeder,ambient,step,duration,IntegrationMethod.BackwardEuler);
        }
        private static void Exact()
        {
            var p=Make();
            Check(p.SupplyVolts==5&&p.SourceResistance==1,"explicit source setup retained");
            Check(p.LoadResistance==100&&p.StorageValue==.000001,"explicit load/storage setup retained");
            Check(p.StepSeconds==.0001&&p.DurationSeconds==.5,"explicit simulation clock retained without running");
        }
        private static void Voltage()
        {
            Reject(()=>Make(voltage:-1000.1),"source voltage below support refused");
            Reject(()=>Make(voltage:1000.1),"source voltage above support refused");
            Check(Make(voltage:-1000).SupplyVolts== -1000,"negative source endpoint retained");
            Check(Make(voltage:0).SupplyVolts==0,"explicit zero source retained");
        }
        private static void SourceResistance()
        {
            Reject(()=>Make(source:0),"ideal zero source resistance not inferred");
            Reject(()=>Make(source:1000001),"source resistance above support refused");
            Check(Make(source:.0001).SourceResistance==.0001,"minimum finite source resistance accepted");
        }
        private static void LoadResistance()
        {
            Reject(()=>Make(load:0),"ideal short load not inferred");
            Reject(()=>Make(load:1e9+1),"load resistance above support refused");
            Check(Make(load:1e9).LoadResistance==1e9,"maximum finite load resistance accepted");
        }
        private static void Storage()
        {
            Reject(()=>Make(storage:0),"zero storage cannot silently remove RC/RL state");
            Reject(()=>Make(storage:1000.1),"storage above supported coefficient refused");
            Check(Make(storage:1e-12).StorageValue==1e-12,"minimum explicit storage retained");
        }
        private static void Bleeder()
        {
            Reject(()=>Make(bleeder:0),"zero storage bleeder resistance refused");
            Reject(()=>Make(bleeder:1e12+1),"storage bleeder above support refused");
            Check(Make(bleeder:1e12).BleederResistance==1e12,"maximum finite storage leakage retained");
        }
        private static void Ambient()
        {
            Reject(()=>Make(ambient:-200.1),"global experiment ambient below support refused");
            Reject(()=>Make(ambient:1000.1),"global experiment ambient above support refused");
            Check(Make(ambient:-200).AmbientCelsius== -200,"experiment ambient lower boundary explicit");
        }
        private static void Step()
        {
            Reject(()=>Make(step:0),"zero integration step refused");
            Reject(()=>Make(step:1e-10),"step below switch experiment support refused");
            Check(Make(step:1e-9,duration:1e-8).StepSeconds==1e-9,"minimum supported step accepted within interval budget");
        }
        private static void Duration()
        {
            Reject(()=>Make(duration:0),"zero experiment duration refused");
            Reject(()=>Make(duration:60.1),"duration beyond support refused");
            Check(Make(step:.01,duration:60).DurationSeconds==60,"maximum supported duration accepted within budget");
        }
        private static void IntervalBudget()
        {
            Check(Make(step:.001,duration:18).DurationSeconds==18,"exact eighteen-thousand nominal interval budget accepted");
            Reject(()=>Make(step:.001,duration:18.001),"first excess nominal interval refused");
            Reject(()=>Make(step:1e-9,duration:.5),"minimum step does not bypass nominal work budget");
        }
        private static void UnknownEnums()
        {
            Reject(()=>new SwitchExperimentSettings((SwitchExperimentLoad)999,5,1,100,.000001,100000,25,.0001,.5,IntegrationMethod.BackwardEuler),"unknown load network refused");
            Reject(()=>new SwitchExperimentSettings(SwitchExperimentLoad.ResistorCapacitor,5,1,100,.000001,100000,25,.0001,.5,(IntegrationMethod)999),"unknown integration method refused");
        }
        private static void Nonfinite()
        {
            Reject(()=>Make(voltage:double.NaN),"NaN source refused");
            Reject(()=>Make(storage:double.PositiveInfinity),"infinite storage refused");
            Reject(()=>Make(duration:double.NaN),"NaN duration refused");
            Reject(()=>Make(step:double.PositiveInfinity),"infinite step refused");
        }
        private static void PortableLoad()
        {
            var root=Record();
            root["experiment"].AsObject()["load"]="0";
            Refuse(root,"numeric load enum refused");
        }
        private static void PortableMethod()
        {
            var root=Record();
            root["experiment"].AsObject()["method"]="backwardeuler";
            Refuse(root,"method names exact case-sensitive contract");
        }
        private static void PortableSource()
        {
            var root=Record();
            root["experiment"].AsObject()["sourceResistance"]=0;
            Refuse(root,"portable ideal source resistance refused");
        }
        private static void PortableStorage()
        {
            var root=Record();
            root["experiment"].AsObject()["storageValue"]=0;
            Refuse(root,"portable zero storage cannot erase retained state");
        }
        private static void PortableClock()
        {
            var root=Record();
            root["experiment"].AsObject()["stepSeconds"]=0;
            Refuse(root,"portable zero step refused");
        }
        private static void MissingSetting()
        {
            var root=Record();
            Check(root["experiment"].AsObject().Remove("bleederResistance"),"fixture removes actual leakage setting");
            Refuse(root,"missing leakage setting cannot infer ideal open");
        }
        private static void UnknownSetting()
        {
            var root=Record();
            root["experiment"].AsObject()["adaptivePhysics"]=true;
            Refuse(root,"unknown experiment physics field refused");
        }
        private static void WrongShape()
        {
            var root=Record();
            root["experiment"].AsObject()["ambientCelsius"]="25";
            Refuse(root,"quoted imposed ambient cannot be silently coerced");
        }
        private static void ImmutableSettings()
        {
            var p=Document();
            double before=p.Settings.SupplyVolts;
            var root=Record(p);
            root["experiment"].AsObject()["supplyVolts"]=6;
            var loaded=SwitchExperimentDocument.FromJson(root.ToJsonString());
            Check(p.Settings.SupplyVolts==before,"mutable serialized settings cannot alter source document");
            Check(loaded.Settings.SupplyVolts==6,"explicit changed setup adopted only by loaded document");
        }
    }
}
