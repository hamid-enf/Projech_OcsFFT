using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.RecoveryReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RecoveryStateOwnershipTests
    {
        public static void Run()
        {
            SavedStateWorkspaceOnly();
            SavedStateDiverged();
            SavedStateConverged();
            ModelVersionsWorkspaceOnly();
            StateLossRequiresConsent();
            RecoverStateData();
            UndoRestoresActualState();
            StateDoesNotMintAcceptance();
            InstrumentWorkspaceOnly();
            InstrumentConvergence();
            InstrumentLossRequiresConsent();
            UndoRestoresActualLayout();
            ProbeLoadingWorkspaceOnly();
            AmbientDivergence();
            NativeValueConflict();
            NativeValueRecovery();
            NativeValueUndo();
            NativeValueDoesNotChangeOwnerRecord();
            ValuePolicyNotGraphPreservation();
            NoLossRefusesStateErasure();
            PresentationChangesStillNeedFreshReceipt();
        }
        private static void State(LabProject project,double value)
        {
            project.State=new StateSnapshot();
            project.State.Set(new StateVariableId("saved.voltage"),value);
        }
        private static void Value(LabProject project,double resistance)
        {
            project.Values.TryGet(Owner,out var previous);
            project.Values.Set(Owner,new PartValue(ParameterSpec.Exact("R","ohm",resistance,CoupledBoundaryFixture.Evidence),
                previous.Source,previous.SeriesResistance,previous.Passive,previous.SourceDefinition,
                previous.Junction,previous.Magnetic,previous.Potentiometer));
        }
        private static void SavedStateWorkspaceOnly()
        {
            var fixture=new Three();
            State(fixture.Actual,.5);
            var review=fixture.Review();
            Disposition(Section(review,"state"),ProjectConflictDisposition.WorkspaceOnly,"newer saved actual state record");
            Check(Section(review,"state").SectionKind==ProjectDocumentSectionKind.SavedRuntimeState,"saved state classified separately from accepted runtime ownership");
        }
        private static void SavedStateDiverged()
        {
            var source=Project(Primitive());
            State(source,.1);
            var proposed=ProjectPhysicalEdits.Copy(source);
            var actual=ProjectPhysicalEdits.Copy(source);
            State(proposed,.2); State(actual,.3);
            var review=ProjectDocumentConflictReview.Inspect(source,proposed,actual);
            Disposition(Section(review,"state"),ProjectConflictDisposition.Diverged,"saved state values differ on both sides");
        }
        private static void SavedStateConverged()
        {
            var source=Project(Primitive());
            State(source,.1);
            var changed=ProjectPhysicalEdits.Copy(source);
            State(changed,.2);
            var review=ProjectDocumentConflictReview.Inspect(source,changed,changed);
            Disposition(Section(review,"state"),ProjectConflictDisposition.Converged,"equal changed saved state converges as document data only");
        }
        private static void ModelVersionsWorkspaceOnly()
        {
            var fixture=new Three();
            fixture.Actual.State=new StateSnapshot();
            fixture.Actual.State.ModelVersions["custom.model"]=4;
            var review=fixture.Review();
            Disposition(Section(review,"modelVersions"),ProjectConflictDisposition.WorkspaceOnly,"newer saved model version record");
            Check(Section(review,"modelVersions").SectionKind==ProjectDocumentSectionKind.ModelCompatibility,"model compatibility record not mislabeled scalar electrical parameter");
        }
        private static void StateLossRequiresConsent()
        {
            var fixture=new Three();
            State(fixture.Actual,.5);
            var draft=fixture.Draft();
            Check(draft.WorkspaceEditsReplaced.Contains("state"),"erasing newer saved state included in overwrite consent");
            Reject(()=>draft.Approve(fixture.Actual,new[] {"title"}),"metadata-only consent cannot erase saved state silently");
        }
        private static void RecoverStateData()
        {
            var fixture=new Three();
            State(fixture.Proposed,.2); State(fixture.Actual,.3);
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            Check(result.Accepted&&workspace.Current.State.TryGet(new StateVariableId("saved.voltage"),out double value)&&value==.2,"whole-target recovery preserves explicitly chosen saved document state");
        }
        private static void UndoRestoresActualState()
        {
            var fixture=new Three();
            State(fixture.Proposed,.2); State(fixture.Actual,.3);
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,fixture.Actual,"recovery undo restores newer actual saved state and all metadata exactly");
        }
        private static void StateDoesNotMintAcceptance()
        {
            var fixture=new Three();
            State(fixture.Proposed,.2);
            var draft=fixture.Draft();
            Check(draft.Describe().Contains("No solver trajectory"),"saved data recovery explicitly distinct from accepted solver trajectory");
            Check(draft.Changes.RequiresFreshRuntimeAcceptance,"chosen saved state cannot reuse an unrelated accepted runtime record");
        }
        private static void InstrumentWorkspaceOnly()
        {
            var fixture=new Three();
            Check(fixture.Actual.InstrumentLayout.TryPlace("$scope",-.145,.4),"authored actual scope layout valid");
            Disposition(Section(fixture.Review(),"instrumentLayout"),ProjectConflictDisposition.WorkspaceOnly,"newer actual instrument layout");
        }
        private static void InstrumentConvergence()
        {
            var source=Project(Primitive());
            var target=ProjectPhysicalEdits.Copy(source);
            Check(target.InstrumentLayout.TryPlace("$scope",-.145,.4),"authored converged scope layout valid");
            var review=ProjectDocumentConflictReview.Inspect(source,target,target);
            Disposition(Section(review,"instrumentLayout"),ProjectConflictDisposition.Converged,"equal changed instrument layout");
        }
        private static void InstrumentLossRequiresConsent()
        {
            var fixture=new Three();
            Check(fixture.Actual.InstrumentLayout.TryPlace("$scope",-.145,.4),"authored new actual instrument layout valid");
            var draft=fixture.Draft();
            Reject(()=>draft.Approve(fixture.Actual,new[] {"title"}),"newer instrument layout cannot be erased by title-only consent");
        }
        private static void UndoRestoresActualLayout()
        {
            var fixture=new Three();
            Check(fixture.Actual.InstrumentLayout.TryPlace("$scope",-.145,.4),"authored actual layout for undo valid");
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,fixture.Actual,"recovery undo restores original actual bench presentation layout as document owner");
        }
        private static void ProbeLoadingWorkspaceOnly()
        {
            var fixture=new Three();
            fixture.Actual.ProbeLoading="RealisticButExcluded";
            Disposition(Section(fixture.Review(),"probeLoading"),ProjectConflictDisposition.WorkspaceOnly,"newer measurement loading policy");
        }
        private static void AmbientDivergence()
        {
            var fixture=new Three();
            fixture.Proposed.AmbientCelsius=35;
            fixture.Actual.AmbientCelsius=40;
            Disposition(Section(fixture.Review(),"ambientCelsius"),ProjectConflictDisposition.Diverged,"different proposed and actual physical ambient");
        }
        private static void NativeValueConflict()
        {
            var source=NativeSource();
            var proposed=ProjectPhysicalEdits.Copy(source);
            var actual=ProjectPhysicalEdits.Copy(source);
            Value(proposed,2200); Value(actual,3300);
            var review=ProjectDocumentConflictReview.Inspect(source,proposed,actual);
            Disposition(Detail(review,"values",Owner.Value),ProjectConflictDisposition.Diverged,"different configured values for same native owner");
        }
        private static void NativeValueRecovery()
        {
            var source=NativeSource();
            var proposed=ProjectPhysicalEdits.Copy(source);
            var actual=ProjectPhysicalEdits.Copy(source);
            Value(proposed,2200); Value(actual,3300);
            var workspace=new Workspace(actual);
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,proposed,actual),ProjectRecoveryChoice.UseProposal);
            Publish(draft,workspace);
            Equal(workspace.Current,proposed,"recovery preserves exact attributed target value rather than applying numeric-only patch");
        }
        private static void NativeValueUndo()
        {
            var source=NativeSource();
            var proposed=ProjectPhysicalEdits.Copy(source);
            var actual=ProjectPhysicalEdits.Copy(source);
            Value(proposed,2200); Value(actual,3300);
            var workspace=new Workspace(actual);
            var result=Publish(ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,proposed,actual),ProjectRecoveryChoice.UseProposal),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,actual,"value recovery undo restores actual value and provenance without regenerating defaults");
        }
        private static void NativeValueDoesNotChangeOwnerRecord()
        {
            var source=NativeSource();
            var proposed=ProjectPhysicalEdits.Copy(source);
            Value(proposed,2200);
            var review=ProjectDocumentConflictReview.Inspect(source,proposed,source);
            Check(!review.Details.Any(r=>r.Section=="components"),"changing configured native value does not fabricate a graph component identity change");
        }
        private static void ValuePolicyNotGraphPreservation()
        {
            var source=NativeSource();
            var proposed=ProjectPhysicalEdits.Copy(source);
            Value(proposed,2200);
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,proposed,source),ProjectRecoveryChoice.UseProposal);
            new ProjectRecoveryPolicy(preserveExistingComponentRecords:true).RequireAllowed(draft);
            Reject(()=>new ProjectRecoveryPolicy(new[] {"components"}).RequireAllowed(draft),"preserving graph record does not grant permission to alter separate electrical values");
        }
        private static void NoLossRefusesStateErasure()
        {
            var fixture=new Three();
            State(fixture.Actual,.3);
            var draft=fixture.Draft();
            Invalid(()=>ProjectRecoveryPolicy.NoWorkspaceEditLoss.RequireAllowed(draft),"no-loss guard includes saved state rather than only graph edits");
        }
        private static void PresentationChangesStillNeedFreshReceipt()
        {
            var source=Project(Primitive());
            var proposed=ProjectPhysicalEdits.Copy(source);
            Check(proposed.InstrumentLayout.TryPlace("$scope",-.145,.4),"authored presentation target valid");
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,proposed,source),ProjectRecoveryChoice.UseProposal);
            Check(draft.Changes.RequiresFreshRuntimeAcceptance,"conservative document acceptance policy does not silently exempt presentation-only changes");
        }
    }
}
