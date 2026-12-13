using System;
using System.Windows;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private ScopeBoundaryNeighborhood _scopeBoundaryNeighborhood;

        private void OnInspectScopeBoundaryNeighborhood(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var source=ScopeCapturedEventCombo.SelectedItem as ScopeCapturedGeneratorBoundary;
                var ordinary=ScopeCapturedEventCombo.SelectedItem as ScopeCapturedEvent;
                if(source==null&&ordinary==null) throw new ArgumentException("List captured receipts, then select a boundary to inspect.");
                var request=new ScopeBoundaryNeighborhoodRequest(source!=null?source.Id:ordinary.Id,
                    source!=null?ScopeBoundaryReferenceKind.FiniteGenerator:ScopeBoundaryReferenceKind.OrdinaryLaw,
                    ScopeChannelNumber,RuntimeNumber(ScopeBoundaryBeforeBox.Text),RuntimeNumber(ScopeBoundaryAfterBox.Text));
                var report=ScopeBoundaryNeighborhood.FromFrame(_scope.LastFrame,request);
                _scopeBoundaryNeighborhood=report;
                ScopeBoundaryNeighborhoodReadout.Text=ScopeBoundaryNeighborhoodExport.Describe(report)
                    +"\nPINNED: this inspection holds its immutable capture even while acquisition continues. Inspect again for a newer capture. Export uses this pinned evidence, not current editor fields.";
            }
            catch(ArgumentException ex)
            {
                _scopeBoundaryNeighborhood=null;
                ScopeBoundaryNeighborhoodReadout.Text="Neighborhood unavailable: "+ex.Message;
            }
        }

        private void OnExportScopeBoundaryNeighborhood(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                if(_scopeBoundaryNeighborhood==null) throw new ArgumentException("Inspect a captured raw boundary neighborhood first.");
                var report=_scopeBoundaryNeighborhood;
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export pinned original receiver neighborhood",
                    Filter="Captured boundary neighborhood (*.zip)|*.zip",
                    DefaultExt=".zip",AddExtension=true,FileName="captured-boundary-neighborhood.zip"
                };
                if(dialog.ShowDialog(this)!=true) return;
                LabTextArchive.Write(dialog.FileName,ScopeBoundaryNeighborhoodExport.Create(report));
                ScopeBoundaryNeighborhoodReadout.Text=ScopeBoundaryNeighborhoodExport.Describe(report)
                    +"\nExported pinned original samples, side moments and exact nearest-in-record witnesses. No interpolated boundary endpoints or inferred receiver step target were added.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is System.IO.IOException||ex is UnauthorizedAccessException)
            { ScopeBoundaryNeighborhoodReadout.Text="Neighborhood export failed: "+ex.Message; }
        }

        private void ClearScopeBoundaryNeighborhood()
        {
            _scopeBoundaryNeighborhood=null;
            if(ScopeBoundaryNeighborhoodReadout!=null)
                ScopeBoundaryNeighborhoodReadout.Text="No pinned raw boundary neighborhood. Select a captured ordinary/source receipt and inspect its retained receiver samples.";
        }
    }
}
