using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class CoupledFixtureSnapshotBoundaryTests
    {
        public static void Run()
        {
            Exact();
            EveryFamily();
            OnePass();
            Oversized();
            Infinite();
            Throwing();
            Null();
            NullRow();
            Missing();
            Duplicate();
            Unknown();
            WrongUnit();
            Interval();
            Frequency();
            Unsupported();
            ClosedSupport();
            LowerSupport();
            UpperSupport();
            UnboundedSupport();
            InputIsolation();
            ExportIsolation();
            OrderIndependent();
            EvidencePreserved();
            PackageIndependent();
        }
        private static void Exact()
        {
            var p=Experiment();
            var next=Rebuild(p);
            Check(next.FixtureInputs.Count()==CoupledFamilyExperiment.FixtureRules(p.Family).Count,"complete relay fixture retained");
            Check(next.StepSeconds==p.StepSeconds,"relay fixture configured step retained");
            Check(next.DurationSeconds==p.DurationSeconds,"relay fixture configured duration retained");
        }
        private static void EveryFamily()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Experiment(family);
                var next=Rebuild(p);
                Check(next.Family==family,"all existing coupled families retain independent fixture construction");
                Check(next.FixtureInputs.Count()==p.FixtureInputs.Count(),"all family fixture inventories complete");
                Check(next.Package.Family==family,"fixture reconstruction cannot relabel physical family");
            }
        }
        private static void OnePass()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i],values.Length);
            var next=Rebuild(p,fixture:source);
            Check(next.FixtureInputs.Count()==values.Length,"one-pass coupled fixture accepted");
            Check(source.Enumerations==1,"coupled fixture source consumed once");
            Check(source.Reads==values.Length,"coupled fixture reads exact inventory");
            Check(source.Disposed,"successful coupled fixture producer disposed");
        }
        private static void Oversized()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i%values.Length],100);
            Reject(()=>Rebuild(p,fixture:source),"oversized coupled fixture bounded before full materialization");
            Check(source.Reads==values.Length+1,"coupled fixture stops at first excess");
            Check(source.Disposed,"oversized coupled fixture producer disposed");
        }
        private static void Infinite()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Experiment(family);
                var values=p.FixtureInputs.ToArray();
                var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i%values.Length]);
                Reject(()=>Rebuild(p,fixture:source),"all existing family infinite fixture producers bounded");
                Check(source.Reads==values.Length+1,"each fixture uses its own exact rule budget");
                Check(source.Disposed,"each refused fixture producer disposed");
            }
        }
        private static void Throwing()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i],values.Length) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Rebuild(p,fixture:source),"coupled fixture producer failure refuses partial setup");
            Check(source.Reads==2,"coupled fixture producer stops at exact failure");
            Check(source.Disposed,"failed coupled fixture producer disposed");
        }
        private static void Null()
        {
            var p=Experiment();
            Reject(()=>new CoupledFamilyExperiment(p.Id,p.Family,p.ModelInputs,null,p.Package),"null coupled fixture source refused");
            Check(p.FixtureInputs.Any(),"null fixture refusal cannot erase source setup");
        }
        private static void NullRow()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            values[0]=null;
            Reject(()=>Rebuild(p,fixture:values),"null coupled fixture coefficient refused");
        }
        private static void Missing()
        {
            var p=Experiment();
            Reject(()=>Rebuild(p,fixture:p.FixtureInputs.Skip(1)),"missing coupled fixture coefficient refused");
            Check(p.StepSeconds>0,"missing setup refusal cannot alter source timing");
        }
        private static void Duplicate()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            values[1]=values[0];
            Reject(()=>Rebuild(p,fixture:values),"duplicate fixture key cannot hide missing independent source input");
        }
        private static void Unknown()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            values[0]=ParameterSpec.Exact("invented",values[0].Unit,values[0].Typ,Evidence);
            Reject(()=>Rebuild(p,fixture:values),"unknown fixture key cannot substitute actual required coefficient");
        }
        private static void WrongUnit()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            values[0]=ParameterSpec.Exact(values[0].Name,"invented",values[0].Typ,Evidence);
            Reject(()=>Rebuild(p,fixture:values),"fixture unit contract retained without guessed conversion");
        }
        private static void Interval()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            var old=values[0];
            values[0]=new ParameterSpec(old.Name,old.Unit,old.Typ-1,old.Typ,old.Typ+1,Evidence);
            Reject(()=>Rebuild(p,fixture:values),"fixture exact setup cannot silently select uncertain nominal");
        }
        private static void Frequency()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            values[0].ValidWithinFrequency(1,1000);
            Reject(()=>Rebuild(p,fixture:values),"fixture scalar setup cannot silently omit frequency dependence");
        }
        private static void Unsupported()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            values[0]=Support(values[0],values[0].Typ+1,values[0].Typ+2);
            Reject(()=>Rebuild(p,fixture:values),"fixture scalar must lie inside retained support");
        }
        private static void ClosedSupport()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            double low=values[0].Typ-1,high=values[0].Typ+1;
            values[0]=Support(values[0],low,high);
            var next=Rebuild(p,fixture:values);
            CheckSupport(next.FixtureInputs.First(),low,high,"coupled fixture closed support");
            Check(next.FixtureInputs.First().Typ==values[0].Typ,"support labels cannot change source coefficient");
        }
        private static void LowerSupport()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            double low=values[0].Typ-1;
            values[0]=Support(values[0],low,null);
            CheckSupport(Rebuild(p,fixture:values).FixtureInputs.First(),low,null,"coupled fixture lower-only annotation");
        }
        private static void UpperSupport()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            double high=values[0].Typ+1;
            values[0]=Support(values[0],null,high);
            CheckSupport(Rebuild(p,fixture:values).FixtureInputs.First(),null,high,"coupled fixture upper-only annotation");
        }
        private static void UnboundedSupport()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            values[0]=Support(values[0]);
            CheckSupport(Rebuild(p,fixture:values).FixtureInputs.First(),null,null,"coupled fixture explicit unbounded annotation");
        }
        private static void InputIsolation()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            values[0]=Support(values[0]);
            var next=Rebuild(p,fixture:values);
            values[0].Validity=null;
            CheckSupport(next.FixtureInputs.First(),null,null,"coupled fixture input support ownership");
            Check(p.FixtureInputs.First().Validity==null,"new support cannot attach to earlier fixture");
        }
        private static void ExportIsolation()
        {
            var p=Experiment();
            var first=p.FixtureInputs.First();
            first.Validity=new ValidityRange("other","other",null,null);
            first.ValidWithinFrequency(1,1000);
            Check(p.FixtureInputs.First().Validity==null,"exported fixture support independently owned");
            Check(p.FixtureInputs.First().FrequencyValidity==null,"exported fixture frequency annotation independently owned");
            Check(!ReferenceEquals(first,p.FixtureInputs.First()),"fixture reads return independent scalar metadata containers");
        }
        private static void OrderIndependent()
        {
            var p=Experiment();
            var next=Rebuild(p,fixture:p.FixtureInputs.Reverse());
            Check(next.FixtureInputs.Select(x=>x.Name).SequenceEqual(p.FixtureInputs.Select(x=>x.Name)),"fixture export canonical despite reverse caller order");
            Check(next.StepSeconds==p.StepSeconds,"fixture reorder cannot exchange timing/source coefficients");
        }
        private static void EvidencePreserved()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            var old=values[0];
            var evidence=new Provenance(SourceKind.UserDefined,"fixture source","page",3,"revision");
            values[0]=ParameterSpec.Exact(old.Name,old.Unit,old.Typ,evidence);
            var next=Rebuild(p,fixture:values).FixtureInputs.First();
            Check(ReferenceEquals(next.Provenance,evidence),"fixture immutable attribution retained exactly");
            Check(next.Provenance.UncertaintyPct==3,"fixture evidence uncertainty independent of exact setup value");
        }
        private static void PackageIndependent()
        {
            var p=Experiment();
            var next=Rebuild(p);
            Check(ReferenceEquals(next.Package,p.Package),"fixture reconstruction can share immutable independently retained package");
            Check(next.Package.Pins.Count==5,"fixture source inventory cannot redefine relay physical terminal count");
            Check(next.Package.Provenance.Reference==p.Package.Provenance.Reference,"fixture source reconstruction cannot relabel physical evidence");
        }
    }
}
