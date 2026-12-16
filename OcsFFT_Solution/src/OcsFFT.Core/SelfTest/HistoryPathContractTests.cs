using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.HistoryArchiveFixture;

namespace Enf.OcsFFT.Core
{
    internal static class HistoryPathContractTests
    {
        public static void Run()
        {
            PlacementOnlyPath();
            MissingPlacementPermission();
            CancelledMetadataStillRequiresPermission();
            CancelledValueStillRequiresPermission();
            MixedPathUnion();
            SectionUnionDistinct();
            SectionUnionReadOnly();
            NullPermission();
            EmptyPermission();
            InvalidPermissionNames();
            ExcessPermissionBudget();
            LazyPermissionBudget();
            SingleEnumeration();
            ExactArchiveAccepted();
            RoundTripArchiveAccepted();
            ChangedRevisionRefused();
            ChangedCursorRefused();
            ChangedCurrentRefused();
            ChangedFutureRefused();
            ChangedLabelRefused();
            NullArchiveRefused();
            UnselectedSuffixDoesNotChangeReview();
        }
        private static ProjectHistoryReview Cancelled(Action<LabProject> edit)
        {
            var first=Project(Primitive());
            var middle=ProjectPhysicalEdits.Copy(first);
            edit(middle);
            var plans=new[] {new ProjectPublicationPlan("out",first,middle),new ProjectPublicationPlan("back",middle,first)};
            return ProjectHistoryReview.Inspect(new ProjectHistoryArchive(plans,2,2,first),ProjectHistoryDirection.Undo,2);
        }
        private static void PlacementOnlyPath()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo,2);
            review.RequireOnlySections(new[] {"placements"});
            Check(review.ChangedSections.Count==1&&review.ChangedSections[0]=="placements","path contract uses actual changed section inventory");
        }
        private static void MissingPlacementPermission()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo,2);
            Reject(()=>review.RequireOnlySections(new[] {"nets"}),"path cannot substitute net permission for placement permission");
        }
        private static void CancelledMetadataStillRequiresPermission()
        {
            var review=Cancelled(p=>p.Title="intermediate title");
            Check(!review.NetChanges.HasChanges,"metadata round trip cancels endpoint difference");
            Reject(()=>review.RequireOnlySections(new[] {"placements"}),"intermediate metadata changes cannot hide behind unchanged final document");
            review.RequireOnlySections(new[] {"title"});
        }
        private static void CancelledValueStillRequiresPermission()
        {
            var review=Cancelled(p=>p.AmbientCelsius=33);
            Check(!review.NetChanges.HasChanges,"ambient round trip cancels net difference");
            Reject(()=>review.RequireOnlySections(Array.Empty<string>()),"intermediate ambient change still needs explicit permission");
            review.RequireOnlySections(new[] {"ambientCelsius"});
        }
        private static void MixedPathUnion()
        {
            var review=Cancelled(p=> { p.Title="intermediate"; p.Placements.Set(Owner,new Placement(-.2,-.2,.03,0)); });
            Check(review.ChangedSections.Count==2,"mixed intermediate edits retain both changed section names");
            Check(review.ChangedSections[0]=="placements"&&review.ChangedSections[1]=="title","path section union sorted ordinally");
        }
        private static void SectionUnionDistinct()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(5,0),ProjectHistoryDirection.Undo,5);
            Check(review.ChangedSections.Count==1,"repeated changes to same section counted once in union");
            Check(review.Steps.Count==5,"deduplicating section names never drops individual replay steps");
        }
        private static void SectionUnionReadOnly()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo);
            var sections=(IList<string>)review.ChangedSections;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>sections.Add("fake"),"path section union read-only");
        }
        private static void NullPermission()
        {
            var review=Cancelled(p=>p.Title="intermediate");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>review.RequireOnlySections(null),"null contract cannot authorize net-cancelled path");
        }
        private static void EmptyPermission()
        {
            var review=Cancelled(p=>p.Title="intermediate");
            Reject(()=>review.RequireOnlySections(Array.Empty<string>()),"empty permission contract applies to every path step, not just net diff");
        }
        private static void InvalidPermissionNames()
        {
            var review=Cancelled(p=>p.Title="intermediate");
            foreach(string invalid in new[] {null,""," ",new string('x',161)})
                Reject(()=>review.RequireOnlySections(new[] {"title",invalid}),"invalid permission names rejected even alongside sufficient permission");
        }
        private static void ExcessPermissionBudget()
        {
            var review=Cancelled(p=>p.Title="intermediate");
            var names=new string[65];
            Array.Fill(names,"title");
            Reject(()=>review.RequireOnlySections(names),"duplicate permission entries still count against input budget");
        }
        private static void LazyPermissionBudget()
        {
            var review=Cancelled(p=>p.Title="intermediate");
            int produced=0;
            IEnumerable<string> Names()
            {
                for(int index=0;index<1000;index++) { produced++; yield return "title"; }
            }
            Reject(()=>review.RequireOnlySections(Names()),"lazy section contract bounded before full producer consumption");
            Check(produced==65,"contract stops enumeration at first excessive permission");
        }
        private static void SingleEnumeration()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(5,0),ProjectHistoryDirection.Undo,5);
            int enumerations=0;
            IEnumerable<string> Names()
            {
                enumerations++;
                if(enumerations>1) throw new InvalidOperationException("one-shot permissions");
                yield return "placements";
            }
            review.RequireOnlySections(Names());
            Check(enumerations==1,"path materializes caller permission producer once, not once per step");
        }
        private static void ExactArchiveAccepted()
        {
            var archive=FilledArchive();
            ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo).RequireCurrentArchive(archive);
            Check(archive.Cursor==2,"exact review validation is nonmutating");
        }
        private static void RoundTripArchiveAccepted()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo,2);
            review.RequireCurrentArchive(ProjectHistoryArchive.FromJson(archive.ToJson()));
            Check(review.Steps.Count==2,"review identity based on content, not object reference");
        }
        private static void ChangedRevisionRefused()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo);
            var changed=new ProjectHistoryArchive(archive.Entries,archive.Cursor,archive.Revision+1,archive.Current());
            Invalid(()=>review.RequireCurrentArchive(changed),"same document at different generation invalidates review");
        }
        private static void ChangedCursorRefused()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo);
            var changed=new ProjectHistoryArchive(archive.Entries,1,archive.Revision,archive.Entries[0].After());
            Invalid(()=>review.RequireCurrentArchive(changed),"different replay cursor invalidates review");
        }
        private static void ChangedCurrentRefused()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo);
            var source=archive.Current();
            source.Title="different current";
            var changed=new ProjectHistoryArchive(Array.Empty<ProjectPublicationPlan>(),0,archive.Revision,source);
            Invalid(()=>review.RequireCurrentArchive(changed),"different current identity invalidates review");
        }
        private static void ChangedFutureRefused()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Redo);
            var entries=new[] {archive.Entries[0],archive.Entries[1],new ProjectPublicationPlan("new future",archive.Current(),Moved(archive.Current(),-.01))};
            var changed=new ProjectHistoryArchive(entries,archive.Cursor,archive.Revision,archive.Current());
            Invalid(()=>review.RequireCurrentArchive(changed),"matching current cursor and revision cannot conceal changed selected future endpoint");
        }
        private static void ChangedLabelRefused()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Redo);
            var original=archive.Entries[2];
            var entries=new[] {archive.Entries[0],archive.Entries[1],new ProjectPublicationPlan("different action",original.Before(),original.After())};
            var changed=new ProjectHistoryArchive(entries,archive.Cursor,archive.Revision,archive.Current());
            Invalid(()=>review.RequireCurrentArchive(changed),"selected action identity includes label as well as endpoint hashes");
        }
        private static void NullArchiveRefused()
        {
            var review=ProjectHistoryReview.Inspect(FilledArchive(),ProjectHistoryDirection.Undo);
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>review.RequireCurrentArchive(null),"null archive cannot satisfy prior path review");
        }
        private static void UnselectedSuffixDoesNotChangeReview()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo);
            var entries=new[] {archive.Entries[0],archive.Entries[1],new ProjectPublicationPlan("different unselected future",archive.Current(),Moved(archive.Current(),-.01))};
            var changed=new ProjectHistoryArchive(entries,archive.Cursor,archive.Revision,archive.Current());
            review.RequireCurrentArchive(changed);
            Check(review.TargetCursor==1,"review binds selected path, not unselected future actions");
        }
    }
}
