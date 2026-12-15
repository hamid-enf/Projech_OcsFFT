using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RetainedDraftTransactionBoundaryTests
    {
        public static void Run()
        {
            CleanDraft();
            TextualNoOp();
            EditedDraft();
            ResetOne();
            ResetAll();
            InvalidNumeric();
            UnderflowNumeric();
            UncertaintyBudget();
            UncertaintyNonfinite();
            UncertaintyBounds();
            ValidUncertainty();
            BlankAttribution();
            AttributionBudget();
            RestrictedOriginal();
            RestrictedEdit();
            SourceIsolation();
            CommitIsolation();
            IndependentDrafts();
            UnknownPath();
            TextBudget();
            SearchBudget();
            SearchTerms();
            DirtyOnlySearch();
            DifferencesReadOnly();
            FailedCommitRecovery();
        }
        private static string Path(RetainedParameterDraft draft) => draft.Fields.Single().Path;
        private static void CleanDraft()
        {
            var source=Primitive();
            var draft=new RetainedParameterDraft(source);
            Check(!draft.IsDirty,"primitive draft initially clean");
            Check(draft.Fields.Count==1,"resistor draft exposes one retained scalar");
            Check(draft.Changes().Count==0,"clean draft has no numerical changes");
            Check(draft.Differences().Count==0,"clean draft has no review difference");
            Check(draft.Reference=="","clean draft does not fabricate source");
            Check(draft.UncertaintyText=="","clean draft does not fabricate uncertainty");
            Check(Text(draft.Commit())==Text(source),"clean draft commit preserves whole construction");
        }
        private static void TextualNoOp()
        {
            var draft=new RetainedParameterDraft(Primitive());
            draft.SetText(Path(draft),"1e1ohm");
            Check(draft.IsDirty,"textually changed draft visibly dirty");
            Check(draft.Changes().Count==0,"numerically equal text does not alter scalar");
            Check(draft.Differences().Count==0,"numerically equal text has no numerical difference");
            Check(draft.Commit().Value.Provenance.Reference==Source.Reference,"numerical no-op does not relabel evidence");
        }
        private static void EditedDraft()
        {
            var source=Primitive();
            var draft=new RetainedParameterDraft(source);
            draft.SetText(Path(draft),"20ohm");
            draft.Reference="explicit scalar source";
            Check(draft.IsDirty,"changed nominal draft marked dirty");
            Check(draft.Changes().Single().Value==20,"changed draft parses exact intended value");
            Check(draft.Differences().Single().Before==10,"review retains original scalar");
            Check(draft.Differences().Single().After==20,"review exposes changed scalar");
            Check(draft.Commit().Value.Typ==20,"commit adopts explicit parsed nominal");
            Check(source.Value.Typ==10,"draft commit cannot mutate original construction");
        }
        private static void ResetOne()
        {
            var draft=new RetainedParameterDraft(Primitive());
            draft.SetText(Path(draft),"20");
            draft.Reference="keep attribution text";
            draft.Reset(Path(draft));
            Check(!draft.IsDirty,"reset one restores exact original field text");
            Check(draft.Text(Path(draft))==draft.Fields.Single().ValueText,"reset one uses original G17 text");
            Check(draft.Reference=="keep attribution text","reset one does not silently clear entered source");
            Check(draft.Changes().Count==0,"reset one clears numerical change");
        }
        private static void ResetAll()
        {
            var draft=new RetainedParameterDraft(Primitive());
            draft.SetText(Path(draft),"20");
            draft.Reference="source";
            draft.UncertaintyText="12";
            draft.ResetAll();
            Check(!draft.IsDirty,"reset all restores clean field state");
            Check(draft.Reference=="","reset all clears entered attribution");
            Check(draft.UncertaintyText=="","reset all clears entered uncertainty");
            Check(draft.Changes().Count==0,"reset all clears changes");
        }
        private static void InvalidNumeric()
        {
            var draft=new RetainedParameterDraft(Primitive());
            draft.SetText(Path(draft),"not a value");
            Check(draft.ValidationError(Path(draft)).Length>0,"invalid text provides field error");
            Reject(()=>draft.Changes(),"invalid text cannot create change list");
            Reject(()=>draft.Differences(),"invalid text cannot create misleading review");
            Reject(()=>draft.Commit(),"invalid text cannot be committed");
        }
        private static void UnderflowNumeric()
        {
            var draft=new RetainedParameterDraft(Primitive());
            draft.SetText(Path(draft),"1e-999ohm");
            Check(draft.ValidationError(Path(draft)).Contains("range",StringComparison.OrdinalIgnoreCase),"underflow receives representability diagnostic not implicit zero");
            Reject(()=>draft.Changes(),"underflow cannot become a zero-valued change");
            Reject(()=>draft.Commit(),"underflow cannot be committed");
            draft.ResetAll();
            Check(draft.Commit().Value.Typ==10,"reset recovers after underflow error");
        }
        private static void UncertaintyBudget()
        {
            var draft=new RetainedParameterDraft(Primitive());
            draft.UncertaintyText=new string('0',121);
            Reject(()=>draft.Commit(),"uncertainty text shares bounded numeric field budget");
            draft.UncertaintyText=new string('0',120);
            Check(draft.Commit().Value.Typ==10,"maximum supported uncertainty text length accepted");
        }
        private static void UncertaintyNonfinite()
        {
            var draft=new RetainedParameterDraft(Primitive());
            foreach(string text in new[] {"NaN","Infinity","-Infinity","1e999","unknown"})
            {
                draft.UncertaintyText=text;
                Reject(()=>draft.Commit(),"nonfinite or malformed uncertainty refused");
            }
            draft.UncertaintyText="";
            Check(draft.Commit().Value.Typ==10,"clearing invalid uncertainty restores clean commit");
        }
        private static void UncertaintyBounds()
        {
            var draft=new RetainedParameterDraft(Primitive());
            draft.UncertaintyText="-1";
            Reject(()=>draft.Commit(),"negative uncertainty refused");
            draft.UncertaintyText="100.001";
            Reject(()=>draft.Commit(),"uncertainty above 100 refused");
            draft.UncertaintyText="1,5";
            Reject(()=>draft.Commit(),"uncertainty decimal comma refused");
            draft.UncertaintyText="12%";
            Reject(()=>draft.Commit(),"uncertainty requires plain percentage not a suffix expression");
        }
        private static void ValidUncertainty()
        {
            var draft=new RetainedParameterDraft(Primitive());
            draft.SetText(Path(draft),"20");
            draft.Reference="explicit uncertainty source";
            draft.UncertaintyText="12.5";
            var next=draft.Commit();
            Check(next.Value.Provenance.UncertaintyPct==12.5,"entered percentage retained as evidence metadata");
            Check(next.Value.IsExact,"simple editor does not convert evidence percentage into invented numeric corners");
            Check(next.Value.Provenance.Reference=="explicit uncertainty source","uncertainty source retained");
        }
        private static void BlankAttribution()
        {
            var draft=new RetainedParameterDraft(Primitive());
            draft.SetText(Path(draft),"20");
            Reject(()=>draft.Commit(),"changed draft needs explicit attribution");
            draft.Reference=" ";
            Reject(()=>draft.Commit(),"blank attribution cannot qualify changed scalar");
            Check(draft.Changes().Single().Value==20,"missing attribution does not erase pending scalar text");
        }
        private static void AttributionBudget()
        {
            var draft=new RetainedParameterDraft(Primitive());
            draft.SetText(Path(draft),"20");
            draft.Reference=new string('x',4001);
            Reject(()=>draft.Commit(),"attribution beyond supported length refused");
            draft.Reference=new string('x',4000);
            Check(draft.Commit().Value.Provenance.Reference.Length==4000,"maximum supported attribution retained");
        }
        private static void RestrictedOriginal()
        {
            var source=Primitive(parameter:P().ValidWithin(null,100));
            var draft=new RetainedParameterDraft(source);
            Check(draft.Fields.Single().HasRestrictedValidity,"open support visible as restricted");
            Check(draft.ValidationError(Path(draft))=="","unchanged restricted nominal remains inspectable");
            Check(draft.Changes().Count==0,"restricted nominal not silently changed");
            Check(draft.Commit().Value.Validity.Max==100,"clean restricted commit retains upper support");
        }
        private static void RestrictedEdit()
        {
            var draft=new RetainedParameterDraft(Primitive(parameter:P().ValidWithin(0,100)));
            draft.SetText(Path(draft),"20");
            Check(draft.ValidationError(Path(draft)).Contains("validity",StringComparison.OrdinalIgnoreCase),"restricted edit gives explicit advanced-record remedy");
            Reject(()=>draft.Commit(),"simple draft cannot discard a retained restriction");
            draft.ResetAll();
            Check(draft.Commit().Value.Validity.Max==100,"reset restricted draft retains support");
        }
        private static void SourceIsolation()
        {
            var source=Primitive(parameter:P().ValidWithin(null,100));
            var draft=new RetainedParameterDraft(source);
            source.Value.Validity=null;
            Check(draft.Fields.Single().HasRestrictedValidity,"draft metadata isolated from later source support clear");
            Check(draft.Commit().Value.Validity!=null,"draft snapshot isolated from live source support clear");
            Check(source.Value.Validity==null,"draft cannot restore metadata over independent source edit");
        }
        private static void CommitIsolation()
        {
            var draft=new RetainedParameterDraft(Primitive(parameter:P().ValidWithin(null,100)));
            var first=draft.Commit();
            first.Value.Validity=null;
            var second=draft.Commit();
            Check(second.Value.Validity!=null,"mutating first commit result cannot mutate draft snapshot");
            Check(second.Value.Validity.Max==100,"repeated commit retains captured upper bound");
            Check(!ReferenceEquals(first.Value,second.Value),"each commit result independently owned");
        }
        private static void IndependentDrafts()
        {
            var source=Primitive();
            var a=new RetainedParameterDraft(source);
            var b=new RetainedParameterDraft(source);
            a.SetText(Path(a),"20");
            Check(a.IsDirty,"first draft independent dirty state");
            Check(!b.IsDirty,"second draft not dirtied by first text edit");
            Check(b.Commit().Value.Typ==10,"second draft retains original scalar");
            Check(source.Value.Typ==10,"draft text editing cannot mutate source");
        }
        private static void UnknownPath()
        {
            var draft=new RetainedParameterDraft(Primitive());
            Reject(()=>draft.Text(null),"null field lookup refused");
            Reject(()=>draft.SetText("missing","20"),"unknown field write refused");
            Reject(()=>draft.Reset("missing"),"unknown field reset refused");
            Reject(()=>draft.ValidationError("missing"),"unknown field validation refused");
            Check(!draft.IsDirty,"unknown field requests do not dirty retained field");
        }
        private static void TextBudget()
        {
            var draft=new RetainedParameterDraft(Primitive());
            Reject(()=>draft.SetText(Path(draft),null),"null numeric field text refused");
            Reject(()=>draft.SetText(Path(draft),new string('1',121)),"numeric field length budget enforced");
            Check(!draft.IsDirty,"over-budget text refusal retains original draft text");
            draft.SetText(Path(draft),new string('0',119)+"1");
            Check(draft.ValidationError(Path(draft))=="","maximum-length representable field accepted");
        }
        private static void SearchBudget()
        {
            var draft=new RetainedParameterDraft(Primitive());
            Reject(()=>draft.Search(new string('x',401)),"field search budget enforced");
            Check(draft.Search(new string('x',400)).Count==0,"maximum supported nonmatching query handled");
            Check(draft.Search(null).Count==1,"null query lists original field inventory");
            Check(draft.Search("").Count==1,"empty query lists original field inventory");
        }
        private static void SearchTerms()
        {
            var draft=new RetainedParameterDraft(Primitive());
            Check(draft.Search("passive").Count==1,"search matches retained group");
            Check(draft.Search("coefficient").Count==1,"search matches original key");
            Check(draft.Search("OHM").Count==1,"search matches unit case-insensitively");
            Check(draft.Search("passive ohm").Count==1,"search requires all words across metadata fields");
            Check(draft.Search("passive missing").Count==0,"unmatched query word excludes field");
        }
        private static void DirtyOnlySearch()
        {
            var draft=new RetainedParameterDraft(Primitive());
            Check(draft.Search(null,true).Count==0,"dirty-only search excludes clean field");
            draft.SetText(Path(draft),"20");
            Check(draft.Search(null,true).Count==1,"dirty-only search includes edited field");
            draft.ResetAll();
            Check(draft.Search(null,true).Count==0,"dirty-only search follows reset");
        }
        private static void DifferencesReadOnly()
        {
            var draft=new RetainedParameterDraft(Primitive());
            draft.SetText(Path(draft),"20");
            var review=draft.Differences();
            Check(review.Count==1,"review exposes one actual scalar change");
            Check(review[0].Before==10,"review retains original nominal");
            Check(review[0].After==20,"review retains pending nominal");
            Check(draft.Text(Path(draft))=="20","review cannot rewrite entered text");
            Check(draft.IsDirty,"review cannot clear dirty state before adoption");
        }
        private static void FailedCommitRecovery()
        {
            var draft=new RetainedParameterDraft(Primitive());
            draft.SetText(Path(draft),"20");
            Reject(()=>draft.Commit(),"missing source blocks first commit");
            draft.Reference="recovered source";
            var next=draft.Commit();
            Check(next.Value.Typ==20,"same pending edit can commit after source supplied");
            Check(next.Value.Provenance.Reference=="recovered source","recovered attribution retained");
            Check(draft.IsDirty,"functional commit does not silently clear reusable draft text");
            Check(draft.Changes().Single().Value==20,"functional commit leaves explicit pending value available");
        }
    }
}
