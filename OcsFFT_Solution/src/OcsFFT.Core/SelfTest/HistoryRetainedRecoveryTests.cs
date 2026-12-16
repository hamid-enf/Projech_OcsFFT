using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.HistoryArchiveFixture;

namespace Enf.OcsFFT.Core
{
    internal static class HistoryRetainedRecoveryTests
    {
        public static void Run()
        {
            RemovalRoundTrip();
            RemovalUndo();
            RemovalRedo();
            RemovalReview();
            CarrierRoundTrip();
            CarrierUndo();
            CarrierRedo();
            CarrierReview();
            AdditionUndo();
            AdditionRedo();
            FailedRemovalUndo();
            RemovalCursorMatch();
            MixedNativeRetained();
            SensitiveDeletedRecords();
            CarrierSourceIsolation();
            RestoredBranchAfterRemoval();
            RemovalNetCancellation();
            PhysicalSettingsUnchanged();
            IndependentCarrierSnapshots();
            CarrierFileRoundTrip();
        }
        private static ProjectPublicationJournal Restore(ProjectPublicationJournal journal,Workspace workspace)
        {
            var archive=ProjectHistoryArchive.FromJson(journal.ExportArchive(workspace.Current).ToJson());
            return ProjectPublicationJournal.FromArchive(archive,workspace.Current);
        }
        private static void Remove(ProjectPublicationJournal journal,Workspace workspace)
        {
            journal.Apply("remove retained owner",workspace.Current,p=>ProjectPhysicalEdits.Remove(p,Owner),
                workspace.Read,workspace.Publish).RequireAccepted();
        }
        private static void AddCarrier(ProjectPublicationJournal journal,Workspace workspace)
        {
            journal.Apply("add explicit carrier",workspace.Current,p=>ProjectPhysicalEdits.Replace(p,Owner,
                p.PhysicalParts.Require(Owner).WithCarrier()),workspace.Read,workspace.Publish).RequireAccepted();
        }
        private static void RemovalRoundTrip()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Remove(journal,workspace);
            var archive=ProjectHistoryArchive.FromJson(journal.ExportArchive(workspace.Current).ToJson());
            Check(archive.Current().Graph.Component(Owner)==null,"archive current preserves actual retained owner removal");
            Check(archive.Entries[0].Before().PhysicalParts.Require(Owner)!=null,"undo endpoint retains deleted physical construction");
        }
        private static void RemovalUndo()
        {
            var workspace=new Workspace();
            var original=workspace.Read();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Remove(journal,workspace);
            Restore(journal,workspace).Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,original,"portable removal undo restores original graph, retained construction and placement exactly");
        }
        private static void RemovalRedo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Remove(journal,workspace);
            var removed=workspace.Read();
            journal.Undo(workspace.Read,workspace.Publish);
            Restore(journal,workspace).Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,removed,"portable removal redo removes construction and graph owner together");
        }
        private static void RemovalReview()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Remove(journal,workspace);
            var review=ProjectHistoryReview.Inspect(journal.ExportArchive(workspace.Current),ProjectHistoryDirection.Undo);
            Check(review.Steps[0].Changes.AddedOwners.Count==1,"undo removal review identifies restored graph owner");
            Check(review.ChangedSections.Contains("physicalNetwork"),"undo removal review includes retained construction section");
        }
        private static void CarrierRoundTrip()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            AddCarrier(journal,workspace);
            var archive=ProjectHistoryArchive.FromJson(journal.ExportArchive(workspace.Current).ToJson());
            Check(archive.Current().PhysicalParts.Require(Owner).Carrier!=null,"portable current retains explicit carrier rather than substituting native package");
        }
        private static void CarrierUndo()
        {
            var workspace=new Workspace();
            var original=workspace.Read();
            var journal=new ProjectPublicationJournal(workspace.Current);
            AddCarrier(journal,workspace);
            Restore(journal,workspace).Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,original,"portable carrier undo restores exact original retained construction");
        }
        private static void CarrierRedo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            AddCarrier(journal,workspace);
            var expected=workspace.Read();
            journal.Undo(workspace.Read,workspace.Publish);
            Restore(journal,workspace).Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,expected,"portable carrier redo preserves exact explicit carrier geometry and mapping");
        }
        private static void CarrierReview()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            AddCarrier(journal,workspace);
            var review=ProjectHistoryReview.Inspect(journal.ExportArchive(workspace.Current),ProjectHistoryDirection.Undo);
            Check(review.NetChanges.HasChanges,"carrier edit changes retained physical document records");
            Reject(()=>review.RequireOnlySections(new[] {"placements"}),"carrier addition cannot masquerade as placement-only edit");
        }
        private static void AdditionUndo()
        {
            var workspace=new Workspace();
            var original=workspace.Read();
            var journal=new ProjectPublicationJournal(workspace.Current);
            journal.Apply("add other",workspace.Current,p=>ProjectPhysicalEdits.Add(p,Other,Primitive(),new Placement(-.2,-.2,.03,0),"R2"),workspace.Read,workspace.Publish);
            Restore(journal,workspace).Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,original,"portable add undo removes only added owner without rewriting original part");
        }
        private static void AdditionRedo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            journal.Apply("add other",workspace.Current,p=>ProjectPhysicalEdits.Add(p,Other,Primitive(),new Placement(-.2,-.2,.03,0),"R2"),workspace.Read,workspace.Publish);
            var expected=workspace.Read();
            journal.Undo(workspace.Read,workspace.Publish);
            Restore(journal,workspace).Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,expected,"portable add redo restores actual separate owner and physical construction");
        }
        private static void FailedRemovalUndo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Remove(journal,workspace);
            var restored=Restore(journal,workspace);
            var receipt=restored.Undo(workspace.Read,workspace.Publish,p=>throw new ArgumentException("cannot render restored package"));
            Check(!receipt.Accepted&&restored.UndoCount==1,"refused removal undo retains imported cursor");
            Check(workspace.Current.Graph.Component(Owner)==null,"refused removal undo cannot partially restore graph owner without construction");
        }
        private static void RemovalCursorMatch()
        {
            var workspace=new Workspace();
            var original=workspace.Read();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Remove(journal,workspace);
            var archive=journal.ExportArchive(workspace.Current);
            Reject(()=>ProjectPublicationJournal.FromArchive(archive,original),"pre-removal document not accepted as current post-removal cursor identity");
        }
        private static void MixedNativeRetained()
        {
            var source=MixedBodyFixture.AddRetained(NativeSource(),"retained.far",new Placement(-.2,-.2,.03,0));
            var workspace=new Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Seat(journal,workspace).RequireAccepted();
            var restored=Restore(journal,workspace);
            restored.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,source,"mixed portable native undo keeps unrelated retained original package");
        }
        private static void SensitiveDeletedRecords()
        {
            var workspace=new Workspace();
            workspace.Current.Graph.Component(Owner).Reference="sensitive.deleted.reference";
            var journal=new ProjectPublicationJournal(workspace.Current);
            Remove(journal,workspace);
            var archive=journal.ExportArchive(workspace.Current);
            Check(archive.ToJson().Contains("sensitive.deleted.reference"),"archive intentionally retains deleted endpoint data and must be treated as sensitive");
            Check(archive.Describe().Contains("sensitive project data"),"portable history warns users about full-document sensitivity");
        }
        private static void CarrierSourceIsolation()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            AddCarrier(journal,workspace);
            var archive=journal.ExportArchive(workspace.Current);
            var returned=archive.Current();
            returned.PhysicalParts.Remove(Owner);
            Check(archive.Current().PhysicalParts.Require(Owner).Carrier!=null,"caller cannot remove stored carrier through returned archive current document");
        }
        private static void RestoredBranchAfterRemoval()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Remove(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            var restored=Restore(journal,workspace);
            AddCarrier(restored,workspace);
            Check(restored.RedoCount==0&&workspace.Current.PhysicalParts.Require(Owner).Carrier!=null,"accepted carrier branch abandons imported removal redo only after acknowledgement");
        }
        private static void RemovalNetCancellation()
        {
            var original=Project(Primitive());
            var removed=ProjectPhysicalEdits.Remove(original,Owner);
            var plans=new[] {new ProjectPublicationPlan("remove",original,removed),new ProjectPublicationPlan("restore",removed,original)};
            var archive=new ProjectHistoryArchive(plans,2,2,original);
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo,2);
            Check(!review.NetChanges.HasChanges&&review.AnyIntermediateRuntimeInvalidation,"remove/restore cycle cannot hide intermediate owner deletion from replay review");
            Reject(()=>review.RequireOnlySections(new[] {"placements"}),"net-cancelled owner deletion still requires graph and construction permissions");
        }
        private static void PhysicalSettingsUnchanged()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            var before=workspace.Read();
            AddCarrier(journal,workspace);
            var restored=Restore(journal,workspace);
            restored.Undo(workspace.Read,workspace.Publish);
            Equal(workspace.Current,before,"portable carrier undo retains original physical settings as part of exact document readback");
        }
        private static void IndependentCarrierSnapshots()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            AddCarrier(journal,workspace);
            var archive=journal.ExportArchive(workspace.Current);
            Check(archive.Entries[0].Before().PhysicalParts.Require(Owner).Carrier==null,"before carrier endpoint remains unadapted");
            Check(archive.Entries[0].After().PhysicalParts.Require(Owner).Carrier!=null,"after carrier endpoint retains explicit separate adaptation");
        }
        private static void CarrierFileRoundTrip()
        {
            InDirectory(directory=>
            {
                var workspace=new Workspace();
                var journal=new ProjectPublicationJournal(workspace.Current);
                AddCarrier(journal,workspace);
                var archive=journal.ExportArchive(workspace.Current);
                string path=System.IO.Path.Combine(directory,"carrier-history");
                ProjectHistoryFile.Write(path,archive);
                SameArchive(ProjectHistoryFile.Read(path),archive,"carrier construction file archive roundtrip");
            });
        }
    }
}
