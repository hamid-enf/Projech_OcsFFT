using System;
using System.Windows;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private ProjectHistoryArchive ChooseHistoryForInspection(string title)
        {
            var dialog=new OpenFileDialog
            {
                Title=title,
                Filter="Document history (*.ocshistory)|*.ocshistory",
                CheckFileExists=true,
                Multiselect=false
            };
            if(dialog.ShowDialog(this)!=true) return null;
            RequireHistoryFileIdle();
            return ProjectHistoryFile.Read(dialog.FileName);
        }
        private void OnInspectHistoryWorkspaceConflict(object sender,RoutedEventArgs e)
        {
            try
            {
                RequireHistoryFileIdle();
                var archive=ChooseHistoryForInspection("Compare history archive with current workspace");
                if(archive==null) return;
                var review=ProjectHistoryWorkspaceReview.Inspect(archive,SnapshotBenchDocument());
                ResultBox.Text=review.Describe();
                SelectionLine.Text="Comparison only. Current project, history and runtime publication were not replaced.";
            }
            catch(Exception error) when(IsHistoryFileError(error))
            {
                ResultBox.Text="Cannot inspect history/workspace conflict. "+error.Message;
            }
        }
        private void OnRecoverArchivedDocument(object sender,RoutedEventArgs e)
        {
            try
            {
                RequireHistoryFileIdle();
                var archive=ChooseHistoryForInspection("Prepare explicit recovery of archived current document");
                if(archive==null) return;
                var alignment=ProjectHistoryWorkspaceReview.Inspect(archive,SnapshotBenchDocument());
                var draft=alignment.PrepareRecovery(ProjectRecoveryChoice.UseProposal);
                ResultBox.Text=alignment.Describe()+"\n\n"+draft.Describe();
                if(!draft.ChangesDocument)
                {
                    SelectionLine.Text="Archived current document already matches. Use Import history to attach its existing timeline explicitly.";
                    return;
                }
                string losses=draft.WorkspaceEditsReplaced.Count==0
                    ?"No workspace-edited sections relative to the comparison baseline.":
                    "Workspace-edited sections that will be replaced: "+string.Join(", ",draft.WorkspaceEditsReplaced);
                if(MessageBox.Show(this,
                    "Replace the ENTIRE current document with this archive's current document?\n\n"+
                    losses+"\n\nThis is NOT a merge. Unrelated-looking edits can be electrically coupled. " +
                    "The archive is integrity-checked, not authenticated. Save your project separately before continuing.\n\n"+
                    "A new recovery history will retain the replaced current document for Undo. " +
                    "The old and archived timelines are not imported. Solver trajectories, charts and selection acceptance are not restored.\n\n"+
                    "Current SHA256: "+draft.BeforeFingerprint+"\nTarget SHA256: "+draft.TargetFingerprint,
                    "Explicit whole-document recovery",MessageBoxButton.YesNo,MessageBoxImage.Warning,
                    MessageBoxResult.No)!=MessageBoxResult.Yes) return;
                RequireHistoryFileIdle();
                var approval=draft.Approve(SnapshotBenchDocument(),draft.WorkspaceEditsReplaced);
                var result=draft.Publish(approval,SnapshotBenchDocument,PhysicalPublicationCallback(),PreflightPhysicalProject);
                _lastPhysicalDocumentReceipt=result.Receipt;
                _physicalDocumentRecoveryRequired=result.RequiresAuthoritativeRecovery;
                if(!result.Accepted)
                {
                    ResultBox.Text=result.Receipt.Describe()+
                        "\nPrior history was not replaced. Inspect the authoritative workspace before further edits."+
                        (result.WorkspaceAlignmentUnverified?"\nReviewed workspace alignment is no longer verified; do not treat prior history as current.":"");
                    SelectionLine.Text="Archived document recovery was not acknowledged.";
                    return;
                }
                _physicalPublicationJournal=result.Journal;
                ResultBox.Text=result.Receipt.Describe()+"\n\n"+_physicalPublicationJournal.Describe()+
                    "\nThe pre-recovery workspace is the new Undo target. Prior archive history was not attached.";
                SelectionLine.Text="Recovered archived document after exact readback. Solver records were invalidated, not restored.";
            }
            catch(Exception error) when(IsHistoryFileError(error))
            {
                ResultBox.Text="Archived recovery refused. "+error.Message;
            }
        }
    }
}
