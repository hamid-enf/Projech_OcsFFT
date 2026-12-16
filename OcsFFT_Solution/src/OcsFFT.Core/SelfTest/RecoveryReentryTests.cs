using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.RecoveryReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RecoveryReentryTests
    {
        public static void Run()
        {
            ApproveInsideReadback();
            ApproveInsidePreflight();
            ApproveInsidePublish();
            ApproveInsideRollback();
            PublishInsideReadback();
            PublishInsidePreflight();
            PublishInsidePublish();
            PublishInsideRollback();
            RecursiveRefusalDoesNotConsumeSecond();
            UnhandledRecursivePreflightRefused();
            UnhandledRecursivePublishRecovered();
            SnapshotReadsDuringPublication();
            PolicyInspectionDuringPublication();
            ApprovalFailureClearsNoState();
            BusyFlagsDuringReadback();
            AlignmentFailureIsNotVerifiedRollback();
            FailedReadbackAlignmentUnverified();
            VerifiedRollbackAlignmentKnown();
        }
        private static void ApproveInsideReadback()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnRead=n=>
            {
                Invalid(()=>Consent(draft,workspace.Current),"cannot approve same draft during authoritative readback");
                return ProjectPhysicalEdits.Copy(workspace.Current);
            };
            Check(Publish(draft,workspace).Accepted,"handled readback approval reentry refusal preserves outer recovery");
        }
        private static void ApproveInsidePreflight()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var result=draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,p=>
                Invalid(()=>Consent(draft,workspace.Current),"preflight cannot create new recovery consent while outer attempt unacknowledged"));
            Check(result.Accepted,"handled preflight approval refusal does not poison outer attempt");
        }
        private static void ApproveInsidePublish()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>
            {
                Invalid(()=>Consent(draft,workspace.Current),"publication callback cannot create consent for in-flight draft");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Check(Publish(draft,workspace).Accepted,"handled publication approval refusal leaves one acknowledged outer operation");
        }
        private static void ApproveInsideRollback()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("scene failure");
                Invalid(()=>Consent(draft,workspace.Current),"rollback callback cannot create new recovery consent");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Is(Publish(draft,workspace).Receipt,ProjectPublicationOutcome.FailedAndRecovered,"handled rollback approval recursion");
        }
        private static void PublishInsideReadback()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var outer=Consent(draft,workspace.Current);
            var inner=Consent(draft,workspace.Current);
            workspace.OnRead=n=>
            {
                Invalid(()=>draft.Publish(inner,workspace.Read,workspace.Publish),"readback cannot recursively recover same draft");
                return ProjectPhysicalEdits.Copy(workspace.Current);
            };
            Check(draft.Publish(outer,workspace.Read,workspace.Publish).Accepted,"handled recursive readback publication refusal");
        }
        private static void PublishInsidePreflight()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var outer=Consent(draft,workspace.Current);
            var inner=Consent(draft,workspace.Current);
            var result=draft.Publish(outer,workspace.Read,workspace.Publish,p=>
                Invalid(()=>draft.Publish(inner,workspace.Read,workspace.Publish),"preflight cannot recursively publish same draft"));
            Check(result.Accepted&&workspace.Publications==1,"preflight recursion refusal prevents duplicate publication");
        }
        private static void PublishInsidePublish()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var inner=Consent(draft,workspace.Current);
            workspace.OnPublish=(p,n)=>
            {
                Invalid(()=>draft.Publish(inner,workspace.Read,workspace.Publish),"authoritative callback cannot recursively publish same draft");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Check(Publish(draft,workspace).Accepted&&workspace.Publications==1,"publication recursion refused before nested callback invocation");
        }
        private static void PublishInsideRollback()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var inner=Consent(draft,workspace.Current);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("outer scene failure");
                Invalid(()=>draft.Publish(inner,workspace.Read,workspace.Publish),"rollback cannot recursively publish same draft");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Is(Publish(draft,workspace).Receipt,ProjectPublicationOutcome.FailedAndRecovered,"handled rollback publication recursion");
            Check(!inner.Consumed,"recursive refusal does not burn unused inner consent");
        }
        private static void RecursiveRefusalDoesNotConsumeSecond()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var first=Consent(draft,workspace.Current);
            var second=Consent(draft,workspace.Current);
            draft.Publish(first,workspace.Read,workspace.Publish,p=>
            {
                Invalid(()=>draft.Publish(second,workspace.Read,workspace.Publish),"same draft nested attempt refused");
                throw new ArgumentException("outer preflight refused");
            });
            Check(!second.Consumed&&draft.Publish(second,workspace.Read,workspace.Publish).Accepted,"unused preapproved second token remains usable only if actual document still matches");
        }
        private static void UnhandledRecursivePreflightRefused()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var inner=Consent(draft,workspace.Current);
            var result=draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,
                p=>draft.Publish(inner,workspace.Read,workspace.Publish));
            Is(result.Receipt,ProjectPublicationOutcome.RefusedBeforePublication,"unhandled recursive preflight refusal");
            Check(workspace.Publications==0&&!draft.IsPublishing,"recursive preflight error publishes nothing and clears busy flag");
        }
        private static void UnhandledRecursivePublishRecovered()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var inner=Consent(draft,workspace.Current);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) draft.Publish(inner,workspace.Read,workspace.Publish);
                else workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Is(Publish(draft,workspace).Receipt,ProjectPublicationOutcome.FailedAndRecovered,"unhandled callback recursion triggers verified rollback");
            Equal(workspace.Current,fixture.Actual,"rollback preserves actual workspace after recursive callback failure");
        }
        private static void SnapshotReadsDuringPublication()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>
            {
                Equal(draft.Before(),fixture.Actual,"read-only before snapshot remains available while publishing");
                Equal(draft.Target(),fixture.Proposed,"read-only target snapshot remains available while publishing");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Check(Publish(draft,workspace).Accepted,"nonmutating snapshot access does not trigger false recursive refusal");
        }
        private static void PolicyInspectionDuringPublication()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>
            {
                ProjectRecoveryPolicy.WholeDocument.RequireAllowed(draft);
                Check(draft.Describe().Contains("one publication attempt"),"read-only scope report available during callback");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Check(Publish(draft,workspace).Accepted,"read-only policy inspection does not modify recovery lifecycle");
        }
        private static void ApprovalFailureClearsNoState()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            Reject(()=>draft.Approve(fixture.Actual,Array.Empty<string>()),"insufficient consent refused");
            Check(!draft.IsPublishing,"invalid approval does not enter publication lifecycle");
            Check(Consent(draft,fixture.Actual)!=null,"fresh correct consent possible after invalid list refusal");
        }
        private static void BusyFlagsDuringReadback()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnRead=n=>
            {
                Check(draft.IsPublishing,"busy flag covers initial and final readback, not only publication callback");
                return ProjectPhysicalEdits.Copy(workspace.Current);
            };
            Check(Publish(draft,workspace).Accepted,"readback busy scope remains active through exact acknowledgement");
        }
        private static void AlignmentFailureIsNotVerifiedRollback()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var approval=Consent(draft,workspace.Current);
            workspace.Current.Title="external drift";
            var result=draft.Publish(approval,workspace.Read,workspace.Publish);
            Check(result.WorkspaceAlignmentUnverified&&!result.RequiresAuthoritativeRecovery,"pre-publication drift distinguished from attempted rollback failure");
        }
        private static void FailedReadbackAlignmentUnverified()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var result=draft.Publish(Consent(draft,fixture.Actual),()=>throw new InvalidOperationException("readback unavailable"),p=>{});
            Check(result.WorkspaceAlignmentUnverified,"unreadable authority cannot claim reviewed-current alignment after refusal");
        }
        private static void VerifiedRollbackAlignmentKnown()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("first fails");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var result=Publish(fixture.Draft(),workspace);
            Check(!result.WorkspaceAlignmentUnverified&&!result.RequiresAuthoritativeRecovery,"verified exact actual rollback distinguishes known alignment from failed recovery");
        }
    }
}
