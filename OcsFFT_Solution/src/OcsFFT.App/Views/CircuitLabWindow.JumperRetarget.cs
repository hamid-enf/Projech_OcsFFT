using System;
using System.Windows;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private BreadboardJumper _jumperRetargetSource;
        private bool _jumperRetargetStart;
        private int _jumperRetargetVersion;
        private int _jumperRetargetEpoch;
        private void BeginJumperRetarget(bool start)
        {
            try
            {
                PrepareJumperInteraction();
                var wire = SelectedGeometryJumper();
                InvalidateJumperGeometryPreparation();
                _scene.ClearCableGeometryPreview();
                _jumperRetargetSource = JumperEditValue.Copy(wire);
                _jumperRetargetStart = start;
                _jumperRetargetVersion = _scene.CableGeometryVersion;
                _jumperRetargetEpoch = _runtimeEpoch;
                _workbenchGesture = WorkbenchGesture.None;
                LabViewport.Focus();
                StatusLine.Text = "Click the new " + (start ? "start" : "end") + " physical hole for " + wire.Id +
                    ". Saved contacts remain unchanged. Existing bends preserve WORLD positions when changing start board. Esc cancels.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                CancelJumperRetarget();
                ResultBox.Text = "Jumper retarget refused: " + ex.Message;
            }
        }
        private void OnRetargetJumperStart(object sender, RoutedEventArgs e)
        { LabLogOperation();
            BeginJumperRetarget(true);
        }
        private void OnRetargetJumperEnd(object sender, RoutedEventArgs e)
        { LabLogOperation();
            BeginJumperRetarget(false);
        }
        private void OnCancelJumperRetarget(object sender, RoutedEventArgs e)
        { LabLogOperation();
            CancelJumperRetarget();
        }
        private void CancelJumperRetarget()
        {
            if (_jumperRetargetSource != null)
                StatusLine.Text = "Pending jumper contact pick cancelled; no contact, geometry or history changed.";
            _jumperRetargetSource = null;
        }
        private bool HandleJumperRetargetClick(Point pointer)
        {
            if (_jumperRetargetSource == null)
                return false;
            try
            {
                var source = _jumperRetargetSource;
                if (_jumperRetargetVersion != _scene.CableGeometryVersion || _jumperRetargetEpoch != _runtimeEpoch ||
                    _selectedJumperId != source.Id || !JumperEditValue.Same(JumperEditValue.Find(_breadboards, source.Id), source))
                    throw new InvalidOperationException("Circuit/scene/selected jumper changed during contact picking; restart the operation.");
                var hit = _scene.PickAt(pointer, new Size(LabViewport.ActualWidth, LabViewport.ActualHeight), true);
                BreadboardInstance board;
                if (!hit.Hit || !hit.BoardHit || !_breadboards.TryGet(hit.Board, out board))
                {
                    SelectionLine.Text = "Click an actual breadboard hole; empty space never invents an electrical contact.";
                    return true;
                }
                Point3D world;
                if (!_scene.TryProjectToWorkbenchPlane(pointer, new Size(LabViewport.ActualWidth, LabViewport.ActualHeight), board.Placement.Z, out world))
                    return true;
                double x, y, z, hx, hy, distance;
                board.WorldToLocal(world.X, world.Y, world.Z, out x, out y, out z);
                BreadboardContactLocation hole;
                if (!board.Definition.TryFindNearestHole(x, y, board.Id, board.Definition.PitchM * .4,
                    out hole, out hx, out hy, out distance))
                {
                    SelectionLine.Text = "Pointer is between holes, not within the permitted hole-centre snap tolerance.";
                    return true;
                }
                var context = JumperContext();
                if (context.IsOccupied(hole, source.Id))
                {
                    SelectionLine.Text = "Hole occupied by a component, instrument or another jumper. Choose a free hole on the desired strip.";
                    return true;
                }
                var candidate = JumperBendOperations.Retarget(_breadboards, source,
                    _jumperRetargetStart ? hole : source.Start, _jumperRetargetStart ? source.End : hole, true);
                context.ValidateCandidate(candidate, source.Id);
                _jumperRetargetSource = null;
                JumperGeometryRequestBox.Text = JumperGeometryText.Format(JumperGeometryText.FromWire(candidate));
                OnPrepareJumperGeometry(this, new RoutedEventArgs());
                StatusLine.Text = _preparedJumperEdit != null ?
                    "New physical contact staged only. Review and acknowledge topology/contact changes before Apply. Colour/role never assign ground or voltage." :
                    "No applicable contact change was prepared; inspect the preparation message. Saved contacts unchanged.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                CancelJumperRetarget();
                ResultBox.Text = "Jumper contact pick refused without mutation: " + ex.Message;
            }
            return true;
        }
    }
}
