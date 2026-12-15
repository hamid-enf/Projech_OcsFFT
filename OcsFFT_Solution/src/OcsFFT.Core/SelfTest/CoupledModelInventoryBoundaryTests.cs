using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class CoupledModelInventoryBoundaryTests
    {
        public static void Run()
        {
            Exact();
            OnePass();
            Infinite();
            Oversized();
            Throwing();
            Missing();
            Extra();
            Duplicate();
            NullRow();
            UnknownKey();
            WrongUnit();
            Uncertain();
            Frequency();
            Unsupported();
            ForeignSupport();
            LowerSupport();
            UpperSupport();
            OpenSupport();
            InputIsolation();
            ExportIsolation();
            Reorder();
            EvidenceRetention();
            FamilyBoundary();
            NullProducer();
        }
        private static void Exact()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Experiment(family);
                var next=Rebuild(p);
                Check(next.ModelInputs.Count()==p.ModelInputs.Count(),"all existing coupled model inventories retained");
                Check(next.ModelInputs.Select(x=>x.Name).SequenceEqual(p.ModelInputs.Select(x=>x.Name)),"coupled model canonical keys retained");
                Check(next.ModelInputs.All(x=>x.IsExact),"coupled scalar laws remain exact");
            }
        }
        private static void OnePass()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Experiment(family);
                var values=p.ModelInputs.ToArray();
                var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i],values.Length);
                var next=Rebuild(p,model:source);
                Check(next.ModelInputs.Count()==values.Length,"one-pass model inventory accepted for each existing family");
                Check(source.Enumerations==1,"coupled model source read once");
                Check(source.Reads==values.Length,"coupled model exact reads");
                Check(source.Disposed,"coupled model source disposed");
            }
        }
        private static void Infinite()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Experiment(family);
                var values=p.ModelInputs.ToArray();
                var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i%values.Length]);
                Reject(()=>Rebuild(p,model:source),"infinite model producer bounded for every coupled family");
                Check(source.Reads==values.Length+1,"coupled model source stops at family coefficient budget plus one");
                Check(source.Disposed,"infinite coupled model source disposed");
            }
        }
        private static void Oversized()
        {
            var p=Experiment(CoupledDeviceFamily.Fuse);
            var values=p.ModelInputs.ToArray();
            var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i%values.Length],100);
            Reject(()=>Rebuild(p,model:source),"fuse oversized model bounded before all 100 items");
            Check(source.Reads==values.Length+1,"fuse stops at first excess coefficient");
            Check(source.Disposed,"fuse oversized producer disposed");
        }
        private static void Throwing()
        {
            var p=Experiment(CoupledDeviceFamily.PhototransistorOptocoupler);
            var values=p.ModelInputs.ToArray();
            var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i],values.Length) {ThrowAt=2};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Rebuild(p,model:source),"optocoupler coefficient producer failure propagates");
            Check(source.Reads==3,"optocoupler producer stops at exact failure");
            Check(source.Disposed,"failed optocoupler producer disposed");
        }
        private static void Missing()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Experiment(family);
                Reject(()=>Rebuild(p,model:p.ModelInputs.Skip(1)),"each family missing required model key refused");
                Check(p.ModelInputs.Any(),"missing-copy refusal cannot erase source coefficients");
            }
        }
        private static void Extra()
        {
            var p=Experiment(CoupledDeviceFamily.Triac);
            Reject(()=>Rebuild(p,model:p.ModelInputs.Concat(p.ModelInputs.Take(1))),"TRIAC extra coefficient not silently dropped");
            Check(p.Family==CoupledDeviceFamily.Triac,"extra refusal cannot change power-switching family");
        }
        private static void Duplicate()
        {
            var p=Experiment(CoupledDeviceFamily.Scr);
            var values=p.ModelInputs.ToArray();
            values[1]=values[0];
            Reject(()=>Rebuild(p,model:values),"SCR duplicate key cannot hide missing coefficient");
        }
        private static void NullRow()
        {
            var p=Experiment(CoupledDeviceFamily.Diac);
            var values=p.ModelInputs.ToArray();
            values[0]=null;
            Reject(()=>Rebuild(p,model:values),"DIAC null model coefficient refused");
        }
        private static void UnknownKey()
        {
            var p=Experiment(CoupledDeviceFamily.Fuse);
            var values=p.ModelInputs.ToArray();
            var old=values[0];
            values[0]=ParameterSpec.Exact("invented",old.Unit,old.Typ,Evidence);
            Reject(()=>Rebuild(p,model:values),"fuse unknown key cannot substitute cold-link coefficient");
        }
        private static void WrongUnit()
        {
            var p=Experiment(CoupledDeviceFamily.PhototransistorOptocoupler);
            var values=p.ModelInputs.ToArray();
            var old=values[0];
            values[0]=ParameterSpec.Exact(old.Name,"invented",old.Typ,Evidence);
            Reject(()=>Rebuild(p,model:values),"optocoupler dimensional contract retained without guessed conversion");
        }
        private static void Uncertain()
        {
            var p=Experiment(CoupledDeviceFamily.Fuse);
            var values=p.ModelInputs.ToArray();
            var old=values[0];
            values[0]=new ParameterSpec(old.Name,old.Unit,old.Typ*.9,old.Typ,old.Typ*1.1,Evidence);
            Reject(()=>Rebuild(p,model:values),"fuse scalar law cannot silently use nominal uncertain coefficient");
        }
        private static void Frequency()
        {
            var p=Experiment(CoupledDeviceFamily.Scr);
            var values=p.ModelInputs.ToArray();
            values[0].ValidWithinFrequency(1,1000);
            Reject(()=>Rebuild(p,model:values),"SCR scalar law refuses frequency-dependent coefficients");
        }
        private static void Unsupported()
        {
            var p=Experiment(CoupledDeviceFamily.Triac);
            var values=p.ModelInputs.ToArray();
            double x=values[0].Typ;
            values[0]=Support(values[0],x+1,x+2);
            Reject(()=>Rebuild(p,model:values),"TRIAC scalar must lie inside retained support");
        }
        private static void ForeignSupport()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Experiment(family);
                var values=p.ModelInputs.ToArray();
                double x=values[0].Typ;
                values[0]=Support(values[0],x,x);
                CheckSupport(Rebuild(p,model:values).ModelInputs.First(),x,x,"coupled singleton foreign-axis support retained");
            }
        }
        private static void LowerSupport()
        {
            var p=Experiment(CoupledDeviceFamily.Fuse);
            var values=p.ModelInputs.ToArray();
            double low=values[0].Typ;
            values[0]=Support(values[0],low,null);
            CheckSupport(Rebuild(p,model:values).ModelInputs.First(),low,null,"fuse lower-only support retained");
        }
        private static void UpperSupport()
        {
            var p=Experiment(CoupledDeviceFamily.PhototransistorOptocoupler);
            var values=p.ModelInputs.ToArray();
            double high=values[0].Typ;
            values[0]=Support(values[0],null,high);
            CheckSupport(Rebuild(p,model:values).ModelInputs.First(),null,high,"optocoupler upper-only support retained");
        }
        private static void OpenSupport()
        {
            foreach(var family in new[] {CoupledDeviceFamily.Scr,CoupledDeviceFamily.Triac,CoupledDeviceFamily.Diac})
            {
                var p=Experiment(family);
                var values=p.ModelInputs.ToArray();
                values[0]=Support(values[0]);
                CheckSupport(Rebuild(p,model:values).ModelInputs.First(),null,null,"switching model explicit unbounded annotation retained");
            }
        }
        private static void InputIsolation()
        {
            var p=Experiment(CoupledDeviceFamily.Fuse);
            var values=p.ModelInputs.ToArray();
            values[0]=Support(values[0]);
            var next=Rebuild(p,model:values);
            values[0].Validity=null;
            CheckSupport(next.ModelInputs.First(),null,null,"fuse constructor copies mutable input support");
            Check(p.ModelInputs.First().Validity==null,"new support cannot rewrite earlier fuse");
        }
        private static void ExportIsolation()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Experiment(family);
                var exported=p.ModelInputs.First();
                exported.Validity=new ValidityRange("other","other",null,null);
                exported.ValidWithinFrequency(1,1000);
                Check(p.ModelInputs.First().Validity==null,"all coupled model exports own mutable support");
                Check(p.ModelInputs.First().FrequencyValidity==null,"all coupled model exports own frequency annotation");
                Check(!ReferenceEquals(exported,p.ModelInputs.First()),"all coupled model reads return independent scalar metadata containers");
            }
        }
        private static void Reorder()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Experiment(family);
                var next=Rebuild(p,model:p.ModelInputs.Reverse());
                Check(next.ModelInputs.Select(x=>x.Name).SequenceEqual(p.ModelInputs.Select(x=>x.Name)),"all model exports canonical after reverse input order");
                Check(next.ModelInputs.Select(x=>x.Typ).SequenceEqual(p.ModelInputs.Select(x=>x.Typ)),"reorder cannot exchange independent coefficient values");
            }
        }
        private static void EvidenceRetention()
        {
            var p=Experiment(CoupledDeviceFamily.Fuse);
            var values=p.ModelInputs.ToArray();
            var old=values[0];
            var source=new Provenance(SourceKind.UserDefined,"fuse source","page",5,"revision");
            values[0]=ParameterSpec.Exact(old.Name,old.Unit,old.Typ,source);
            var row=Rebuild(p,model:values).ModelInputs.First();
            Check(ReferenceEquals(row.Provenance,source),"fuse immutable source attribution retained");
            Check(row.Provenance.UncertaintyPct==5,"evidence uncertainty distinct from exact model coefficient");
            Check(row.IsExact,"source uncertainty does not invent scalar uncertainty interval");
        }
        private static void FamilyBoundary()
        {
            var p=Experiment(CoupledDeviceFamily.Fuse);
            var other=Experiment(CoupledDeviceFamily.Relay);
            Reject(()=>Rebuild(p,model:other.ModelInputs),"unrelated family model inventory cannot be relabeled as fuse");
            Check(p.Package.Family==CoupledDeviceFamily.Fuse,"family mismatch refusal cannot alter physical package");
        }
        private static void NullProducer()
        {
            Reject(()=>new ProtectiveFuseModel("fixture.fuse",null),"null fuse producer refused");
            Reject(()=>new PhototransistorOptocouplerModel("fixture.opto",null),"null optocoupler producer refused");
            Reject(()=>new ThyristorModel("fixture.scr",ThyristorFamily.Scr,null),"null SCR producer refused");
            Reject(()=>new ThyristorModel("fixture.triac",ThyristorFamily.Triac,null),"null TRIAC producer refused");
            Reject(()=>new ThyristorModel("fixture.diac",ThyristorFamily.Diac,null),"null DIAC producer refused");
        }
    }
}
