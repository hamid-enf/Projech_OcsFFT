using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PublicationPlanTests
    {
        public static void Run()
        {
            CapturesBefore();
            CapturesAfter();
            BeforeIsDetached();
            AfterIsDetached();
            CallerBeforeIsDetached();
            CallerAfterIsDetached();
            NoChange();
            Fingerprints();
            FingerprintDetectsPose();
            FingerprintDetectsOwner();
            Reverse();
            ReverseTwice();
            LabelBoundary();
            MissingLabel();
            NullDocuments();
            CanonicalCopies();
            Description();
            SourceUnchanged();
        }
        private static void CapturesBefore()
        {
            var source=Project(Primitive());
            var plan=new ProjectPublicationPlan("move",source,Moved(source));
            Equal(plan.Before(),source,"plan captures complete original document");
            Check(plan.MatchesBefore(source),"plan recognizes original document");
            Check(!plan.MatchesAfter(source),"original not confused with changed result");
        }
        private static void CapturesAfter()
        {
            var source=Project(Primitive());
            var target=Moved(source);
            var plan=new ProjectPublicationPlan("move",source,target);
            Equal(plan.After(),target,"plan captures complete candidate document");
            Check(plan.MatchesAfter(target),"plan recognizes exact candidate");
            Check(!plan.MatchesBefore(target),"candidate not confused with original");
        }
        private static void BeforeIsDetached()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            var copy=plan.Before();
            copy.Graph.Component(Owner).Reference="edited";
            Check(plan.Before().Graph.Component(Owner).Reference!="edited","returned before document cannot mutate private plan snapshot");
            Check(plan.MatchesBefore(workspace.Current),"before getter mutation does not invalidate original match");
        }
        private static void AfterIsDetached()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            var copy=plan.After();
            copy.Placements.Set(Owner,new Placement(-.2,-.2,.03,0));
            Check(plan.MatchesAfter(Moved(workspace.Current)),"returned after document cannot mutate private plan snapshot");
            Check(!plan.MatchesAfter(copy),"changed getter copy correctly differs from private target");
        }
        private static void CallerBeforeIsDetached()
        {
            var source=Project(Primitive());
            var target=Moved(source);
            var plan=new ProjectPublicationPlan("move",source,target);
            source.Graph.Component(Owner).Reference="caller changed";
            Check(plan.Before().Graph.Component(Owner).Reference!="caller changed","later input mutation cannot alter captured original");
            Check(!plan.MatchesBefore(source),"later original mutation makes live document stale");
        }
        private static void CallerAfterIsDetached()
        {
            var source=Project(Primitive());
            var target=Moved(source);
            var plan=new ProjectPublicationPlan("move",source,target);
            target.Graph.Component(Owner).Reference="caller changed";
            Check(plan.After().Graph.Component(Owner).Reference!="caller changed","later candidate mutation cannot alter captured proposal");
            Check(!plan.MatchesAfter(target),"later candidate mutation detected");
        }
        private static void NoChange()
        {
            var source=Project(Primitive());
            var plan=new ProjectPublicationPlan("no-op",source,ProjectPhysicalEdits.Copy(source));
            Check(!plan.ChangesDocument,"equivalent document copy is a no-op");
            Check(plan.BeforeFingerprint==plan.AfterFingerprint,"no-op fingerprints equal");
            Check(plan.RetainedCharacters>0,"no-op still owns bounded immutable before and after records");
        }
        private static void Fingerprints()
        {
            var plan=new Workspace().Plan();
            Check(plan.BeforeFingerprint.Length==64&&plan.AfterFingerprint.Length==64,"SHA256 document fingerprints fixed hex length");
            Check(plan.BeforeFingerprint!=plan.AfterFingerprint,"actual changed document gets distinct fingerprint");
            var copy=new ProjectPublicationPlan("different display label",plan.Before(),plan.After());
            Check(copy.BeforeFingerprint==plan.BeforeFingerprint,"label is not serialized document identity");
            Check(copy.AfterFingerprint==plan.AfterFingerprint,"same target has stable fingerprint independent of plan label");
        }
        private static void FingerprintDetectsPose()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            var changed=Moved(workspace.Current,.002);
            Check(!plan.MatchesBefore(changed)&&!plan.MatchesAfter(changed),"third pose matches neither endpoint");
        }
        private static void FingerprintDetectsOwner()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            var changed=MixedBodyFixture.AddNative(workspace.Current,Other,new Placement(-.2,-.2,.03,0));
            Check(!plan.MatchesBefore(changed),"new obstacle invalidates entire prepared publication");
        }
        private static void Reverse()
        {
            var plan=new Workspace().Plan();
            var reverse=plan.Reverse("undo move");
            Check(reverse.Label=="undo move","reverse uses explicit user-visible label");
            Check(reverse.BeforeFingerprint==plan.AfterFingerprint,"reverse expects exact original target");
            Check(reverse.AfterFingerprint==plan.BeforeFingerprint,"reverse restores exact original source");
            Equal(reverse.After(),plan.Before(),"reverse complete document, not pose-only rollback");
        }
        private static void ReverseTwice()
        {
            var plan=new Workspace().Plan();
            var twice=plan.Reverse("undo").Reverse("redo");
            Check(twice.BeforeFingerprint==plan.BeforeFingerprint,"double reversal original source");
            Check(twice.AfterFingerprint==plan.AfterFingerprint,"double reversal original target");
            Check(twice.RetainedCharacters==plan.RetainedCharacters,"reversal preserves snapshot storage accounting");
        }
        private static void LabelBoundary()
        {
            var source=Project(Primitive());
            var plan=new ProjectPublicationPlan(new string('a',300),source,source);
            Check(plan.Label.Length==300,"300 character label accepted");
            Reject(()=>new ProjectPublicationPlan(new string('a',301),source,source),"publication label bounded before callbacks");
        }
        private static void MissingLabel()
        {
            var source=Project(Primitive());
            Reject(()=>new ProjectPublicationPlan(null,source,source),"null publication label");
            Reject(()=>new ProjectPublicationPlan("",source,source),"empty publication label");
            Reject(()=>new ProjectPublicationPlan(" \t",source,source),"whitespace publication label");
        }
        private static void NullDocuments()
        {
            var source=Project(Primitive());
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new ProjectPublicationPlan("move",null,source),"null original document");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new ProjectPublicationPlan("move",source,null),"null candidate document");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new Workspace().Plan().MatchesBefore(null),"null original match query");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new Workspace().Plan().MatchesAfter(null),"null candidate match query");
        }
        private static void CanonicalCopies()
        {
            var source=Project(Primitive());
            var copy=ProjectPhysicalEdits.Copy(source);
            var one=new ProjectPublicationPlan("move",source,Moved(source));
            var two=new ProjectPublicationPlan("move",copy,Moved(copy));
            Check(one.BeforeFingerprint==two.BeforeFingerprint&&one.AfterFingerprint==two.AfterFingerprint,"strict copied documents produce canonical stable plan identities");
        }
        private static void Description()
        {
            var workspace=new Workspace();
            var receipt=new ProjectDocumentPublisher().Publish(workspace.Plan(),workspace.Read,workspace.Publish);
            string text=receipt.Describe();
            Check(text.Contains("serialized document readback"),"receipt scope is verified document, not generic transaction assertion");
            Check(text.Contains("not rendering"),"receipt does not certify visual success independently of publisher");
            Check(text.Contains("move")&&text.Contains("Applied"),"receipt labels actual operation and outcome");
        }
        private static void SourceUnchanged()
        {
            var source=Project(Primitive());
            string before=source.ToJson();
            var plan=new ProjectPublicationPlan("move",source,Moved(source));
            plan.Before();
            plan.After();
            plan.Reverse("undo");
            Check(source.ToJson()==before,"preparation/getters/reversal do not publish or edit original");
        }
    }
}
