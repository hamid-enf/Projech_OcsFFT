using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class CoupledPortableSupportTests
    {
        public static void Run()
        {
            Absent();
            LegacyClosed();
            ModelClosed();
            ModelLower();
            ModelUpper();
            ModelUnbounded();
            FixtureClosed();
            FixtureLower();
            FixtureUpper();
            FixtureUnbounded();
            MixedSupport();
            EveryFamilyModel();
            EveryFamilyFixture();
            ModelEvidence();
            FixtureEvidence();
            PackagePreserved();
            IndependentReads();
            Canonical();
            LegacyModelHalf();
            LegacyFixtureHalf();
            ConflictingModel();
            ConflictingFixture();
            ExplicitNullBounds();
            MissingSupportMember();
            NullSupportLabel();
            OversizedSupportLabel();
            UnknownSupportField();
            ReversedSupport();
            ExcludedNominal();
            WriterRejectsLabels();
        }
        private static CoupledFamilyExperiment Supported(bool model,double? low=null,double? high=null,CoupledDeviceFamily family=CoupledDeviceFamily.Relay)
        {
            var p=Experiment(family);
            var values=(model?p.ModelInputs:p.FixtureInputs).ToArray();
            values[0]=Support(values[0],low,high);
            return model?Rebuild(p,model:values):Rebuild(p,fixture:values);
        }
        private static CoupledFamilyExperiment Roundtrip(CoupledFamilyExperiment p) => CoupledFamilyJson.Read(CoupledFamilyJson.Write(p));
        private static JsonObject Meta(JsonObject row) => row["validitySupport"].AsObject();
        private static void Refuse(JsonObject root,string reason)
        {
            string wire=root.ToJsonString();
            Reject(()=>CoupledFamilyJson.Read(wire),reason);
            Check(root.ToJsonString()==wire,"failed read cannot sanitize coupled record");
        }
        private static void Absent()
        {
            var p=Experiment();
            string wire=CoupledFamilyJson.Write(p);
            Check(!wire.Contains("validitySupport"),"legacy absent support emits no extension");
            var next=Roundtrip(p);
            Check(next.ModelInputs.All(x=>x.Validity==null),"legacy model absence preserved");
            Check(next.FixtureInputs.All(x=>x.Validity==null),"legacy fixture absence preserved");
        }
        private static void LegacyClosed()
        {
            var root=CoupledRecord();
            var row=ModelRow(root);
            row["minimumValidity"]=600;
            row["maximumValidity"]=800;
            var next=CoupledFamilyJson.Read(root.ToJsonString()).ModelInputs.First();
            Check(next.Validity.Min==600,"legacy model minimum retained");
            Check(next.Validity.Max==800,"legacy model maximum retained");
            Check(next.Validity.Quantity==next.Name,"legacy model quantity follows parameter");
            Check(next.Validity.Unit==next.Unit,"legacy model unit follows parameter");
        }
        private static void ModelClosed()
        {
            var next=Roundtrip(Supported(true,600,800));
            CheckSupport(next.ModelInputs.First(),600,800,"portable relay closed support");
            Check(next.Relay.Value("turns")==700,"support cannot modify actual relay turns");
        }
        private static void ModelLower()
        {
            var next=Roundtrip(Supported(true,600,null));
            CheckSupport(next.ModelInputs.First(),600,null,"portable relay lower-only support");
            Check(next.ModelInputs.First().IsExact,"lower-only validity does not become uncertainty");
        }
        private static void ModelUpper()
        {
            var next=Roundtrip(Supported(true,null,800));
            CheckSupport(next.ModelInputs.First(),null,800,"portable relay upper-only support");
            Check(next.Package.Pins.Count==5,"upper support cannot remove physical relay terminal");
        }
        private static void ModelUnbounded()
        {
            var next=Roundtrip(Supported(true));
            CheckSupport(next.ModelInputs.First(),null,null,"portable relay explicit unbounded support");
            Check(next.ModelInputs.First().Validity!=null,"unbounded model annotation distinct from absent");
        }
        private static void FixtureClosed()
        {
            double value=Experiment().FixtureInputs.First().Typ;
            var next=Roundtrip(Supported(false,value-1,value+1));
            CheckSupport(next.FixtureInputs.First(),value-1,value+1,"portable fixture closed support");
            Check(next.FixtureInputs.First().Typ==value,"fixture support cannot change source amplitude/timing");
        }
        private static void FixtureLower()
        {
            double low=Experiment().FixtureInputs.First().Typ-1;
            CheckSupport(Roundtrip(Supported(false,low,null)).FixtureInputs.First(),low,null,"portable fixture lower-only support");
        }
        private static void FixtureUpper()
        {
            double high=Experiment().FixtureInputs.First().Typ+1;
            CheckSupport(Roundtrip(Supported(false,null,high)).FixtureInputs.First(),null,high,"portable fixture upper-only support");
        }
        private static void FixtureUnbounded()
        {
            var next=Roundtrip(Supported(false));
            CheckSupport(next.FixtureInputs.First(),null,null,"portable fixture unbounded support");
            Check(next.FixtureInputs.First().Validity!=null,"unbounded fixture annotation distinct from absent");
        }
        private static void MixedSupport()
        {
            var p=Supported(true,600,null);
            var values=p.FixtureInputs.ToArray();
            double high=values[0].Typ+1;
            values[0]=Support(values[0],null,high);
            var next=Roundtrip(Rebuild(p,fixture:values));
            CheckSupport(next.ModelInputs.First(),600,null,"model support survives mixed wire record");
            CheckSupport(next.FixtureInputs.First(),null,high,"fixture support survives mixed wire record");
            Check(next.ModelInputs.Skip(1).All(x=>x.Validity==null),"mixed wire cannot attach support to unrelated model rows");
        }
        private static void EveryFamilyModel()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Supported(true,family:family);
                var next=Roundtrip(p);
                CheckSupport(next.ModelInputs.First(),null,null,"every existing coupled model retains support dimensions");
                Check(next.Family==family,"support extension cannot relabel model family");
                Check(next.ModelInputs.Count()==p.ModelInputs.Count(),"support extension cannot truncate power/switching coefficients");
            }
        }
        private static void EveryFamilyFixture()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Supported(false,family:family);
                var next=Roundtrip(p);
                CheckSupport(next.FixtureInputs.First(),null,null,"every existing coupled fixture retains support dimensions");
                Check(next.StepSeconds==p.StepSeconds,"support extension retains configured step");
                Check(next.DurationSeconds==p.DurationSeconds,"support extension retains configured duration");
            }
        }
        private static void ModelEvidence()
        {
            var p=Experiment();
            var values=p.ModelInputs.ToArray();
            var old=values[0];
            var source=new Provenance(SourceKind.UserDefined,"model source","page",2,"revision");
            values[0]=Support(ParameterSpec.Exact(old.Name,old.Unit,old.Typ,source));
            var row=Roundtrip(Rebuild(p,model:values)).ModelInputs.First();
            Check(row.Provenance.Reference=="model source","model portable reference retained");
            Check(row.Provenance.PageOrFigure=="page","model portable page retained");
            Check(row.Provenance.Revision=="revision","model portable revision retained");
            Check(row.Provenance.UncertaintyPct==2,"model evidence uncertainty retained independently of exact scalar");
            CheckSupport(row,null,null,"model attribution and support independently portable");
        }
        private static void FixtureEvidence()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            var old=values[0];
            var source=new Provenance(SourceKind.UserDefined,"fixture source","page",3,"revision");
            values[0]=Support(ParameterSpec.Exact(old.Name,old.Unit,old.Typ,source));
            var row=Roundtrip(Rebuild(p,fixture:values)).FixtureInputs.First();
            Check(row.Provenance.Reference=="fixture source","fixture portable reference retained");
            Check(row.Provenance.UncertaintyPct==3,"fixture portable evidence uncertainty retained");
            CheckSupport(row,null,null,"fixture attribution and support independently portable");
        }
        private static void PackagePreserved()
        {
            var p=Supported(true);
            var next=Roundtrip(p);
            Check(next.Package.Id==p.Package.Id,"support extension retains independent package identity");
            Check(next.Package.Style==p.Package.Style,"support extension retains physical body style");
            Check(next.Package.Length==p.Package.Length,"support extension retains physical body length");
            Check(next.Package.Pins.Select(x=>x.Id).SequenceEqual(p.Package.Pins.Select(x=>x.Id)),"support extension retains actual numbered pin inventory");
            Check(next.Package.Provenance.Reference==p.Package.Provenance.Reference,"model support cannot relabel physical attribution");
        }
        private static void IndependentReads()
        {
            string wire=CoupledFamilyJson.Write(Supported(false));
            var a=CoupledFamilyJson.Read(wire);
            var b=CoupledFamilyJson.Read(wire);
            a.FixtureInputs.First().Validity=null;
            CheckSupport(b.FixtureInputs.First(),null,null,"coupled portable reads independently owned");
            Check(!ReferenceEquals(a,b),"coupled reads do not share experiment instance");
        }
        private static void Canonical()
        {
            var p=Supported(true,600,null);
            string first=CoupledFamilyJson.Write(p);
            string second=CoupledFamilyJson.Write(CoupledFamilyJson.Read(first));
            Check(first==second,"coupled new support canonical roundtrip");
            Check(first.Contains("validitySupport"),"coupled support extension actually emitted");
            Check(first.Contains("retained support axis"),"coupled support quantity actually serialized");
        }
        private static void LegacyModelHalf()
        {
            var root=CoupledRecord();
            ModelRow(root)["minimumValidity"]=600;
            Refuse(root,"legacy model half-pair refused without explicit support");
        }
        private static void LegacyFixtureHalf()
        {
            var root=CoupledRecord();
            FixtureRow(root)["maximumValidity"]=1000;
            Refuse(root,"legacy fixture half-pair refused without explicit support");
        }
        private static void ConflictingModel()
        {
            var root=CoupledRecord(Supported(true,600,800));
            Meta(ModelRow(root))["minimum"]=650;
            Refuse(root,"model support conflict refused");
        }
        private static void ConflictingFixture()
        {
            var p=Experiment();
            double value=p.FixtureInputs.First().Typ;
            var root=CoupledRecord(Supported(false,value-1,value+1));
            Meta(FixtureRow(root))["maximum"]=value+2;
            Refuse(root,"fixture support conflict refused");
        }
        private static void ExplicitNullBounds()
        {
            var root=CoupledRecord(Supported(true));
            Check(Meta(ModelRow(root)).ContainsKey("minimum"),"open minimum member explicitly present");
            Check(Meta(ModelRow(root))["minimum"]==null,"open minimum encoded as null not infinity");
            Check(Meta(ModelRow(root)).ContainsKey("maximum"),"open maximum member explicitly present");
            Check(Meta(ModelRow(root))["maximum"]==null,"open maximum encoded as null not infinity");
        }
        private static void MissingSupportMember()
        {
            var root=CoupledRecord(Supported(true));
            Check(Meta(ModelRow(root)).Remove("minimum"),"fixture removes required nullable minimum");
            Refuse(root,"missing nullable bound cannot masquerade as explicitly open support");
        }
        private static void NullSupportLabel()
        {
            var root=CoupledRecord(Supported(false));
            Meta(FixtureRow(root))["quantity"]=null;
            Refuse(root,"null fixture support quantity refused");
            Meta(FixtureRow(root))["quantity"]="q";
            Meta(FixtureRow(root))["unit"]=null;
            Refuse(root,"null fixture support unit refused");
        }
        private static void OversizedSupportLabel()
        {
            var root=CoupledRecord(Supported(true));
            Meta(ModelRow(root))["quantity"]=new string('q',101);
            Refuse(root,"overbudget coupled support quantity refused");
            Meta(ModelRow(root))["quantity"]="q";
            Meta(ModelRow(root))["unit"]=new string('u',41);
            Refuse(root,"overbudget coupled support unit refused");
        }
        private static void UnknownSupportField()
        {
            var root=CoupledRecord(Supported(true));
            Meta(ModelRow(root))["safetyRating"]=true;
            Refuse(root,"unknown support field cannot invent safety qualification");
        }
        private static void ReversedSupport()
        {
            var root=CoupledRecord(Supported(true,600,800));
            ModelRow(root)["minimumValidity"]=800;
            ModelRow(root)["maximumValidity"]=600;
            Meta(ModelRow(root))["minimum"]=800;
            Meta(ModelRow(root))["maximum"]=600;
            Refuse(root,"consistent but reversed coupled support refused");
        }
        private static void ExcludedNominal()
        {
            var root=CoupledRecord(Supported(true,600,800));
            ModelRow(root)["minimumValidity"]=750;
            Meta(ModelRow(root))["minimum"]=750;
            Refuse(root,"support excluding relay turns refused by model");
        }
        private static void WriterRejectsLabels()
        {
            var p=Experiment();
            var values=p.FixtureInputs.ToArray();
            values[0].Validity=new ValidityRange(new string('q',101),"u",null,null);
            var next=Rebuild(p,fixture:values);
            Reject(()=>CoupledFamilyJson.Write(next),"coupled writer refuses overbudget support rather than silently losing it");
        }
    }
}
