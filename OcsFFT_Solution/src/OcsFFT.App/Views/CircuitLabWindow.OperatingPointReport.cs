using System;
using System.IO;
using System.Windows;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private OperatingPointReferenceReport _lastOperatingPointReferenceReport;

        private void OnExportOperatingPointReferences(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var report=_lastOperatingPointReferenceReport;
                if(report==null) throw new ArgumentException("Run an accepted DC operating point for the current compiled circuit first. Recompilation clears the previous report.");
                var files=report.ExportFiles();
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export static node potentials with local reference identities",
                    Filter="Static local reference report (*.zip)|*.zip",
                    DefaultExt=".zip",AddExtension=true,FileName="dc-local-references.zip"
                };
                if(dialog.ShowDialog(this)!=true) return;
                LabTextArchive.Write(dialog.FileName,files);
                StatusLine.Text="Exported static local potentials and named numerical datums. No cross-domain common-mode voltage, transient settling or hardware accuracy is implied.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException)
            { LabLogException(ex); StatusLine.Text="DC reference report export refused: "+ex.Message; }
        }
    }
}
