using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentedInputSnapshotTests
    {
        public static void Run()
        {
            ExactSource();
            SourceSupport();
            ExportSupport();
            OpenSupport();
            ForeignSupport();
            UnboundedSupport();
            ExportContainer();
            RepeatedExport();
            Evidence();
            RuleOrder();
            UnknownKey();
            UnitMismatch();
            NameMismatch();
            NonexactInput();
            OutOfRule();
            OutOfSupport();
            FrequencyRefusal();
            BlankEvidence();
            IdBoundaries();
            RuleBoundaries();
            RuleEvidenceSeparation();
            EducationalEvidence();
            ExportReconstruction();
            AllFamilySourceIsolation();
        }
        private static void ExactSource()
        {
            var source=P();
            var inputs=Inputs(source);
            Check(inputs["coefficient"]==10,"private input retains exact scalar");
            Check(inputs.Export().Count==1,"private input retains exact inventory cardinality");
            Check(inputs.Export()[0].IsExact,"private input exactness retained");
            Check(!ReferenceEquals(source,inputs.Export()[0]),"private input export not aliased to caller");
        }
        private static void SourceSupport()
        {
            var source=P().ValidWithin(0,100);
            var inputs=Inputs(source);
            source.Validity=null;
            Check(inputs.Export()[0].Validity!=null,"clearing caller support cannot clear retained model input");
            Check(inputs.Export()[0].Validity.Min==0,"retained lower support independent of caller");
            Check(inputs.Export()[0].Validity.Max==100,"retained upper support independent of caller");
            Check(inputs["coefficient"]==10,"support isolation cannot alter nominal");
        }
        private static void ExportSupport()
        {
            var source=P().ValidWithin(0,100);
            var inputs=Inputs(source);
            var export=inputs.Export()[0];
            export.Validity=null;
            Check(inputs.Export()[0].Validity!=null,"clearing exported support cannot clear private support");
            Check(source.Validity!=null,"clearing exported support cannot clear caller support");
            Check(inputs.Export()[0].Validity.Max==100,"private support retains upper after export mutation");
        }
        private static void OpenSupport()
        {
            var lower=Inputs(P().ValidWithin(null,100)).Export()[0];
            var upper=Inputs(P().ValidWithin(0,null)).Export()[0];
            Check(!lower.Validity.Min.HasValue,"input snapshot retains open lower support");
            Check(lower.Validity.Max==100,"input snapshot retains closed upper support");
            Check(upper.Validity.Min==0,"input snapshot retains closed lower support");
            Check(!upper.Validity.Max.HasValue,"input snapshot retains open upper support");
        }
        private static void ForeignSupport()
        {
            var source=P();
            source.Validity=new ValidityRange("ambient annotation","C",-20,85);
            var export=Inputs(source).Export()[0];
            Check(export.Validity.Quantity=="ambient annotation","input clone cannot relabel retained support quantity");
            Check(export.Validity.Unit=="C","input clone cannot relabel retained support dimension");
            Check(export.Name=="coefficient","foreign support cannot rename original input");
            Check(export.Unit=="ohm","foreign support cannot change coefficient dimension");
            Check(export.Validity.Min== -20&&export.Validity.Max==85,"foreign support bounds retained");
        }
        private static void UnboundedSupport()
        {
            var export=Inputs(P().ValidWithin(null,null)).Export()[0];
            Check(export.Validity!=null,"explicit unbounded model support survives private clone");
            Check(!export.Validity.Min.HasValue,"private clone retains unbounded lower");
            Check(!export.Validity.Max.HasValue,"private clone retains unbounded upper");
            Check(export.FrequencyValidity==null,"unbounded scalar support cannot invent frequency law");
        }
        private static void ExportContainer()
        {
            var inputs=Inputs();
            var copy=inputs.Export().ToArray();
            copy[0]=P(20);
            Check(inputs["coefficient"]==10,"replacing exported array entry cannot replace private coefficient");
            Check(inputs.Export()[0].Typ==10,"future export retains original private nominal");
            Check(copy[0].Typ==20,"caller array independently editable");
        }
        private static void RepeatedExport()
        {
            var inputs=Inputs(P().ValidWithin(0,100));
            var first=inputs.Export()[0];
            var second=inputs.Export()[0];
            Check(!ReferenceEquals(first,second),"each export returns independent ParameterSpec");
            Check(!ReferenceEquals(first.Validity,second.Validity),"each export returns independent support range");
            Same(first,second,"repeated exports retain equal values and evidence");
            first.Validity=null;
            Check(second.Validity!=null,"first export support clear cannot mutate second export");
        }
        private static void Evidence()
        {
            var value=Inputs().Export()[0];
            Check(value.Provenance.Source==SourceKind.UserDefined,"input snapshot cannot upgrade source quality");
            Check(value.Provenance.Reference==Source.Reference,"input snapshot retains reference");
            Check(value.Provenance.PageOrFigure==Source.PageOrFigure,"input snapshot retains page");
            Check(value.Provenance.Revision==Source.Revision,"input snapshot retains revision");
            Check(value.Provenance.UncertaintyPct==Source.UncertaintyPct,"input snapshot retains uncertainty attribution");
        }
        private static void RuleOrder()
        {
            var rules=new[] {Rule("b"),Rule("a")};
            var values=new[] {ParameterSpec.Exact("a","ohm",11,Source),ParameterSpec.Exact("b","ohm",12,Source)};
            var inputs=new InstrumentedInputs("ordered",rules,values);
            Check(inputs.Export()[0].Name=="b","export order follows law rule inventory not caller values order");
            Check(inputs.Export()[1].Name=="a","second export follows second rule");
            Check(inputs["a"]==11&&inputs["b"]==12,"ordinal name lookup retains each coefficient value");
        }
        private static void UnknownKey()
        {
            var inputs=Inputs();
            Reject(()=>{var unused=inputs["missing"];},"unknown coefficient lookup refused");
            Reject(()=>{var unused=inputs["Coefficient"];},"coefficient lookup is ordinal case-sensitive");
            Check(inputs["coefficient"]==10,"failed lookup cannot alter retained coefficient");
        }
        private static void UnitMismatch()
        {
            Reject(()=>Inputs(ParameterSpec.Exact("coefficient","V",10,Source)),"voltage cannot substitute resistance input");
            Reject(()=>Inputs(ParameterSpec.Exact("coefficient","Ohm",10,Source)),"unit casing not silently normalized");
            Reject(()=>Inputs(ParameterSpec.Exact("coefficient","",10,Source)),"missing dimensional unit refused");
        }
        private static void NameMismatch()
        {
            Reject(()=>Inputs(ParameterSpec.Exact("other","ohm",10,Source)),"unknown coefficient cannot replace required key");
            Reject(()=>Inputs(ParameterSpec.Exact("Coefficient","ohm",10,Source)),"case variant coefficient key refused");
            Check(Inputs().Rules[0].Key=="coefficient","failed input identity cannot rewrite law rule");
        }
        private static void NonexactInput()
        {
            Reject(()=>Inputs(new ParameterSpec("coefficient","ohm",9,10,11,Source)),"independent scalar law still requires exact inputs");
            Check(Inputs().Export()[0].IsExact,"constructor repair cannot relax exact-law contract");
        }
        private static void OutOfRule()
        {
            Reject(()=>Inputs(P(-double.Epsilon)),"input below law minimum refused");
            Reject(()=>Inputs(P(100.001)),"input above law maximum refused");
            Check(Inputs(P(0))["coefficient"]==0,"law lower boundary remains inclusive");
            Check(Inputs(P(100))["coefficient"]==100,"law upper boundary remains inclusive");
        }
        private static void OutOfSupport()
        {
            Reject(()=>Inputs(P().ValidWithin(11,20)),"nominal below retained value support refused");
            Reject(()=>Inputs(P().ValidWithin(0,9)),"nominal above retained value support refused");
            Check(Inputs(P().ValidWithin(10,10))["coefficient"]==10,"singleton support at nominal remains supported");
        }
        private static void FrequencyRefusal()
        {
            var source=P().ValidWithinFrequency(1,1000);
            Reject(()=>Inputs(source),"scalar independent law still refuses frequency-dependent input");
            Check(source.FrequencyValidity.Max==1000,"frequency refusal cannot erase caller support");
            Check(source.Typ==10,"frequency refusal cannot rewrite caller nominal");
        }
        private static void BlankEvidence()
        {
            var source=ParameterSpec.Exact("coefficient","ohm",10,new Provenance(SourceKind.UserDefined," "));
            Reject(()=>Inputs(source),"private input still requires attributed nonblank evidence");
            Check(source.Provenance.Reference==" ","input refusal cannot invent attribution");
        }
        private static void IdBoundaries()
        {
            Reject(()=>new InstrumentedInputs(null,new[] {Rule()},new[] {P()}),"null model id refused");
            Reject(()=>new InstrumentedInputs(" ",new[] {Rule()},new[] {P()}),"blank model id refused");
            Reject(()=>new InstrumentedInputs(new string('x',121),new[] {Rule()},new[] {P()}),"oversized model id refused");
            Check(new InstrumentedInputs(new string('x',120),new[] {Rule()},new[] {P()}).Id.Length==120,"maximum supported model id retained");
        }
        private static void RuleBoundaries()
        {
            Reject(()=>new InstrumentedRule("p","ohm",double.NaN,100,10,"meaning"),"NaN rule minimum refused");
            Reject(()=>new InstrumentedRule("p","ohm",0,double.PositiveInfinity,10,"meaning"),"infinite rule maximum refused");
            Reject(()=>new InstrumentedRule("p","ohm",0,100,double.NaN,"meaning"),"NaN educational value refused");
            Reject(()=>new InstrumentedRule("p","ohm",20,100,10,"meaning"),"educational value below rule minimum refused");
            Reject(()=>new InstrumentedRule("p","ohm",0,9,10,"meaning"),"educational value above rule maximum refused");
        }
        private static void RuleEvidenceSeparation()
        {
            var inputs=Inputs();
            Check(inputs.Rules[0].Meaning=="Original retained dimensional coefficient","law meaning retained separately from parameter evidence");
            Check(inputs.Export()[0].Provenance.Reference==Source.Reference,"parameter source not replaced by law meaning");
            Check(inputs.Rules[0].Minimum==0,"law hard minimum retained");
            Check(inputs.Rules[0].Maximum==100,"law hard maximum retained");
        }
        private static void EducationalEvidence()
        {
            var values=InstrumentedInputs.Educational(new[] {Rule()}).ToArray();
            Check(values.Length==1,"educational helper retains explicit rule count");
            Check(values[0].Name=="coefficient","educational helper retains rule key");
            Check(values[0].Unit=="ohm","educational helper retains rule dimension");
            Check(values[0].Typ==10,"educational helper retains declared assumed value");
            Check(values[0].Provenance.Source==SourceKind.UserDefined,"educational helper does not fabricate manufacturer evidence");
            Check(values[0].Validity==null,"educational helper cannot infer validity from rule hard bounds");
        }
        private static void ExportReconstruction()
        {
            var original=Inputs(P().ValidWithin(null,100));
            var copy=new InstrumentedInputs(original.Id,original.Rules,original.Export());
            Same(copy.Export()[0],original.Export()[0],"export/reconstruct retains original support metadata");
            copy.Export()[0].Validity=null;
            Check(original.Export()[0].Validity!=null,"reconstructed export cannot mutate original private support");
            Check(copy["coefficient"]==10,"reconstructed nominal retained");
        }
        private static void AllFamilySourceIsolation()
        {
            foreach(var family in Enum.GetValues<InstrumentedFamily>())
            {
                var experiment=Enf.OcsFFT.Core.Lab.Analysis.InstrumentedExperiment.Educational(family);
                var model=experiment.Model;
                var exported=model.Export();
                var first=exported[0];
                first.ValidWithin(null,null);
                Check(model.Export()[0].Validity==null,"existing family model export support cannot leak into private law");
                Check(model.Export().Count==exported.Count,"existing family input cardinality stable after export mutation");
                Check(model[first.Name]==first.Typ,"existing family scalar lookup unchanged after export support mutation");
            }
        }
    }
}
