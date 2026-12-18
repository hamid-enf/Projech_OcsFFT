using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnEditExactWirePath(object sender,System.Windows.RoutedEventArgs e)
        {
            try
            {
                RequirePhysicalPublicationIdle();
                if(!TryGetSelectedWireRoute(out var route)) throw new ArgumentException("Select a saved authored wire route first.");
                var source=SnapshotBenchDocument();
                var editor=new WirePathEditorWindow(source,route.Id,candidate=>
                {
                    var placements=new System.Collections.Generic.Dictionary<ComponentInstanceId,Placement>();
                    foreach(var id in candidate.Placements.Ids)
                        if(candidate.Placements.TryGet(id,out var pose)) placements.Add(id,pose);
                    // Fast path: the path editor moves control points only —
                    // rebuild the wire group from the candidate routes instead
                    // of re-baking the whole scene; any pose difference falls
                    // back verbatim to the full preview rebuild.
                    if(!_scene.TryPreviewWireRoutes(candidate.WireRoutes,placements))
                        _scene.RebuildPlacementPreview(candidate.Graph,placements,candidate.BreadboardSeats,candidate.Breadboards,candidate.WireRoutes);
                }) {Owner=this};
                if(editor.ShowDialog()==true)
                {
                    var plan=editor.Publication;
                    if(!plan.MatchesBefore(SnapshotBenchDocument())) throw new ArgumentException("Workspace changed during path editing; older candidate not published.");
                    if(plan.ChangesDocument) AdoptPhysicalProjectAtomically(plan.After(),source,plan.Label);
                    RefreshWireRouteChoices(route.Id);
                    StatusLine.Text="Authored path accepted as one document operation. Pin identities unchanged.";
                }
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            { LabLogException(error); StatusLine.Text="Exact path editor refused: "+error.Message; }
            finally { _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes); }
        }
        private void ApplySelectedWirePathEdit(WirePathEdit edit)
        {
            try
            {
                if(!TryGetSelectedWireRoute(out var route))
                    throw new ArgumentException("Select a saved authored wire route first.");
                var source=SnapshotBenchDocument();
                PublishWirePathDraft(WirePathDraft.Prepare(source,route.Id,edit),source);
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                LabLogException(error);
                StatusLine.Text="Authored path edit refused: "+error.Message;
            }
        }
        private void PublishWirePathDraft(WirePathDraft draft,LabProject source)
        {
            RequirePhysicalPublicationIdle();
            var plan=draft.Authorize(SnapshotBenchDocument());
            bool editingPath=_wireBendEditMode;
            try
            {
                if(plan.ChangesDocument)
                    AdoptPhysicalProjectAtomically(plan.After(),source,plan.Label);
            }
            finally
            {
                _wireBendEditMode=editingPath&&_wireRoutes.TryGet(draft.Route,out _);
            }
            RefreshWireRouteChoices(draft.Route);
            InvalidateAuthoredBendPreparation();
            _scene.ClearCableGeometryPreview();
            StatusLine.Text=draft.Describe()+" Use document Undo/Redo to replay accepted edits.";
        }
    }
}
