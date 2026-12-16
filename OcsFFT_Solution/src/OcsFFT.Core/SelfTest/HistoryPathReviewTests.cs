using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.HistoryArchiveFixture;

namespace Enf.OcsFFT.Core
{
    internal static class HistoryPathReviewTests
    {
        public static void Run()
        {
            SingleUndo();
            SingleRedo();
            FullUndo();
            FullRedo();
            PartialUndo();
            PartialRedo();
            NullArchive();
            InvalidDirection();
            ZeroCount();
            NegativeCount();
            ExcessUndoCount();
            ExcessRedoCount();
            EmptyUndo();
            EmptyRedo();
            BeforeCopy();
            TargetCopy();
            ReadOnlySteps();
            CorrectOrdinals();
            UndoIndexOrder();
            RedoIndexOrder();
            ConsecutiveFingerprints();
            ExactCurrentMatch();
            MetadataDrift();
            NoArchiveMutation();
            NoJournalMutation();
            NetCancellation();
            NetPlacementContract();
            ReportScope();
            CsvHeader();
            CsvRows();
            CsvLabelEscaping();
            CsvFormulaProtection();
            CsvWhitespaceFormulaProtection();
            CsvCultureIndependence();
            LongUndoLabel();
            FingerprintsMatchRealReplay();
        }
        private static void SingleUndo()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo);
            Check(review.StartCursor==2&&review.TargetCursor==1,"single undo review cursors");
            Check(review.Steps.Count==1&&review.Steps[0].EntryIndex==1,"single undo review selects previous entry");
            Equal(review.Target(),archive.Entries[1].Before(),"single undo review target exact");
        }
        private static void SingleRedo()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Redo);
            Check(review.StartCursor==2&&review.TargetCursor==3,"single redo review cursors");
            Check(review.Steps[0].EntryIndex==2,"single redo review selects next entry");
            Equal(review.Target(),archive.Entries[2].After(),"single redo review target exact");
        }
        private static void FullUndo()
        {
            var archive=FilledArchive(5,0);
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo,5);
            Check(review.TargetCursor==0&&review.Steps.Count==5,"full undo review stops at retained origin");
            Equal(review.Target(),archive.Entries[0].Before(),"full undo target oldest before");
        }
        private static void FullRedo()
        {
            var archive=FilledArchive(5,5);
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Redo,5);
            Check(review.TargetCursor==5&&review.Steps.Count==5,"full redo review stops at last retained target");
            Equal(review.Target(),archive.Entries[4].After(),"full redo target last after");
        }
        private static void PartialUndo()
        {
            var archive=FilledArchive(5,0);
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo,2);
            Equal(review.Target(),archive.Entries[2].After(),"partial undo stops before older unselected entries");
            Check(review.ArchiveRevision==archive.Revision,"review records source archive generation");
        }
        private static void PartialRedo()
        {
            var archive=FilledArchive(5,5);
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Redo,2);
            Equal(review.Target(),archive.Entries[1].After(),"partial redo stops before newer unselected entries");
        }
        private static void NullArchive()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectHistoryReview.Inspect(null,ProjectHistoryDirection.Undo),"path review requires archive");
        }
        private static void InvalidDirection()
        {
            Reject(()=>ProjectHistoryReview.Inspect(FilledArchive(),(ProjectHistoryDirection)99),"unknown direction cannot default to redo");
        }
        private static void ZeroCount()
        {
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo,0),"empty review selection refused explicitly");
        }
        private static void NegativeCount()
        {
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo,-1),"negative path count refused");
        }
        private static void ExcessUndoCount()
        {
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo,3),"undo review cannot pass current cursor");
        }
        private static void ExcessRedoCount()
        {
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Redo,2),"redo review cannot pass retained suffix");
        }
        private static void EmptyUndo()
        {
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>ProjectHistoryReview.Inspect(EmptyArchive(),ProjectHistoryDirection.Undo),"empty timeline has no invented undo path");
        }
        private static void EmptyRedo()
        {
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>ProjectHistoryReview.Inspect(EmptyArchive(),ProjectHistoryDirection.Redo),"empty timeline has no invented redo path");
        }
        private static void BeforeCopy()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo);
            var before=review.Before();
            before.Title="changed outside";
            Check(review.Before().Title!="changed outside","path start document detached on access");
        }
        private static void TargetCopy()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo);
            var target=review.Target();
            target.Placements.Set(Owner,new Placement(-.2,-.2,.03,0));
            Check(review.Target().Placements.TryGet(Owner,out var pose)&&pose.X>0,"path target document detached on access");
        }
        private static void ReadOnlySteps()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo);
            var list=(IList<ProjectHistoryReviewStep>)review.Steps;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>list.Clear(),"path steps immutable");
        }
        private static void CorrectOrdinals()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(4,0),ProjectHistoryDirection.Undo,4);
            for(int index=0;index<4;index++)
                Check(review.Steps[index].Ordinal==index+1,"review ordinals one-based in replay order "+index);
        }
        private static void UndoIndexOrder()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(4,0),ProjectHistoryDirection.Undo,4);
            for(int index=0;index<4;index++)
                Check(review.Steps[index].EntryIndex==3-index,"undo index decreases in selected chain "+index);
        }
        private static void RedoIndexOrder()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(4,4),ProjectHistoryDirection.Redo,4);
            for(int index=0;index<4;index++)
                Check(review.Steps[index].EntryIndex==index,"redo index increases in selected chain "+index);
        }
        private static void ConsecutiveFingerprints()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(4,0),ProjectHistoryDirection.Undo,4);
            Check(review.BeforeFingerprint==review.Steps[0].BeforeFingerprint,"path start fingerprint matches first replay precondition");
            for(int index=1;index<4;index++)
                Check(review.Steps[index-1].AfterFingerprint==review.Steps[index].BeforeFingerprint,"review consecutive fingerprint continuity "+index);
            Check(review.AfterFingerprint==review.Steps[3].AfterFingerprint,"path final fingerprint matches last replay result");
        }
        private static void ExactCurrentMatch()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo);
            Check(review.MatchesCurrent(archive.Current()),"path review can match exact current authority");
        }
        private static void MetadataDrift()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo);
            var current=archive.Current();
            current.Title="changed metadata";
            Check(!review.MatchesCurrent(current),"path review match includes metadata, not only graph or placement");
        }
        private static void NoArchiveMutation()
        {
            var archive=FilledArchive();
            string text=archive.ToJson();
            ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo,2).Describe();
            Check(archive.ToJson()==text,"path inspection cannot advance archive cursor");
        }
        private static void NoJournalMutation()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            var receipt=journal.LastReceipt;
            long revision=journal.Revision;
            ProjectHistoryReview.Inspect(journal.ExportArchive(workspace.Current),ProjectHistoryDirection.Undo).StepCsv();
            Check(journal.Revision==revision&&journal.LastReceipt==receipt&&journal.UndoCount==1,"inspection creates no new acknowledged journal operation");
        }
        private static void NetCancellation()
        {
            var original=Project(Primitive());
            var middle=Moved(original);
            var plans=new[] {new ProjectPublicationPlan("move",original,middle),new ProjectPublicationPlan("return",middle,original)};
            var archive=new ProjectHistoryArchive(plans,2,2,original);
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo,2);
            Check(!review.NetChanges.HasChanges,"opposing edit path may have zero net document difference");
            Check(review.AnyIntermediateRuntimeInvalidation,"zero net difference must not hide intermediate runtime invalidation");
            Check(review.Steps.Count==2&&review.Steps[0].Changes.HasChanges&&review.Steps[1].Changes.HasChanges,"all intermediate changes remain inspectable after net cancellation");
        }
        private static void NetPlacementContract()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(4,0),ProjectHistoryDirection.Undo,4);
            review.NetChanges.RequireOnlySections(new[] {"placements"});
            Check(review.NetChanges.OnlyPlacementRecordsChanged,"review reports actual endpoint section contract");
        }
        private static void ReportScope()
        {
            string report=ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo).Describe();
            Check(report.Contains("No document was published"),"path report not an acknowledgement");
            Check(report.Contains("empty net endpoint difference"),"path report warns about cancellation semantics");
        }
        private static void CsvHeader()
        {
            string csv=ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo).StepCsv();
            Check(csv.StartsWith("ordinal,entry_index,direction,label,before_sha256,after_sha256,changed_sections,runtime_invalidation_required"),"review CSV explicit stable schema");
        }
        private static void CsvRows()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(4,0),ProjectHistoryDirection.Undo,4);
            string[] rows=review.StepCsv().Split(new[] {'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            Check(rows.Length==5,"review CSV one header plus one row per replay operation");
            Check(rows[1].StartsWith("1,3,")&&rows[4].StartsWith("4,0,"),"CSV ordinals and indices preserve undo replay order");
        }
        private static ProjectHistoryReview LabelReview(string label)
        {
            var source=Project(Primitive());
            var plan=new ProjectPublicationPlan(label,source,Moved(source));
            return ProjectHistoryReview.Inspect(new ProjectHistoryArchive(new[] {plan},0,1,source),ProjectHistoryDirection.Redo);
        }
        private static void CsvLabelEscaping()
        {
            var review=LabelReview("move, \"named\" part");
            Check(review.StepCsv().Contains("\"move, \"\"named\"\" part\""),"CSV quotes commas and doubles embedded quote characters");
            Check(review.Steps[0].Label=="move, \"named\" part","CSV escaping does not mutate retained label");
        }
        private static void CsvFormulaProtection()
        {
            foreach(string label in new[] {"=1+1","+SUM(A1)","-2+3","@command"})
            {
                var review=LabelReview(label);
                Check(review.StepCsv().Contains("\"'"+label+"\""),"CSV formula prefix neutralized "+label[0]);
                Check(review.Steps[0].Label==label,"CSV protection changes export only");
            }
        }
        private static void CsvWhitespaceFormulaProtection()
        {
            var review=LabelReview(" \t=1+1");
            Check(review.StepCsv().Contains("\"' \t=1+1\""),"formula detection ignores leading whitespace without deleting original data");
        }
        private static void CsvCultureIndependence()
        {
            var previous=CultureInfo.CurrentCulture;
            try
            {
                var review=ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo);
                string expected=review.StepCsv();
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("fa-IR");
                Check(review.StepCsv()==expected,"history CSV numeric ordinals independent of ambient culture");
            }
            finally { CultureInfo.CurrentCulture=previous; }
        }
        private static void LongUndoLabel()
        {
            var source=Project(Primitive());
            var plan=new ProjectPublicationPlan(new string('x',300),source,Moved(source));
            var archive=new ProjectHistoryArchive(new[] {plan},1,1,plan.After());
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo);
            Check(review.Steps[0].Label.Length==300&&review.Steps[0].Label.StartsWith("Undo "),"review reverse label bounded without failing maximum original label");
        }
        private static void FingerprintsMatchRealReplay()
        {
            var archive=FilledArchive(4,0);
            var workspace=new Workspace(archive.Current());
            var journal=ProjectPublicationJournal.FromArchive(archive,workspace.Current);
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo,3);
            for(int index=0;index<3;index++) journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,review.Target(),"three separately acknowledged replays reach reviewed exact target");
            Check(journal.Revision==archive.Revision+3,"review never collapses acknowledgement count into a fake atomic replay");
        }
    }
}
