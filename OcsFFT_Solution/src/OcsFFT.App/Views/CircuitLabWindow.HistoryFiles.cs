using System;
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void RequireHistoryFileIdle()
        {
            RequirePhysicalPublicationIdle();
            if(!_componentDragOwner.IsEmpty)
                throw new InvalidOperationException("Finish or cancel the active drag before exporting or importing history.");
            if(_physicalDocumentRecoveryRequired)
                throw new InvalidOperationException("Reload a known document after unverified recovery before using portable history.");
        }
        private void OnExportPhysicalDocumentHistory(object sender,RoutedEventArgs e)
        {
            try
            {
                RequireHistoryFileIdle();
                if(_physicalPublicationJournal==null)
                    throw new InvalidOperationException("Start document history before exporting an archive.");
                var archive=_physicalPublicationJournal.ExportArchive(SnapshotBenchDocument());
                if(MessageBox.Show(this,
                    "This archive contains full project documents, including removed records. " +
                    "Treat it as sensitive project data. It does not preserve accepted solver trajectories.\n\nExport history?",
                    "Export document history",MessageBoxButton.YesNo,MessageBoxImage.Warning,
                    MessageBoxResult.No)!=MessageBoxResult.Yes) return;
                var dialog=new SaveFileDialog
                {
                    Title="Export portable document history",
                    Filter="Document history (*.ocshistory)|*.ocshistory",
                    DefaultExt=".ocshistory",
                    AddExtension=true,
                    OverwritePrompt=true
                };
                if(dialog.ShowDialog(this)!=true) return;
                RequireHistoryFileIdle();
                if(!_physicalPublicationJournal.Matches(SnapshotBenchDocument()))
                    throw new InvalidOperationException("Workspace changed while choosing a history destination.");
                ProjectHistoryFile.Write(dialog.FileName,archive,true);
                ResultBox.Text="Exported document history after temporary-file readback.\n"+archive.Describe()+
                    "\nFile replacement is not a universal power-loss durability guarantee.";
            }
            catch(Exception error) when(IsHistoryFileError(error))
            {
                ResultBox.Text="History export refused. "+error.Message;
            }
        }
        private void OnImportPhysicalDocumentHistory(object sender,RoutedEventArgs e)
        {
            try
            {
                RequireHistoryFileIdle();
                var dialog=new OpenFileDialog
                {
                    Title="Inspect portable document history",
                    Filter="Document history (*.ocshistory)|*.ocshistory",
                    CheckFileExists=true,
                    Multiselect=false
                };
                if(dialog.ShowDialog(this)!=true) return;
                RequireHistoryFileIdle();
                var archive=ProjectHistoryFile.Read(dialog.FileName);
                var current=SnapshotBenchDocument();
                var alignment=ProjectHistoryWorkspaceReview.Inspect(archive,current);
                if(!alignment.CanImportUnchangedArchive)
                {
                    ResultBox.Text=alignment.Describe();
                    SelectionLine.Text="History import refused: current document differs. Compare or explicitly recover the archived document; no cursor was inferred.";
                    return;
                }
                alignment.RequireUnchangedArchiveImport(current);
                if(MessageBox.Show(this,archive.Describe()+
                    "\n\nReplace the session's document history with this archive? " +
                    "The current project and solver state will not be loaded from the archive.",
                    "Import document history",MessageBoxButton.YesNo,MessageBoxImage.Question,
                    MessageBoxResult.No)!=MessageBoxResult.Yes) return;
                RequireHistoryFileIdle();
                var restored=ProjectPublicationJournal.FromArchive(archive,SnapshotBenchDocument());
                _physicalPublicationJournal=restored;
                _lastPhysicalDocumentReceipt=null;
                ResultBox.Text="Imported exact-matching document history only. No publication was performed.\n"+
                    restored.Describe()+"\nNo serialized publication receipt was treated as a new acknowledgement.";
            }
            catch(Exception error) when(IsHistoryFileError(error))
            {
                ResultBox.Text="History import refused; existing workspace and history retained. "+error.Message;
            }
        }
        private static bool IsHistoryFileError(Exception error)
        {
            return error is ArgumentException||error is InvalidOperationException||
                error is IOException||error is UnauthorizedAccessException||error is DecoderFallbackException||
                error is System.Security.SecurityException||error is NotSupportedException;
        }
    }
}
