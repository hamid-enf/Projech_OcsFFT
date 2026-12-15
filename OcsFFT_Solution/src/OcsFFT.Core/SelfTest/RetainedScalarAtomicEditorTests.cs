using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RetainedScalarAtomicEditorTests
    {
        public static void Run()
        {
            EmptyEdit();
            UnchangedEdit();
            ChangedEdit();
            UnknownEdit();
            DuplicateEdit();
            NullEdit();
            LowerViolation();
            UpperViolation();
            FailedLaterPath();
            FailedLaterValue();
            MixedUnchangedAndChanged();
            TwoActualChanges();
            AttributionTrim();
            InvalidAttribution();
            InvalidUncertainty();
            ZeroUncertainty();
            FullUncertainty();
            ReviewBeforeApply();
            ReviewUnknown();
            ReviewDuplicate();
            SourceMetadata();
            NoOpMetadata();
            BudgetProducer();
            ThrowingProducer();
        }
        private static AssemblyComponent Reactive() => Primitive(AssemblyPrimitive.Inductor);
        private static RetainedParameterField Loss(AssemblyComponent source) => RetainedParameterEditor.Fields(source).Single(f=>f.Key=="seriesOhms");
        private static void EmptyEdit()
        {
            var source=Primitive();
            var next=RetainedParameterEditor.Apply(source,Array.Empty<RetainedParameterChange>(),"");
            Check(!ReferenceEquals(source,next),"empty scalar edit returns isolated strict copy");
            Check(Text(next)==Text(source),"empty scalar edit retains complete construction");
            Check(next.Value.Provenance.Reference==Source.Reference,"empty scalar edit retains original evidence");
            Check(next.Value.Validity==null,"empty scalar edit cannot invent support");
        }
        private static void UnchangedEdit()
        {
            var source=Primitive();
            var next=RetainedParameterEditor.Apply(source,new[] {Change(source,10)},"new label only");
            Check(Text(next)==Text(source),"same nominal cannot rewrite original construction");
            Check(next.Value.Provenance.Reference==Source.Reference,"same nominal cannot relabel original source");
            Check(next.Value.Provenance.UncertaintyPct==Source.UncertaintyPct,"same nominal cannot relabel uncertainty attribution");
        }
        private static void ChangedEdit()
        {
            var source=Primitive();
            var next=RetainedParameterEditor.Apply(source,new[] {Change(source,20)},"changed scalar");
            Check(next.Value.Min==20,"changed exact scalar lower adopted");
            Check(next.Value.Typ==20,"changed exact scalar nominal adopted");
            Check(next.Value.Max==20,"changed exact scalar upper adopted");
            Check(next.Value.Provenance.Reference=="changed scalar","changed exact scalar attributed");
            Check(source.Value.Typ==10,"scalar application remains functional");
        }
        private static void UnknownEdit()
        {
            var source=Primitive();
            string before=Text(source);
            Reject(()=>RetainedParameterEditor.Apply(source,new[] {new RetainedParameterChange("Passive/missing",20)},"unknown"),"unknown original field refused");
            Check(Text(source)==before,"unknown path leaves complete source record intact");
            Check(source.Value.Typ==10,"unknown path cannot replace original scalar");
        }
        private static void DuplicateEdit()
        {
            var source=Primitive();
            Reject(()=>RetainedParameterEditor.Apply(source,new[] {Change(source,20),Change(source,30)},"duplicate"),"duplicate scalar assignment cannot last-write-win");
            Check(source.Value.Typ==10,"duplicate path refusal leaves nominal intact");
            Check(source.Value.Provenance.Reference==Source.Reference,"duplicate path refusal leaves evidence intact");
        }
        private static void NullEdit()
        {
            var source=Primitive();
            Reject(()=>RetainedParameterEditor.Apply(null,Array.Empty<RetainedParameterChange>(),""),"null construction refused");
            Reject(()=>RetainedParameterEditor.Apply(source,null,"source"),"null change inventory refused");
            Reject(()=>RetainedParameterEditor.Apply(source,new RetainedParameterChange[] {null},"source"),"null change item refused");
            Check(source.Value.Typ==10,"null edit arguments cannot mutate source");
        }
        private static void LowerViolation()
        {
            var source=Primitive();
            Reject(()=>RetainedParameterEditor.Apply(source,new[] {Change(source,0)},"lower violation"),"primitive resistor lower support enforced");
            Check(source.Value.Typ==10,"lower violation cannot replace scalar");
            Check(source.SeriesOhms==.1,"lower violation cannot alter explicit series resistance");
        }
        private static void UpperViolation()
        {
            var source=Primitive();
            Reject(()=>RetainedParameterEditor.Apply(source,new[] {Change(source,1e12+1)},"upper violation"),"primitive resistor upper support enforced");
            Check(source.Value.Typ==10,"upper violation cannot replace scalar");
            Check(source.BodyEvidence.Reference==Source.Reference,"upper violation cannot relabel body evidence");
        }
        private static void FailedLaterPath()
        {
            var source=Reactive();
            string before=Text(source);
            var changes=new[] {Change(source,.002),new RetainedParameterChange("Passive/missing",1)};
            Reject(()=>RetainedParameterEditor.Apply(source,changes,"later path"),"later unknown path refuses whole scalar edit");
            Check(Text(source)==before,"later unknown path cannot partially adopt first nominal");
            Check(source.Value.Typ==.001,"later unknown path leaves original inductance");
        }
        private static void FailedLaterValue()
        {
            var source=Reactive();
            string before=Text(source);
            var changes=new[] {Change(source,.002),new RetainedParameterChange(Loss(source).Path,-1)};
            Reject(()=>RetainedParameterEditor.Apply(source,changes,"later value"),"later invalid loss refuses whole scalar edit");
            Check(Text(source)==before,"later invalid loss cannot partially adopt primary nominal");
            Check(source.SeriesOhms==.1,"later invalid loss leaves explicit loss intact");
        }
        private static void MixedUnchangedAndChanged()
        {
            var source=Reactive();
            var changes=new[] {Change(source,source.Value.Typ),new RetainedParameterChange(Loss(source).Path,.2)};
            var next=RetainedParameterEditor.Apply(source,changes,"new loss");
            Check(next.Value.Typ==source.Value.Typ,"unchanged primary retained in mixed transaction");
            Check(next.Value.Provenance.Reference==Source.Reference,"unchanged primary keeps independent evidence");
            Check(next.SeriesOhms==.2,"changed loss adopted in mixed transaction");
            Check(next.BodyEvidence.Reference=="new loss","legacy loss attribution goes to explicit body evidence slot");
        }
        private static void TwoActualChanges()
        {
            var source=Reactive();
            var changes=new[] {Change(source,.002),new RetainedParameterChange(Loss(source).Path,.2)};
            var next=RetainedParameterEditor.Apply(source,changes,"both explicit");
            Check(next.Value.Typ==.002,"two-field transaction adopts primary");
            Check(next.SeriesOhms==.2,"two-field transaction adopts loss");
            Check(next.Value.Provenance.Reference=="both explicit","primary change attributed");
            Check(next.BodyEvidence.Reference=="both explicit","legacy loss change honestly attributed to shared slot");
            Check(source.Value.Typ==.001&&source.SeriesOhms==.1,"two-field adoption cannot mutate old construction");
        }
        private static void AttributionTrim()
        {
            var source=Primitive();
            var next=RetainedParameterEditor.Apply(source,new[] {Change(source,20)},"  entered source  ");
            Check(next.Value.Provenance.Reference=="entered source","outer attribution whitespace normalized");
            Check(next.Value.Provenance.Source==SourceKind.UserDefined,"entered attribution cannot promote evidence tier");
            Check(next.Value.Provenance.PageOrFigure=="","simple scalar attribution cannot invent a datasheet page");
        }
        private static void InvalidAttribution()
        {
            var source=Primitive();
            Reject(()=>RetainedParameterEditor.Apply(source,new[] {Change(source,20)},null),"changed edit needs source text");
            Reject(()=>RetainedParameterEditor.Apply(source,new[] {Change(source,20)}," "),"changed edit rejects blank source");
            Reject(()=>RetainedParameterEditor.Apply(source,new[] {Change(source,20)},new string('s',4001)),"changed edit rejects oversized source");
            Check(source.Value.Typ==10,"all attribution refusals leave original nominal");
        }
        private static void InvalidUncertainty()
        {
            var source=Primitive();
            foreach(double uncertainty in new[] {-1.0,100.001,double.NaN,double.PositiveInfinity,double.NegativeInfinity})
                Reject(()=>RetainedParameterEditor.Apply(source,new[] {Change(source,20)},"source",uncertainty),"invalid source uncertainty refused before scalar adoption");
            Check(source.Value.Typ==10,"uncertainty refusal cannot mutate nominal");
            Check(source.Value.Provenance.UncertaintyPct==12,"uncertainty refusal cannot rewrite prior evidence");
        }
        private static void ZeroUncertainty()
        {
            var source=Primitive();
            var next=RetainedParameterEditor.Apply(source,new[] {Change(source,20)},"explicit zero uncertainty",0);
            Check(next.Value.Provenance.UncertaintyPct==0,"explicit zero evidence uncertainty retained");
            Check(next.Value.IsExact,"evidence percentage not used to invent numerical corners");
            Check(next.Value.Provenance.Source==SourceKind.UserDefined,"zero uncertainty cannot imply verified manufacturer law");
        }
        private static void FullUncertainty()
        {
            var source=Primitive();
            var next=RetainedParameterEditor.Apply(source,new[] {Change(source,20)},"explicit full uncertainty",100);
            Check(next.Value.Provenance.UncertaintyPct==100,"maximum supported source uncertainty retained");
            Check(next.Value.Typ==20,"source uncertainty cannot rescale scalar nominal");
            Check(next.Value.Min==20&&next.Value.Max==20,"source uncertainty remains attribution not automatic tolerance");
        }
        private static void ReviewBeforeApply()
        {
            var source=Reactive();
            var changes=new[] {Change(source,.002),new RetainedParameterChange(Loss(source).Path,.2)};
            var review=RetainedParameterEditor.Differences(source,changes);
            Check(review.Count==2,"review contains both actual changes");
            Check(review[0].Before==.001&&review[0].After==.002,"review preserves primary before/after");
            Check(review[1].Before==.1&&review[1].After==.2,"review preserves loss before/after");
            Check(source.Value.Typ==.001,"review does not adopt primary");
            Check(source.SeriesOhms==.1,"review does not adopt loss");
        }
        private static void ReviewUnknown()
        {
            var source=Primitive();
            Reject(()=>RetainedParameterEditor.Differences(source,new[] {new RetainedParameterChange("missing",20)}),"review cannot silently omit unknown field");
            Check(source.Value.Typ==10,"failed review cannot mutate source scalar");
        }
        private static void ReviewDuplicate()
        {
            var source=Primitive();
            Reject(()=>RetainedParameterEditor.Differences(source,new[] {Change(source,20),Change(source,30)}),"review rejects ambiguous duplicate field assignments");
            Check(source.Value.Provenance.Reference==Source.Reference,"failed duplicate review cannot relabel source");
        }
        private static void SourceMetadata()
        {
            var source=Primitive();
            var next=RetainedParameterEditor.Apply(source,new[] {Change(source,20)},"source");
            Check(next.Id==source.Id,"scalar edit retains stable component id");
            Check(next.Terminals["P"]==source.Terminals["P"],"scalar edit retains positive node");
            Check(next.Terminals["N"]==source.Terminals["N"],"scalar edit retains negative node");
            Check(next.Length==source.Length,"scalar edit cannot infer body length from nominal");
            Check(next.Pose.Degrees==source.Pose.Degrees,"scalar edit cannot rotate component");
        }
        private static void NoOpMetadata()
        {
            var source=Primitive(parameter:P().ValidWithin(null,null));
            var next=RetainedParameterEditor.Apply(source,new[] {Change(source,10)},"new unused source");
            Check(next.Value.Validity!=null,"unchanged restricted assignment cannot erase unbounded support marker");
            Check(Text(next)==Text(source),"unchanged restricted assignment retains whole portable record");
            Check(!ReferenceEquals(next.Value,source.Value),"unchanged restricted assignment returns independent parameter");
        }
        private sealed class Changes : IEnumerable<RetainedParameterChange>
        {
            internal int Reads;
            internal bool Disposed;
            internal bool Throw;
            public IEnumerator<RetainedParameterChange> GetEnumerator()
            {
                try
                {
                    for(int i=0;;i++)
                    {
                        Reads++;
                        if(Throw) throw new InvalidOperationException("Authored change producer error");
                        yield return new RetainedParameterChange("field."+i,1);
                    }
                }
                finally {Disposed=true;}
            }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
        private static void BudgetProducer()
        {
            var changes=new Changes();
            Reject(()=>RetainedParameterEditor.Apply(Primitive(),changes,"budget"),"unbounded scalar change producer bounded");
            Check(changes.Reads==257,"scalar change producer stops at first excess row");
            Check(changes.Disposed,"over-budget scalar change producer disposed");
        }
        private static void ThrowingProducer()
        {
            var changes=new Changes {Throw=true};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>RetainedParameterEditor.Apply(Primitive(),changes,"producer"),"scalar producer exception propagated");
            Check(changes.Reads==1,"throwing scalar producer stops immediately");
            Check(changes.Disposed,"throwing scalar producer disposed");
        }
    }
}
