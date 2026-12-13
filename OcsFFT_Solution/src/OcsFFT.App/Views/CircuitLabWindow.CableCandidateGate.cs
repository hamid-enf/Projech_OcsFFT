using System;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnCableCaptureInventory(object sender,RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                var snapshot=_scene.CableGeometrySnapshot?.CandidateSnapshot();
                if(snapshot==null)
                    throw new InvalidOperationException("No captured cable workspace.");
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
                ResultBox.Text=snapshot.Inventory().ToText();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text="Cable inventory refused: "+ex.Message;
            }
        }
        private void OnExportCableCaptureInventory(object sender,RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                var snapshot=_scene.CableGeometrySnapshot?.CandidateSnapshot();
                if(snapshot==null)
                    throw new InvalidOperationException("No captured cable workspace.");
                int version=_scene.CableGeometryVersion;
                var inventory=snapshot.Inventory();
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export exact captured cables, explicit identities and body envelopes",
                    Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="cable-capture-inventory.csv"
                };
                if(dialog.ShowDialog(this)!=true)
                    return;
                if(version!=_scene.CableGeometryVersion)
                    throw new InvalidOperationException("Scene changed while choosing export path; capture again.");
                System.IO.File.WriteAllText(dialog.FileName,inventory.ToCsv(),System.Text.Encoding.UTF8);
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Cable capture export failed/refused: "+ex.Message;
            }
        }
        private void OnExplainAuthoredClearanceGate(object sender,RoutedEventArgs e)
        { LabLogOperation();
            OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
            if(_checkedAuthoredBends==null)
            {
                ResultBox.Text="Prepare a selected authored Polyline first. Stable unique identity, exact source geometry, complete scene capture, complete body/peer checks and zero candidate witnesses are mandatory before Apply. Undo/redo targets are independently rechecked against the current scene.";
                return;
            }
            ResultBox.Text=_checkedAuthoredBends.Clearance.ToText();
        }
    }
}
