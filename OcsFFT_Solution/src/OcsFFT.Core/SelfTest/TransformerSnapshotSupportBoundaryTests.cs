using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class TransformerSnapshotSupportBoundaryTests
    {
        public static void Run()
        {
            TwoWindings();
            ThreeWindings();
            OnePass();
            Oversized();
            Infinite();
            Throwing();
            Null();
            Missing();
            Duplicate();
            Extra();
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
            OrderedExport();
            EvidencePreserved();
            UntouchedSupportAfterEdit();
        }
        private static void TwoWindings()
        {
            var p=Transformer();
            Check(p.WindingCount==2,"power preset retains two independent windings");
            Check(p.Parameters.Count()==TransformerConstruction.Rules(2).Count,"two-winding exact inventory complete");
            Check(Rebuild(p,p.Parameters).Id==p.Id,"bounded reconstruction retains construction identity");
        }
        private static void ThreeWindings()
        {
            var p=Transformer(3);
            Check(p.WindingCount==3,"audio preset retains three independent windings");
            Check(p.Parameters.Count()==TransformerConstruction.Rules(3).Count,"three-winding exact inventory complete");
            Check(Rebuild(p,p.Parameters).WindingCount==3,"bounded reconstruction cannot truncate third winding");
        }
        private static void OnePass()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i],values.Length);
            var next=Rebuild(p,source);
            Check(next.WindingCount==2,"one-pass transformer inventory accepted");
            Check(source.Reads==values.Length,"one-pass transformer exact reads");
            Check(source.Enumerations==1,"transformer source not reopened");
            Check(source.Disposed,"successful transformer producer disposed");
        }
        private static void Oversized()
        {
            var p=Transformer(3);
            var values=p.Parameters.ToArray();
            var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i%values.Length],100);
            Reject(()=>Rebuild(p,source),"oversized transformer inventory bounded before complete materialization");
            Check(source.Reads==values.Length+1,"transformer stops at winding-specific budget plus one");
            Check(source.Disposed,"oversized transformer producer disposed");
        }
        private static void Infinite()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i%values.Length]);
            Reject(()=>Rebuild(p,source),"infinite transformer parameter producer bounded");
            Check(source.Reads==values.Length+1,"infinite transformer exact refusal boundary");
            Check(source.Disposed,"infinite transformer source disposed");
        }
        private static void Throwing()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            var source=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i],values.Length) {ThrowAt=2};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Rebuild(p,source),"transformer producer failure refuses partial construction");
            Check(source.Reads==3,"transformer producer failure exact reads");
            Check(source.Disposed,"failed transformer producer disposed");
        }
        private static void Null()
        {
            var p=Transformer();
            Reject(()=>Rebuild(p,null),"null transformer parameter source refused");
            Check(p.WindingCount==2,"null refusal cannot alter source winding inventory");
        }
        private static void Missing()
        {
            var p=Transformer();
            Reject(()=>Rebuild(p,p.Parameters.Skip(1)),"missing transformer body input refused");
            Check(p.Value("bodyLength")>0,"missing-copy refusal cannot erase source body dimension");
        }
        private static void Duplicate()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[1]=values[0];
            Reject(()=>Rebuild(p,values),"duplicate transformer coefficient cannot conceal missing independent dimension");
        }
        private static void Extra()
        {
            var p=Transformer();
            Reject(()=>Rebuild(p,p.Parameters.Concat(p.Parameters.Take(1))),"extra transformer coefficient cannot be silently omitted");
            Check(p.Parameters.Count()==TransformerConstruction.Rules(2).Count,"extra-copy refusal retains source cardinality");
        }
        private static void Unknown()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0]=ParameterSpec.Exact("invented","m",.024,Evidence);
            Reject(()=>Rebuild(p,values),"unknown transformer key cannot substitute required body coefficient");
        }
        private static void WrongUnit()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0]=ParameterSpec.Exact("bodyLength","mm",.024,Evidence);
            Reject(()=>Rebuild(p,values),"transformer SI rule refuses mislabeled unit without guessed conversion");
        }
        private static void Interval()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0]=new ParameterSpec("bodyLength","m",.023,.024,.025,Evidence);
            Reject(()=>Rebuild(p,values),"exact transformer law refuses interval rather than silently selecting nominal");
        }
        private static void Frequency()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0].ValidWithinFrequency(1,1000);
            Reject(()=>Rebuild(p,values),"scalar transformer rule refuses frequency-dependent coefficient");
            Check(p.Parameter("bodyLength").FrequencyValidity==null,"refused frequency annotation cannot alter source");
        }
        private static void Unsupported()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0]=Support(values[0],.03,.04);
            Reject(()=>Rebuild(p,values),"transformer coefficient must lie in explicit retained support");
        }
        private static void ClosedSupport()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0]=Support(values[0],.02,.03);
            var next=Rebuild(p,values);
            CheckSupport(next.Parameter("bodyLength"),.02,.03,"transformer closed support snapshot");
            CheckSupport(next.Parameters.First(x=>x.Name=="bodyLength"),.02,.03,"transformer closed support export");
        }
        private static void LowerSupport()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0]=Support(values[0],.02,null);
            var next=Rebuild(p,values);
            CheckSupport(next.Parameter("bodyLength"),.02,null,"transformer lower-only annotation");
            Check(next.Value("bodyLength")==.024,"support metadata cannot rescale physical length");
        }
        private static void UpperSupport()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0]=Support(values[0],null,.03);
            var next=Rebuild(p,values);
            CheckSupport(next.Parameter("bodyLength"),null,.03,"transformer upper-only annotation");
            Check(next.Style==p.Style,"support metadata cannot change transformer style");
        }
        private static void UnboundedSupport()
        {
            var p=Transformer(3);
            var values=p.Parameters.ToArray();
            values[0]=Support(values[0]);
            var next=Rebuild(p,values);
            CheckSupport(next.Parameter("bodyLength"),null,null,"transformer explicit unbounded annotation");
            Check(next.Parameter("bodyLength").Validity!=null,"unbounded annotation not conflated with absent support");
        }
        private static void InputIsolation()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0]=Support(values[0],.02,.03);
            var next=Rebuild(p,values);
            values[0].Validity=null;
            CheckSupport(next.Parameter("bodyLength"),.02,.03,"transformer input metadata ownership");
            Check(p.Parameter("bodyLength").Validity==null,"new metadata cannot rewrite earlier transformer");
        }
        private static void ExportIsolation()
        {
            var p=Transformer();
            var first=p.Parameter("bodyLength");
            first.Validity=new ValidityRange("other","other",0,1);
            first.ValidWithinFrequency(1,1000);
            Check(p.Parameter("bodyLength").Validity==null,"exported transformer support independently owned");
            Check(p.Parameter("bodyLength").FrequencyValidity==null,"exported transformer frequency annotation independently owned");
            Check(!ReferenceEquals(first,p.Parameter("bodyLength")),"transformer reads return independent mutable support containers");
        }
        private static void OrderedExport()
        {
            var p=Transformer(3);
            var next=Rebuild(p,p.Parameters.Reverse());
            Check(next.Parameters.Select(x=>x.Name).SequenceEqual(TransformerConstruction.Rules(3).Select(x=>x.Key)),"transformer export follows rules not caller order");
            Check(next.Value(TransformerConstruction.Key(2,"dot"))== -1,"third winding dot sign not lost on reorder");
        }
        private static void EvidencePreserved()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            var evidence=new Provenance(SourceKind.UserDefined,"body evidence","drawing",2,"revision");
            values[0]=ParameterSpec.Exact("bodyLength","m",.024,evidence);
            var next=Rebuild(p,values).Parameter("bodyLength");
            Check(ReferenceEquals(next.Provenance,evidence),"immutable transformer evidence retained exactly");
            Check(next.Provenance.PageOrFigure=="drawing","transformer evidence drawing retained");
            Check(next.Provenance.UncertaintyPct==2,"transformer evidence uncertainty retained independently of exact scalar");
        }
        private static void UntouchedSupportAfterEdit()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0]=Support(values[0],.02,.03);
            var next=Rebuild(p,values).With("coreGap",.0001,Evidence);
            CheckSupport(next.Parameter("bodyLength"),.02,.03,"transformer unrelated edit preserves retained support");
            Check(next.Value("coreGap")==.0001,"explicit unrelated transformer edit adopted");
        }
    }
}
