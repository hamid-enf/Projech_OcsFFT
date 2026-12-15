using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class TransformerConstraintRetentionTests
    {
        public static void Run()
        {
            CoreArea();
            CoreGap();
            LimbFit();
            WindingFit();
            IntegerTurns();
            DotSigns();
            PrimaryReference();
            MeanTurnLength();
            ScalarUnits();
            StylePreflight();
            WindingPreflight();
            IdentityPreflight();
            NoOpReconstruction();
            UntouchedMetadata();
            ThirdWindingRetention();
            IndependentEvidence();
            NullWriter();
            SameNullSemantics();
            FailedEditRecovery();
            ValidityEndpointInclusion();
        }
        private static void CoreArea()
        {
            var p=Transformer();
            Reject(()=>p.With("coreArea",.001,Evidence),"magnetic core area cannot exceed independent external body section");
            Check(p.Value("coreArea")<=p.Value("bodyLength")*p.Value("bodyWidth"),"source core/body relation retained");
        }
        private static void CoreGap()
        {
            var p=Transformer();
            Reject(()=>p.With("magneticPath",.005,Evidence).With("coreGap",.005,Evidence),"core gap cannot consume complete magnetic path");
            Check(p.Value("coreGap")<p.Value("magneticPath"),"source core gap retains positive material path relation");
        }
        private static void LimbFit()
        {
            var p=Transformer();
            Reject(()=>p.With("limbWidth",.01,Evidence),"core limb cannot consume independent drawing window");
            Check(p.Value("limbWidth")<Math.Min(p.Value("bodyLength"),p.Value("bodyHeight"))*.4,"source limb stays inside package relation");
        }
        private static void WindingFit()
        {
            var p=Transformer();
            Reject(()=>p.With("windingRadius",.01,Evidence),"winding radius cannot exceed independent body envelope");
            Check(p.Value("windingRadius")<=Math.Min(p.Value("bodyWidth"),p.Value("bodyHeight"))*.45,"source winding retains actual envelope fit");
        }
        private static void IntegerTurns()
        {
            var p=Transformer();
            Reject(()=>p.With(TransformerConstruction.Key(0,"turns"),400.5,Evidence),"primary turn count must stay integral");
            Reject(()=>p.With(TransformerConstruction.Key(1,"turns"),80.5,Evidence),"secondary turn count must stay integral");
            Check(p.Value(TransformerConstruction.Key(0,"turns"))==400,"rejected fractional turns cannot rewrite source");
        }
        private static void DotSigns()
        {
            var p=Transformer();
            Reject(()=>p.With(TransformerConstruction.Key(1,"dot"),0,Evidence),"zero dot sign cannot hide undefined orientation");
            Reject(()=>p.With(TransformerConstruction.Key(1,"dot"),.5,Evidence),"fractional dot sign refused");
            Check(p.With(TransformerConstruction.Key(1,"dot"),-1,Evidence).Value(TransformerConstruction.Key(1,"dot"))== -1,"secondary explicit reverse orientation retained");
        }
        private static void PrimaryReference()
        {
            var p=Transformer();
            Reject(()=>p.With(TransformerConstruction.Key(0,"dot"),-1,Evidence),"primary dot remains explicit positive reference");
            Check(p.Value(TransformerConstruction.Key(0,"dot"))==1,"primary orientation unchanged after refused edit");
        }
        private static void MeanTurnLength()
        {
            var p=Transformer();
            Reject(()=>p.With(TransformerConstruction.Key(0,"meanTurnLength"),.002,Evidence),"mean conductor turn length cannot contradict declared radius");
            Check(p.Value(TransformerConstruction.Key(0,"meanTurnLength"))>=Math.PI*p.Value("windingRadius"),"source mean turn length consistent with explicit radius");
        }
        private static void ScalarUnits()
        {
            var p=Transformer();
            var rows=p.Parameters.ToArray();
            rows[0]=ParameterSpec.Exact(rows[0].Name,"cm",rows[0].Typ,Evidence);
            Reject(()=>Rebuild(p,rows),"snapshot repair cannot infer body unit conversion");
            Check(p.Parameter("bodyLength").Unit=="m","source transformer body unit SI metres");
        }
        private static void StylePreflight()
        {
            var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>null);
            Reject(()=>new TransformerConstruction("fixture.transformer",(TransformerBodyStyle)999,2,source),"unknown transformer style rejected before external coefficient source");
            Check(source.Enumerations==0,"unknown transformer style does not open producer");
            Check(source.Reads==0,"unknown transformer style consumes no coefficient");
        }
        private static void WindingPreflight()
        {
            var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>null);
            Reject(()=>new TransformerConstruction("fixture.transformer",TransformerBodyStyle.Toroid,4,source),"unsupported winding count preflight before external producer");
            Check(source.Enumerations==0,"unsupported winding count cannot open source");
        }
        private static void IdentityPreflight()
        {
            var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>null);
            Reject(()=>new TransformerConstruction("bad id",TransformerBodyStyle.Toroid,2,source),"invalid transformer identity preflight before source");
            Check(source.Enumerations==0,"invalid identity consumes no external producer");
        }
        private static void NoOpReconstruction()
        {
            var p=Transformer();
            var rows=p.Parameters.ToArray();
            rows[0]=Support(rows[0],.02,.03);
            var first=Rebuild(p,rows);
            var second=Rebuild(first,first.Parameters);
            CheckSupport(second.Parameter("bodyLength"),.02,.03,"no-op reconstruction preserves support dimensions");
            Check(!ReferenceEquals(first,second),"reconstruction owns independent model instance");
            Check(TransformerConstructionJson.Same(first,second),"same retained construction compares equal after lossless reconstruction");
        }
        private static void UntouchedMetadata()
        {
            var p=Transformer();
            var rows=p.Parameters.ToArray();
            rows[0]=Support(rows[0]);
            var first=Rebuild(p,rows);
            var second=first.With("coreLossResistance",200000,Evidence);
            CheckSupport(second.Parameter("bodyLength"),null,null,"unrelated explicit loss edit retains unbounded physical-body annotation");
            Check(first.Value("coreLossResistance")!=second.Value("coreLossResistance"),"loss edit returns changed value only in new model");
        }
        private static void ThirdWindingRetention()
        {
            var p=Transformer(3);
            var next=Rebuild(p,p.Parameters);
            Check(next.WindingCount==3,"third winding retained after bounded reconstruction");
            Check(next.Value(TransformerConstruction.Key(2,"dot"))== -1,"third winding explicit opposite orientation retained");
            Check(next.Parameters.Any(x=>x.Name==TransformerConstruction.Key(2,"turns")),"third winding actual turns coefficient not dropped");
        }
        private static void IndependentEvidence()
        {
            var p=Transformer();
            var next=Rebuild(p,p.Parameters);
            Check(next.Parameter("coreArea").Provenance.Source==SourceKind.UserDefined,"reconstruction cannot promote representative core evidence");
            Check(next.Parameter("coreArea").Provenance.Reference.Contains("no manufacturer"),"source manufacturer qualification disclaimer retained");
            Check(next.Parameter("bodyLength").Provenance.Reference==p.Parameter("bodyLength").Provenance.Reference,"independent physical evidence retained");
        }
        private static void NullWriter()
        {
            Reject(()=>TransformerConstructionJson.Write(null),"transformer writer requires explicit construction authority");
            Check(TransformerConstructionJson.Write(Transformer()).Length>0,"writer remains usable after null refusal");
        }
        private static void SameNullSemantics()
        {
            var p=Transformer();
            Check(TransformerConstructionJson.Same(null,null),"both absent constructions compare same");
            Check(!TransformerConstructionJson.Same(p,null),"present construction differs from absent");
            Check(!TransformerConstructionJson.Same(null,p),"absent differs from present symmetrically");
            Check(TransformerConstructionJson.Same(p,p),"same immutable construction reference compares same");
        }
        private static void FailedEditRecovery()
        {
            var p=Transformer();
            string before=TransformerConstructionJson.Write(p);
            Reject(()=>p.With("coupling",1,Evidence),"perfect-coupling unsupported edit refused");
            Reject(()=>p.With("unknown",1,Evidence),"unknown transformer input refused");
            Check(TransformerConstructionJson.Write(p)==before,"failed edits leave retained construction canonical record unchanged");
        }
        private static void ValidityEndpointInclusion()
        {
            var p=Transformer();
            var rows=p.Parameters.ToArray();
            rows[0]=Support(rows[0],.024,.024);
            var next=Rebuild(p,rows);
            CheckSupport(next.Parameter("bodyLength"),.024,.024,"singleton body support retained at exact nominal");
            Check(next.Parameter("bodyLength").Validity.Contains(.024),"support boundary inclusive at retained nominal");
            Check(!next.Parameter("bodyLength").Validity.Contains(.025),"support boundary rejects other value without mutating law");
        }
    }
}
