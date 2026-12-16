using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.RecoveryReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RecoveryReadbackBoundaryTests
    {
        public static void Run()
        {
            InitialReadFailure();
            SecondReadFailure();
            TargetReadFailure();
            RollbackReadFailure();
            PostRollbackAlignmentFailure();
            InitialNullRead();
            SecondNullRead();
            TargetNullRead();
            RollbackNullRead();
            FailedPublisherThenReadableRollback();
            CallbackReturnsWithoutPublishing();
            RollbackReturnsWithoutRestoring();
            NoOpSkipsPreflight();
            NoOpStillChecksAuthority();
            NoOpConsentSingleUse();
            SuccessfulReadbackCount();
            RefusedPreflightAlignmentKnown();
            PreflightDriftAlignmentUnknown();
            SeparateFailedAttemptsKeepUndoBaseline();
            TargetFingerprintStableAfterFailure();
            FailureResultScope();
        }
        private static void ReadFailure(int number,ProjectPublicationOutcome expected,string message,bool initialPublishFailure=false)
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnRead=n=>n==number?throw new InvalidOperationException("read "+n+" failed"):ProjectPhysicalEdits.Copy(workspace.Current);
            if(initialPublishFailure) workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("target callback failed");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var result=Publish(fixture.Draft(),workspace);
            Is(result.Receipt,expected,message);
            Check(!result.Accepted&&result.Journal==null,message+" no adoptable tentative journal");
        }
        private static void InitialReadFailure()
        {
            ReadFailure(1,ProjectPublicationOutcome.RefusedBeforePublication,"initial authority read failed");
        }
        private static void SecondReadFailure()
        {
            ReadFailure(2,ProjectPublicationOutcome.RefusedBeforePublication,"post-preflight authority read failed");
        }
        private static void TargetReadFailure()
        {
            ReadFailure(3,ProjectPublicationOutcome.FailedAndRecovered,"target acknowledgement read failed");
        }
        private static void RollbackReadFailure()
        {
            ReadFailure(3,ProjectPublicationOutcome.RecoveryFailed,"rollback acknowledgement read failed after target callback error",true);
        }
        private static void PostRollbackAlignmentFailure()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("target failed");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            workspace.OnRead=n=>n==4?throw new InvalidOperationException("later alignment read failed"):ProjectPhysicalEdits.Copy(workspace.Current);
            var result=Publish(fixture.Draft(),workspace);
            Is(result.Receipt,ProjectPublicationOutcome.FailedAndRecovered,"rollback verified before later independent alignment failure");
            Check(result.WorkspaceAlignmentUnverified&&!result.RequiresAuthoritativeRecovery,"later inability to inspect alignment distinguished from failed rollback receipt");
        }
        private static void NullRead(int number,ProjectPublicationOutcome expected,string message,bool initialPublishFailure=false)
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnRead=n=>n==number?null:ProjectPhysicalEdits.Copy(workspace.Current);
            if(initialPublishFailure) workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("target failed");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var result=Publish(fixture.Draft(),workspace);
            Is(result.Receipt,expected,message);
            Check(result.Journal==null,message+" no returned healthy recovery journal");
        }
        private static void InitialNullRead()
        {
            NullRead(1,ProjectPublicationOutcome.RefusedBeforePublication,"initial readback returned null");
        }
        private static void SecondNullRead()
        {
            NullRead(2,ProjectPublicationOutcome.RefusedBeforePublication,"post-preflight readback returned null");
        }
        private static void TargetNullRead()
        {
            NullRead(3,ProjectPublicationOutcome.FailedAndRecovered,"target readback returned null");
        }
        private static void RollbackNullRead()
        {
            NullRead(3,ProjectPublicationOutcome.RecoveryFailed,"rollback readback returned null",true);
        }
        private static void FailedPublisherThenReadableRollback()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("target failed");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var result=Publish(fixture.Draft(),workspace);
            Check(!result.WorkspaceAlignmentUnverified&&workspace.Reads==4,"verified failed-target rollback followed by known alignment reads");
            Equal(workspace.Current,fixture.Actual,"readable rollback restores full exact actual baseline");
        }
        private static void CallbackReturnsWithoutPublishing()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>{};
            var result=Publish(fixture.Draft(),workspace);
            Is(result.Receipt,ProjectPublicationOutcome.FailedAndRecovered,"no-op target publisher cannot fabricate acknowledgement");
            Check(workspace.Publications==2,"failed target readback still invokes explicit rollback callback");
        }
        private static void RollbackReturnsWithoutRestoring()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1)
                {
                    workspace.Current=ProjectPhysicalEdits.Copy(p);
                    workspace.Current.Title="third unexpected document";
                }
            };
            var result=Publish(fixture.Draft(),workspace);
            Check(result.RequiresAuthoritativeRecovery&&!result.Accepted,"rollback callback return without actual restoration remains unverified failure");
        }
        private static void NoOpSkipsPreflight()
        {
            var fixture=new Three();
            var draft=fixture.Draft(ProjectRecoveryChoice.KeepWorkspace);
            var workspace=new Workspace(fixture.Actual);
            bool preflight=false;
            var result=draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,p=>preflight=true);
            Check(result.Accepted&&!preflight&&workspace.Publications==0,"keep-current no-op performs only authoritative equality check, no scene preparation");
        }
        private static void NoOpStillChecksAuthority()
        {
            var fixture=new Three();
            var draft=fixture.Draft(ProjectRecoveryChoice.KeepWorkspace);
            var workspace=new Workspace(fixture.Actual);
            var approval=Consent(draft,workspace.Current);
            workspace.Current.Title="newer actual after keep consent";
            var result=draft.Publish(approval,workspace.Read,workspace.Publish);
            Check(!result.Accepted&&workspace.Publications==0,"no-op draft cannot bypass stale authority check after consent");
        }
        private static void NoOpConsentSingleUse()
        {
            var fixture=new Three();
            var draft=fixture.Draft(ProjectRecoveryChoice.KeepWorkspace);
            var workspace=new Workspace(fixture.Actual);
            var approval=Consent(draft,workspace.Current);
            draft.Publish(approval,workspace.Read,workspace.Publish);
            Invalid(()=>draft.Publish(approval,workspace.Read,workspace.Publish),"no-change acknowledgement still consumes consent attempt");
        }
        private static void SuccessfulReadbackCount()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            Check(result.Accepted&&workspace.Reads==3&&workspace.Publications==1,"successful recovery uses initial, post-preflight and target readback without duplicate publication");
        }
        private static void RefusedPreflightAlignmentKnown()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var result=draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,p=>throw new ArgumentException("refused"));
            Check(!result.WorkspaceAlignmentUnverified&&!result.RequiresAuthoritativeRecovery,"refused preflight with unchanged readable actual has known alignment");
        }
        private static void PreflightDriftAlignmentUnknown()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var result=draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,p=>workspace.Current.Title="external actual edit");
            Check(result.WorkspaceAlignmentUnverified&&workspace.Publications==0,"preflight drift flagged without overwriting unowned newer document");
        }
        private static void SeparateFailedAttemptsKeepUndoBaseline()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            for(int index=0;index<2;index++)
            {
                var refused=draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,p=>throw new ArgumentException("refused"));
                Check(!refused.Accepted&&refused.Journal==null,"failed speculative attempt creates no accepted recovery timeline "+index);
            }
            var accepted=Publish(draft,workspace);
            Equal(accepted.Journal.ReviewUndo().After(),fixture.Actual,"later successful attempt still retains original actual, not a failed speculative target");
        }
        private static void TargetFingerprintStableAfterFailure()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            string fingerprint=draft.TargetFingerprint;
            var workspace=new Workspace(fixture.Actual);
            draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,p=>throw new ArgumentException("scene refuses"));
            Check(draft.TargetFingerprint==fingerprint,"failure receipt never mutates frozen target or conflict evidence");
        }
        private static void FailureResultScope()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var result=draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,p=>throw new ArgumentException("scene refuses"));
            Check(result.Receipt.Describe().Contains("serialized document readback only"),"failed recovery report does not imply WPF/runtime atomicity");
        }
    }
}
