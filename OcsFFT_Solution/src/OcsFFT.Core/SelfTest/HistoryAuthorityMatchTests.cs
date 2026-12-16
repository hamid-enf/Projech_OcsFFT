using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.HistoryArchiveFixture;

namespace Enf.OcsFFT.Core
{
    internal static class HistoryAuthorityMatchTests
    {
        public static void Run()
        {
            TitleConflict();
            VersionConflict();
            AmbientConflict();
            PlacementConflict();
            ReferenceConflict();
            InstrumentConflict();
            ProbePolicyConflict();
            SavedStateConflict();
            SavedModelVersionConflict();
            LogicalConnectionConflict();
            RuntimeDataPreservedOnRefusal();
            CallerMutationAfterRestore();
            ArchiveAfterCallerMutation();
            HighGenerationReplay();
            ExhaustedGenerationNoPublication();
            HighGenerationReset();
            FileRoundtripDoesNotRelaxMatch();
            MatchingDifferentObject();
            MatchingSourceReopened();
            WrongEndpointCannotImport();
            UnrelatedJournalUnaffected();
        }
        private static void RefuseMutation(Action<LabProject> mutate,string reason)
        {
            var archive=FilledArchive();
            var current=archive.Current();
            mutate(current);
            string before=current.ToJson();
            Check(!archive.MatchesCurrent(current),reason+" detected in exact authoritative match");
            Reject(()=>ProjectPublicationJournal.FromArchive(archive,current),reason+" refuses import");
            Check(current.ToJson()==before,reason+" refusal preserves caller document");
        }
        private static void TitleConflict()
        {
            RefuseMutation(p=>p.Title="new workspace title","title conflict");
        }
        private static void VersionConflict()
        {
            RefuseMutation(p=>p.AppVersion="future owner version","application metadata conflict");
        }
        private static void AmbientConflict()
        {
            RefuseMutation(p=>p.AmbientCelsius=37,"ambient configuration conflict");
        }
        private static void PlacementConflict()
        {
            RefuseMutation(p=>p.Placements.Set(Owner,new Placement(-.2,-.2,.03,0)),"physical placement conflict");
        }
        private static void ReferenceConflict()
        {
            RefuseMutation(p=>p.Graph.Component(Owner).Reference="new reference","component reference conflict");
        }
        private static void InstrumentConflict()
        {
            RefuseMutation(p=>Check(p.InstrumentLayout.TryPlace("$scope",-.145,.4),"authored changed instrument layout valid"),"instrument layout conflict");
        }
        private static void ProbePolicyConflict()
        {
            RefuseMutation(p=>p.ProbeLoading="RealisticButExcluded","measurement loading policy conflict");
        }
        private static void SavedStateConflict()
        {
            RefuseMutation(p=>
            {
                p.State=new StateSnapshot();
                p.State.Set(new StateVariableId("saved.v"),.5);
            },"saved document state conflict");
        }
        private static void SavedModelVersionConflict()
        {
            RefuseMutation(p=>
            {
                p.State=new StateSnapshot();
                p.State.ModelVersions["custom.version"]=7;
            },"saved model compatibility conflict");
        }
        private static void LogicalConnectionConflict()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            var archive=journal.ExportArchive(workspace.Current);
            var net=new NetId("new.user.net");
            workspace.Current.Graph.AddNet(net,false);
            workspace.Current.Graph.Connect(PinId.Of(Owner,"1"),net);
            Reject(()=>ProjectPublicationJournal.FromArchive(archive,workspace.Current),"new logical terminal assignment invalidates archive current identity");
            Check(workspace.Current.Graph.NetOf(PinId.Of(Owner,"1"))==net,"refused import preserves newer actual connection");
        }
        private static void RuntimeDataPreservedOnRefusal()
        {
            var archive=FilledArchive();
            var current=archive.Current();
            current.State=new StateSnapshot();
            var id=new StateVariableId("private.saved.v");
            current.State.Set(id,.75);
            Reject(()=>ProjectPublicationJournal.FromArchive(archive,current),"archive must not discard newer saved state data");
            Check(current.State.TryGet(id,out double value)&&value==.75,"failed import does not clear saved state records");
        }
        private static void CallerMutationAfterRestore()
        {
            var archive=FilledArchive();
            var current=archive.Current();
            var restored=ProjectPublicationJournal.FromArchive(archive,current);
            current.Title="later caller mutation";
            Check(!restored.Matches(current),"restored journal current never aliases caller-owned authoritative document");
            Check(restored.Snapshot().Title!="later caller mutation","restored journal owns frozen exact current snapshot");
        }
        private static void ArchiveAfterCallerMutation()
        {
            var archive=FilledArchive();
            string expected=archive.ToJson();
            var current=archive.Current();
            ProjectPublicationJournal.FromArchive(archive,current);
            current.Title="later caller mutation";
            Check(archive.ToJson()==expected,"restoration never transfers mutable caller authority into immutable archive");
        }
        private static void HighGenerationReplay()
        {
            var archive=FilledArchive();
            var high=new ProjectHistoryArchive(archive.Entries,archive.Cursor,long.MaxValue-1,archive.Current());
            var workspace=new Workspace(high.Current());
            var journal=ProjectPublicationJournal.FromArchive(high,workspace.Current);
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.Revision==long.MaxValue,"last representable acknowledgement generation can be accepted without wraparound");
        }
        private static void ExhaustedGenerationNoPublication()
        {
            var archive=FilledArchive();
            var high=new ProjectHistoryArchive(archive.Entries,archive.Cursor,long.MaxValue-1,archive.Current());
            var workspace=new Workspace(high.Current());
            var journal=ProjectPublicationJournal.FromArchive(high,workspace.Current);
            journal.Undo(workspace.Read,workspace.Publish);
            int publications=workspace.Publications;
            SelfTestHost.CheckThrows<OverflowException>(()=>journal.Undo(workspace.Read,workspace.Publish),"exhausted journal revision refused before publish");
            Check(workspace.Publications==publications&&journal.Revision==long.MaxValue,"revision overflow cannot publish an unrecordable replay");
        }
        private static void HighGenerationReset()
        {
            var source=Project(Primitive());
            var high=new ProjectHistoryArchive(Array.Empty<ProjectPublicationPlan>(),0,long.MaxValue-1,source);
            var journal=ProjectPublicationJournal.FromArchive(high,source);
            journal.Reset(source);
            SelfTestHost.CheckThrows<OverflowException>(()=>journal.Reset(source),"reset cannot wrap exhausted acknowledgement generation");
            Check(journal.Matches(source)&&journal.Revision==long.MaxValue,"failed overflowing reset preserves existing exact baseline");
        }
        private static void FileRoundtripDoesNotRelaxMatch()
        {
            InDirectory(directory=>
            {
                var archive=FilledArchive();
                string path=System.IO.Path.Combine(directory,"history");
                ProjectHistoryFile.Write(path,archive);
                var loaded=ProjectHistoryFile.Read(path);
                var changed=archive.Current();
                changed.Title="new title";
                Reject(()=>ProjectPublicationJournal.FromArchive(loaded,changed),"verified file integrity does not waive exact current-document match");
            });
        }
        private static void MatchingDifferentObject()
        {
            var archive=FilledArchive();
            var first=archive.Current();
            var second=archive.Current();
            Check(!ReferenceEquals(first,second)&&archive.MatchesCurrent(first)&&archive.MatchesCurrent(second),"archive current match compares canonical documents, not object identity");
        }
        private static void MatchingSourceReopened()
        {
            var archive=FilledArchive();
            var reopened=LabProject.FromJson(archive.Current().ToJson());
            Check(reopened.Ok&&archive.MatchesCurrent(reopened.Project),"ordinary strict project reopen preserves history match");
        }
        private static void WrongEndpointCannotImport()
        {
            var archive=FilledArchive();
            var original=archive.Entries[0].Before();
            Reject(()=>ProjectPublicationJournal.FromArchive(archive,original),"valid earlier endpoint cannot satisfy current cursor match");
        }
        private static void UnrelatedJournalUnaffected()
        {
            var archive=FilledArchive();
            var workspace=new Workspace();
            var unrelated=new ProjectPublicationJournal(workspace.Current);
            Apply(unrelated,workspace);
            var receipt=unrelated.LastReceipt;
            Reject(()=>ProjectPublicationJournal.FromArchive(archive,workspace.Current),"mismatched import refused before assigning unrelated journal");
            Check(unrelated.LastReceipt==receipt&&unrelated.UndoCount==1,"failed static restore cannot mutate another active journal");
        }
    }
}
