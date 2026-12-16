using System;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void ReviewAndCaptureLegacyWorkspace(LabProject expected)
        {
            RequirePhysicalPublicationIdle();
            if(_physicalDocumentRecoveryRequired || _physicalPublicationJournal.RequiresReset)
                throw new InvalidOperationException("An unverified recovery cannot be repaired by capturing workspace edits.");
            var review = _physicalPublicationJournal.ReviewWorkspaceCapture(expected);
            if(!review.ChangesDocument) return;
            ResultBox.Text = review.Describe();
            string redo = review.RedoEntries == 0 ? ""
                : "\n\nThis is a new history branch and replaces " + review.RedoEntries
                    + " redo entries. Existing undo entries are not reset.";
            if(MessageBox.Show(this,
                "Earlier workspace edits were made by a legacy authoring control.\n\n"
                + "Record those edits as a reversible document-history step before continuing?\n"
                + "This preserves the previous undo path instead of starting history over.\n"
                + "The detailed changed-record review is shown in the results panel."
                + redo,
                "Keep workspace edits in document history",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
                != MessageBoxResult.Yes)
                throw new InvalidOperationException("History capture declined. Workspace and previous undo history are unchanged.");
            // A modal dialog pumps dispatcher messages. The core captures only
            // if both the journal revision and authoritative readback still
            // match the exact reviewed documents after the dialog closes.
            RequirePhysicalPublicationIdle();
            _physicalPublicationJournal.CaptureWorkspace(review, SnapshotBenchDocument, true);
            _lastPhysicalDocumentReceipt = null;
        }
    }
}
