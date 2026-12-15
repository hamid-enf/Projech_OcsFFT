using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PublicationFailureTests
    {
        public static void Run()
        {
            SuccessRequiresReadback();
            NoChangeDoesNotPublish();
            StaleSourceDoesNotPublish();
            PreflightFailureDoesNotPublish();
            PreflightReceivesCopy();
            CallbackThrowsBeforeMutation();
            CallbackThrowsAfterMutation();
            CallbackReturnsWithoutPublishing();
            CallbackPublishesWrongDocument();
            CallbackMutatesDeliveredDocument();
            RecoveryThrows();
            RecoveryLies();
            ReadbackFailsInitially();
            ReadbackFailsAfterPublish();
            ReadbackFailsDuringRecovery();
            PublisherReusableAfterFailure();
            NullCallbacks();
            ReentrantPublication();
        }
        private static void SuccessRequiresReadback()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            var publisher=new ProjectDocumentPublisher();
            var receipt=publisher.Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.Applied,"successful exact publication");
            Check(workspace.Publications==1&&workspace.Reads==3,"before, post-preflight and after readbacks performed");
            Check(receipt.PublicationAttempted&&!receipt.RecoveryAttempted,"success does not perform rollback");
            Check(plan.MatchesAfter(workspace.Current),"successful authoritative target exact");
            Check(!publisher.IsPublishing,"publisher releases guard after success");
        }
        private static void NoChangeDoesNotPublish()
        {
            var workspace=new Workspace();
            var plan=new ProjectPublicationPlan("no-op",workspace.Current,workspace.Current);
            int preflights=0;
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish,p=>preflights++);
            Is(receipt,ProjectPublicationOutcome.NoChange,"no-op publication");
            Check(workspace.Publications==0&&preflights==0,"no-op does not invalidate scene or solver through callback");
            Check(!receipt.PublicationAttempted&&!receipt.RecoveryAttempted,"no-op has no publication effects");
        }
        private static void StaleSourceDoesNotPublish()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            workspace.Current=Moved(workspace.Current,.02);
            var newer=ProjectPhysicalEdits.Copy(workspace.Current);
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"stale source");
            Check(workspace.Publications==0,"stale plan neither publishes old target nor rolls back newer work");
            Equal(workspace.Current,newer,"stale refusal preserves newer document");
            Invalid(receipt.RequireAccepted,"stale receipt cannot pass accepted gate");
        }
        private static void PreflightFailureDoesNotPublish()
        {
            var workspace=new Workspace();
            var before=workspace.Read();
            var receipt=new ProjectDocumentPublisher().Publish(workspace.Plan(),workspace.Read,workspace.Publish,
                p=>throw new InvalidOperationException("mesh allocation refused"));
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"preflight rejection");
            Check(workspace.Publications==0&&!receipt.PublicationAttempted,"preflight rejection never adopts candidate");
            Check(receipt.Failure.Contains("mesh allocation"),"preflight diagnostic retained");
            Equal(workspace.Current,before,"preflight rejection original document unchanged");
        }
        private static void PreflightReceivesCopy()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish,
                p=>p.Graph.Component(Owner).Reference="mutated preflight copy");
            Is(receipt,ProjectPublicationOutcome.Applied,"isolated preflight snapshot");
            Check(plan.MatchesAfter(workspace.Current),"mutating preflight copy does not alter proposed authoritative target");
            Check(workspace.Current.Graph.Component(Owner).Reference!="mutated preflight copy","preflight mutation is not accidentally published");
        }
        private static void CallbackThrowsBeforeMutation()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("publish refused");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.FailedAndRecovered,"callback failure before mutation");
            Check(workspace.Publications==2&&receipt.RecoveryAttempted,"explicit recovery verified even if callback failed early");
            Check(plan.MatchesBefore(workspace.Current),"original restored after early failure");
        }
        private static void CallbackThrowsAfterMutation()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==1) throw new InvalidOperationException("scene refused after assignment");
            };
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.FailedAndRecovered,"failure after authoritative replacement");
            Check(plan.MatchesBefore(workspace.Current),"partial document replacement restored exactly");
            Check(receipt.Failure.Contains("after assignment"),"publication failure detail not replaced by recovery success");
        }
        private static void CallbackReturnsWithoutPublishing()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            workspace.OnPublish=(p,n)=> { if(n>1) workspace.Current=ProjectPhysicalEdits.Copy(p); };
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.FailedAndRecovered,"silent publisher refusal");
            Check(receipt.Failure.Contains("exact proposed"),"readback catches swallowed scene/adoption error");
            Check(plan.MatchesBefore(workspace.Current),"silent failure still leaves verified original document");
        }
        private static void CallbackPublishesWrongDocument()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            workspace.OnPublish=(p,n)=>workspace.Current=n==1?Moved(p,.02):ProjectPhysicalEdits.Copy(p);
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.FailedAndRecovered,"wrong authoritative target");
            Check(plan.MatchesBefore(workspace.Current),"wrong target not acknowledged as accepted publication");
        }
        private static void CallbackMutatesDeliveredDocument()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) p.Graph.Component(Owner).Reference="unexpected replacement";
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.FailedAndRecovered,"callback mutation differs from frozen expected target");
            Check(plan.MatchesBefore(workspace.Current),"callback cannot rewrite expected target snapshot to conceal mismatch");
        }
        private static void RecoveryThrows()
        {
            var workspace=new Workspace();
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException(n==1?"publication error":"recovery error");
            var receipt=new ProjectDocumentPublisher().Publish(workspace.Plan(),workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.RecoveryFailed,"double failure");
            Check(receipt.Failure=="publication error"&&receipt.RecoveryFailure=="recovery error","both errors retained separately");
            Check(receipt.Describe().Contains("Stop editing"),"double failure requires explicit intervention");
            Invalid(receipt.RequireAccepted,"double failure is not accepted");
        }
        private static void RecoveryLies()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) { workspace.Current=ProjectPhysicalEdits.Copy(p); throw new InvalidOperationException("scene"); }
            };
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.RecoveryFailed,"recovery callback returned without restoring original");
            Check(receipt.RecoveryFailure.Contains("readback differs"),"lying recovery detected by independent authoritative readback");
            Check(plan.MatchesAfter(workspace.Current),"test confirms candidate remained after failed recovery, not original");
        }
        private static void ReadbackFailsInitially()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            workspace.OnRead=n=>throw new InvalidOperationException("snapshot unavailable");
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"initial readback failure");
            Check(workspace.Publications==0,"cannot overwrite document when initial authoritative state cannot be read");
        }
        private static void ReadbackFailsAfterPublish()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            workspace.OnRead=n=>n==3?throw new InvalidOperationException("post-publish snapshot failed"):ProjectPhysicalEdits.Copy(workspace.Current);
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.FailedAndRecovered,"post-publication read failure");
            Check(plan.MatchesBefore(workspace.Current),"cannot certify target readback so verified original restored");
        }
        private static void ReadbackFailsDuringRecovery()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==1) throw new InvalidOperationException("publication");
            };
            workspace.OnRead=n=>n==3?throw new InvalidOperationException("recovery snapshot failed"):ProjectPhysicalEdits.Copy(workspace.Current);
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.RecoveryFailed,"unverifiable recovery cannot claim success");
            Check(receipt.RecoveryFailure.Contains("recovery snapshot"),"recovery readback failure preserved");
        }
        private static void PublisherReusableAfterFailure()
        {
            var workspace=new Workspace();
            var publisher=new ProjectDocumentPublisher();
            var plan=workspace.Plan();
            var failed=publisher.Publish(plan,workspace.Read,workspace.Publish,p=>throw new ArgumentException("preflight"));
            Check(!publisher.IsPublishing&&!failed.Accepted,"exception path releases busy guard");
            Is(publisher.Publish(plan,workspace.Read,workspace.Publish),ProjectPublicationOutcome.Applied,"retry through new explicit publication");
        }
        private static void NullCallbacks()
        {
            var workspace=new Workspace();
            var publisher=new ProjectDocumentPublisher();
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>publisher.Publish(null,workspace.Read,workspace.Publish),"missing publication plan");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>publisher.Publish(workspace.Plan(),null,workspace.Publish),"missing authoritative readback");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>publisher.Publish(workspace.Plan(),workspace.Read,null),"missing publisher");
            Check(!publisher.IsPublishing,"argument validation does not enter busy state");
        }
        private static void ReentrantPublication()
        {
            var workspace=new Workspace();
            var publisher=new ProjectDocumentPublisher();
            var plan=workspace.Plan();
            var receipt=publisher.Publish(plan,workspace.Read,workspace.Publish,p=>
                Invalid(()=>publisher.Publish(plan,workspace.Read,workspace.Publish),"recursive publisher refused during preflight"));
            Is(receipt,ProjectPublicationOutcome.Applied,"outer publisher unaffected by handled recursive refusal");
            Check(!publisher.IsPublishing,"reentrant refusal does not leave outer guard stuck");
        }
    }
}
