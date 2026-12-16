using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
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
