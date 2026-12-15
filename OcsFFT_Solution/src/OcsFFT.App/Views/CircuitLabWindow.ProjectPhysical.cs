using System;
using System.Globalization;
using System.IO;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private ProjectPhysicalPartMap _physicalParts=new ProjectPhysicalPartMap();
        private ProjectPhysicalSettings _physicalSettings=new ProjectPhysicalSettings();
        private readonly ProjectDocumentPublisher _physicalDocumentPublisher=new ProjectDocumentPublisher();
        private ProjectPublicationReceipt _lastPhysicalDocumentReceipt;
        private bool _physicalDocumentRecoveryRequired;
        private void PreflightPhysicalProject(LabProject reviewed)
        {
            foreach(var id in reviewed.PhysicalParts.Ids)
            {
                if(!reviewed.Placements.TryGet(id,out var placement))
                    throw new ArgumentException("Physical part lacks actual placement: "+id);
                var part=reviewed.PhysicalParts.Require(id);
                PhysicalMountGeometry.RequireWorkspace(part,placement);
                Enf.OcsFFT.App.Lab.BreakoutCarrierVisual.Wrap(part,
                    Enf.OcsFFT.App.Lab.PhysicalAssemblyVisual.Body(part.Construction(),null,null,false));
            }
        }
        private void AdoptPhysicalProjectAtomically(LabProject candidate,LabProject expectedOriginal=null)
        {
            if(_physicalDocumentRecoveryRequired)
                throw new InvalidOperationException("Previous physical document recovery was not verified. Reload a known project before another physical publication.");
            var previous=expectedOriginal??SnapshotBenchDocument();
            var selectedPin=_lastPin;
            if(!selectedPin.IsEmpty&&(_lastPicked.IsEmpty||selectedPin.Owner!=_lastPicked))
                selectedPin=default(PinId);
            var selection=new WorkbenchSelectionBookmark(_lastPicked,selectedPin,_activeBoardId);
            var starter=_starterOrigin;
            string previousSelectionText=SelectionLine.Text;
            var plan=new ProjectPublicationPlan("Physical project edit",previous,candidate);
            _lastPhysicalDocumentReceipt=_physicalDocumentPublisher.Publish(plan,SnapshotBenchDocument,
                project=>
                {
                    try { AdoptProject(project,true,true); }
                    finally { _starterOrigin=starter; }
                    var resolved=selection.Resolve(project);
                    _lastPicked=resolved.Component;
                    _lastPin=resolved.Pin;
                    if(!resolved.Board.IsEmpty)
                    {
                        _activeBoardId=resolved.Board;
                        RefreshBreadboardChoices(_activeBoardId);
                    }
                    ShowValue(_lastPicked);
                    SelectionLine.Text=resolved.SameSelection(selection)?previousSelectionText:
                        "Physical document adopted; removed selection identities were cleared.";
                },PreflightPhysicalProject);
            _physicalDocumentRecoveryRequired=
                _lastPhysicalDocumentReceipt.Outcome==ProjectPublicationOutcome.RecoveryFailed;
            _lastPhysicalDocumentReceipt.RequireAccepted();
        }
        private void OnOperateProjectPhysical(object sender,RoutedEventArgs e)
        {
            try
            {
                var dialog=new ProjectPhysicalOperationWindow(SnapshotBenchDocument(),_lastPicked) {Owner=this};
                if(dialog.ShowDialog()==true&&dialog.ResultProject!=null) AdoptPhysicalProjectAtomically(dialog.ResultProject);
            }
            catch(Exception ex) { ResultBox.Text="Physical operation/adoption refused: "+ex.Message; }
        }
        private void OnHarnessProjectPhysical(object sender,RoutedEventArgs e)
        {
            try
            {
                var dialog=new ProjectPhysicalHarnessWindow(SnapshotBenchDocument()) {Owner=this};
                if(dialog.ShowDialog()==true&&dialog.ResultProject!=null) AdoptPhysicalProjectAtomically(dialog.ResultProject);
            }
            catch(Exception ex) { ResultBox.Text="Physical harness/adoption refused: "+ex.Message; }
        }
        private void OnPlaceProjectPhysical(object sender,RoutedEventArgs e)
        {
            try
            {
                var dialog=new ProjectPhysicalPartWindow {Owner=this};
                if(dialog.ShowDialog()!=true) return;
                var project=SnapshotBenchDocument();
                int number=1;
                ComponentInstanceId id;
                do { id=new ComponentInstanceId("physical-"+number.ToString(CultureInfo.InvariantCulture)); number++; }
                while(project.Graph.Component(id)!=null);
                var edited=ProjectPhysicalEdits.Add(project,id,dialog.Result,dialog.Placement,dialog.Result.Name);
                AdoptPhysicalProjectAtomically(edited);
                _lastPicked=id;
                ShowValue(id);
                SelectionLine.Text="Placed "+dialog.Result.Name+" on the MAIN graph. Wire its actual package pins; no pin was grounded automatically.";
                StatusLine.Text="Retained laws/package saved with this project. Use Analyze main physical graph for the shared state solver.";
            }
            catch(Exception ex) { ResultBox.Text="Physical placement/publication refused: "+ex.Message; }
        }
        private void OnEditProjectPhysical(object sender,RoutedEventArgs e)
        {
            try
            {
                var part=_physicalParts.Require(_lastPicked);
                if(!_placements.TryGetValue(_lastPicked,out var placement)) throw new ArgumentException("Selected main component has no placement.");
                var dialog=new ProjectPhysicalPartWindow(part,placement) {Owner=this};
                if(dialog.ShowDialog()!=true) return;
                var id=_lastPicked;
                var edited=ProjectPhysicalEdits.Replace(SnapshotBenchDocument(),id,dialog.Result);
                edited=ProjectPhysicalEdits.Move(edited,id,dialog.Placement);
                AdoptPhysicalProjectAtomically(edited);
                _lastPicked=id;
                ShowValue(id);
                StatusLine.Text="Main physical construction replaced atomically. Wiring retained; previous accepted history invalidated.";
            }
            catch(Exception ex) { ResultBox.Text="Physical edit/publication refused: "+ex.Message; }
        }
        private void OnAnalyzeProjectPhysical(object sender,RoutedEventArgs e)
        {
            try
            {
                var snapshot=SnapshotBenchDocument();
                foreach(var id in snapshot.PhysicalParts.Ids)
                    if(!CircuitLabScope.Includes(snapshot.PhysicalParts.Require(id).Construction().Analog))
                        throw new InvalidOperationException(CircuitLabScope.DeferredReason+" Saved constructions remain intact.");
                var dialog=new ProjectPhysicalWorkbenchWindow(snapshot) {Owner=this};
                dialog.ShowDialog();
                if(dialog.ResultProject!=null) AdoptPhysicalProjectAtomically(dialog.ResultProject);
                if(dialog.Publication==null) return;
                var current=SnapshotBenchDocument();
                if(!dialog.Publication.Matches(current)) throw new InvalidOperationException("Main document changed during adoption; accepted scene publication refused rather than showing a stale physical state.");
                _scene.PhysicalPublication=dialog.Publication;
                _scene.PhysicalPublicationIndex=dialog.SelectedPublicationIndex;
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                ResultBox.Text=dialog.Publication.Describe();
                StatusLine.Text="Main scene shows a matching accepted physical endpoint. Any graph/model/settings edit invalidates this publication.";
            }
            catch(Exception ex) { ResultBox.Text="Main physical analysis/publication refused: "+ex.Message; }
        }
        private void OnImportProjectPhysical(object sender,RoutedEventArgs e)
        {
            try
            {
                var file=new Microsoft.Win32.OpenFileDialog {Filter="Explicit physical assembly (*.json)|*.json"};
                if(file.ShowDialog(this)!=true) return;
                if(new FileInfo(file.FileName).Length>4194304) throw new ArgumentException("Assembly exceeds import byte budget.");
                var assembly=PhysicalAssemblyJson.Read(File.ReadAllText(file.FileName));
                var project=ProjectPhysicalEdits.ImportAssembly(assembly);
                if(MessageBox.Show(this,"Replace the entire current workspace with this physical network?\n\nSave your current project first. The new graph will contain every actual pin, node, package, law and boundary. This does not merge or silently discard an attached bench network.","Import into MAIN project",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
                AdoptPhysicalProjectAtomically(project);
                StatusLine.Text="Imported into the MAIN CircuitGraph and typed physical value map. Save as an ordinary .ocslab project; all package pins remain normally wireable.";
            }
            catch(Exception ex) { ResultBox.Text="Physical network import refused: "+ex.Message; }
        }
    }
}
