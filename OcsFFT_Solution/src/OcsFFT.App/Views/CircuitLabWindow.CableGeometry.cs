using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private string _cableShapeCsv;
        private CancellationTokenSource _cableShapeCancellation;
        private bool _cableShapeBusy;
        private int _cableShapeCsvVersion;
        private bool _cableGeometryClosed;
        private void InitializeCableGeometryPreview()
        {
            Closed+=(s,e)=>
            {
                _cableGeometryClosed=true;
                CancelJumperClearanceCheck();
                _cableShapeCancellation?.Cancel();
                _cableShapeCsv=null;
            };
        }
        private double RequestedCableRadius()
        {
            double radius=RuntimeNumber(CableBendRadiusBox.Text)/1000;
            if(radius<1e-6||radius>.1)
                throw new ArgumentException("Requested cable bend radius must be 0.001..100 mm.");
            return radius;
        }
        private void OnCableGeometrySummary(object sender,RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
                ResultBox.Text=_scene.CableGeometrySummary(RequestedCableRadius());
            }
            catch(ArgumentException ex)
            {
                LabLogException(ex);
                ResultBox.Text="Cable profile refused: "+ex.Message;
            }
        }
        private async void OnPreviewCableBends(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_cableShapeBusy||_authoredBendBusy)
                return;
            var workspace=_scene.CableGeometrySnapshot;
            if(workspace==null)
            {
                ResultBox.Text="No captured cable paths are available.";
                return;
            }
            _cableShapeCancellation?.Dispose();
            _cableShapeCancellation=new CancellationTokenSource();
            var token=_cableShapeCancellation.Token;
            _cableShapeBusy=true;
            _cableShapeCsv=null;
            int version=_scene.CableGeometryVersion;
            try
            {
                int index;
                if(!int.TryParse(CablePartIndexBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out index))
                    throw new ArgumentException("Choose an integer route-part index from the geometry summary.");
                double radius=RequestedCableRadius();
                double tolerance=RuntimeNumber(CableChordToleranceBox.Text)/1000;
                workspace.Entry(index);
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
                ResultBox.Text="Building circular bend candidate and checking supplied body/peer geometry…";
                var preview=await Task.Run(()=>workspace.Preview(index,radius,tolerance,cancellation:token),token);
                if(_cableGeometryClosed||token.IsCancellationRequested||version!=_scene.CableGeometryVersion)
                    return;
                if(!_scene.ShowCableGeometryPreview(preview,index,version))
                    return;
                _cableShapeCsv=preview.ToCsv();
                _cableShapeCsvVersion=version;
                ResultBox.Text=preview.ToText()+"\nOverlay: green = supplied checks passed, amber = refused/unrounded/incomplete. Overlay thickness is enlarged 15% for visibility; checks use original insulation radius. Original geometry remains visible and unchanged.";
            }
            catch(OperationCanceledException)
            {
                if(!_cableGeometryClosed&&version==_scene.CableGeometryVersion)
                    ResultBox.Text="Cable preview cancelled.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                if(!_cableGeometryClosed&&version==_scene.CableGeometryVersion)
                    ResultBox.Text="Cable preview refused: "+ex.Message;
            }
            finally
            {
                _cableShapeBusy=false;
            }
        }
        private void OnClearCableGeometryPreview(object sender,RoutedEventArgs e)
        { LabLogOperation();
            _cableShapeCancellation?.Cancel();
            _scene.ClearCableGeometryPreview();
            _cableShapeCsv=null;
        }
        private void OnExportCableGeometry(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_cableShapeCsv==null||_cableShapeCsvVersion!=_scene.CableGeometryVersion)
            {
                ResultBox.Text="Generate a cable bend preview before exporting its candidate points.";
                return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Title="Export candidate cable geometry (not a project edit)",
                Filter="CSV (*.csv)|*.csv",
                DefaultExt=".csv",
                AddExtension=true,
                FileName="cable-bend-candidate.csv"
            };
            if(dialog.ShowDialog(this)!=true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName,_cableShapeCsv,System.Text.Encoding.UTF8);
            }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Cable geometry export failed: "+ex.Message;
            }
        }
    }
}
