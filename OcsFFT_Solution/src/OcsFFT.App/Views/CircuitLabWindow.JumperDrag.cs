using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private BreadboardJumper _jumperHandleWire;
        private BreadboardJumper _jumperDragOriginal;
        private BreadboardJumper _jumperDragCandidate;
        private int _jumperDragIndex;
        private int _jumperDragVersion;
        private int _jumperDragEpoch;
        private double _jumperDragPlane;
        private Point3D _jumperDragAnchor;
        private bool _jumperDragMoved;
        private void ShowJumperHandles(BreadboardJumper wire)
        {
            _jumperHandleWire = JumperEditValue.Copy(wire);
            _scene.ShowJumperEditHandles(_breadboards, wire, _scene.CableGeometryVersion);
        }
        private bool TryBeginJumperBendDrag(string hitId, Point pointer)
        {
            const string prefix = "$edit.jumper.bend:";
            if (hitId == null || !hitId.StartsWith(prefix, StringComparison.Ordinal))
                return false;
            try
            {
                if (_jumperHandleWire == null || _jumperHandleWire.Id != _selectedJumperId)
                    throw new InvalidOperationException("Bend handles no longer match the selected jumper; read or prepare again.");
                int index;
                if (!int.TryParse(hitId.Substring(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out index) ||
                    index < 0 || index >= _jumperHandleWire.Bends.Count)
                    throw new InvalidOperationException("Stale jumper handle index.");
                BreadboardInstance board;
                if (!_breadboards.TryGet(_jumperHandleWire.Start.BoardId, out board))
                    throw new InvalidOperationException("Start board no longer exists.");
                var bend = _jumperHandleWire.Bends[index];
                double wx, wy, wz;
                board.LocalToWorld(bend.X, bend.Y, bend.Z, out wx, out wy, out wz);
                Point3D anchor;
                if (!_scene.TryProjectToWorkbenchPlane(pointer, new Size(LabViewport.ActualWidth, LabViewport.ActualHeight), wz, out anchor))
                    throw new InvalidOperationException("Cannot project pointer onto the selected bend's horizontal plane.");
                _jumperDragOriginal = JumperEditValue.Copy(_jumperHandleWire);
                _jumperDragCandidate = _jumperDragOriginal;
                _jumperDragIndex = index;
                _jumperDragPlane = wz;
                _jumperDragAnchor = anchor;
                _jumperDragVersion = _scene.CableGeometryVersion;
                _jumperDragEpoch = _runtimeEpoch;
                _jumperDragMoved = false;
                InvalidateJumperGeometryPreparation();
                _workbenchGesture = WorkbenchGesture.None;
                LabViewport.Focus();
                LabViewport.CaptureMouse();
                StatusLine.Text = "Dragging jumper bend in its horizontal plane: saved wire unchanged. Release stages a draft; Apply remains explicit. Esc/lost capture cancels.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                CancelJumperBendDrag(false);
                ResultBox.Text = "Jumper bend drag refused: " + ex.Message;
            }
            return true;
        }
        private bool MoveJumperBendDrag(Point pointer, MouseButtonState button)
        {
            if (_jumperDragOriginal == null)
                return false;
            if (button != MouseButtonState.Pressed)
            {
                CancelJumperBendDrag(true);
                return true;
            }
            try
            {
                if (_jumperDragVersion != _scene.CableGeometryVersion || _jumperDragEpoch != _runtimeEpoch ||
                    _selectedJumperId != _jumperDragOriginal.Id)
                    throw new InvalidOperationException("Circuit/scene/selection changed during drag.");
                Point3D world;
                if (!_scene.TryProjectToWorkbenchPlane(pointer, new Size(LabViewport.ActualWidth, LabViewport.ActualHeight), _jumperDragPlane, out world))
                    return true;
                BreadboardInstance board;
                _breadboards.TryGet(_jumperDragOriginal.Start.BoardId, out board);
                var original = _jumperDragOriginal.Bends[_jumperDragIndex];
                double ox, oy, oz, x, y, z;
                board.LocalToWorld(original.X, original.Y, original.Z, out ox, out oy, out oz);
                double dx = world.X - _jumperDragAnchor.X, dy = world.Y - _jumperDragAnchor.Y;
                board.WorldToLocal(ox + dx, oy + dy, oz, out x, out y, out z);
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                {
                    double pitch = board.Definition.PitchM;
                    x = Math.Round(x / pitch) * pitch;
                    y = Math.Round(y / pitch) * pitch;
                }
                var point = new WireRoutePoint(x, y, original.Z);
                var candidate = JumperBendOperations.Replace(_jumperDragOriginal, _jumperDragIndex, point);
                JumperContext().ValidateCandidate(candidate, candidate.Id);
                var profile = JumperGeometryProfile.Create(_breadboards, candidate);
                if (!_scene.ShowJumperEditPreview(profile, _jumperDragVersion))
                    throw new InvalidOperationException("Drag preview became stale.");
                _scene.ShowJumperEditHandles(_breadboards, candidate, _jumperDragVersion, _jumperDragIndex);
                _jumperDragCandidate = candidate;
                _jumperDragMoved = _jumperDragMoved || !point.Equals(original);
                SelectionLine.Text = "Bend " + _jumperDragIndex + ": local mm " + (x * 1000).ToString("G6", CultureInfo.InvariantCulture) +
                    ", " + (y * 1000).ToString("G6", CultureInfo.InvariantCulture) + "; height unchanged. Shift snaps to local board pitch. Not electrically applied.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                CancelJumperBendDrag(true);
                ResultBox.Text = "Jumper bend preview cancelled: " + ex.Message;
            }
            return true;
        }
        private bool FinishJumperBendDrag()
        {
            if (_jumperDragOriginal == null)
                return false;
            var candidate = _jumperDragCandidate;
            bool moved = _jumperDragMoved;
            bool current = _jumperDragVersion == _scene.CableGeometryVersion && _jumperDragEpoch == _runtimeEpoch &&
                _selectedJumperId == _jumperDragOriginal.Id;
            _jumperDragOriginal = null;
            _jumperDragCandidate = null;
            _jumperDragMoved = false;
            if (LabViewport.IsMouseCaptured)
                LabViewport.ReleaseMouseCapture();
            if (!current || !moved || candidate == null)
            {
                _scene.ClearCableGeometryPreview();
                return true;
            }
            JumperGeometryRequestBox.Text = JumperGeometryText.Format(JumperGeometryText.FromWire(candidate));
            OnPrepareJumperGeometry(this, new RoutedEventArgs());
            StatusLine.Text = _preparedJumperEdit != null ?
                "Dragged bend staged as a prepared draft only. Review limits and explicitly Apply; saved contacts and geometry are still unchanged." :
                "Drag ended without an applicable prepared change; inspect the preparation message. Saved wire unchanged.";
            return true;
        }
        private void CancelJumperBendDrag(bool releaseCapture)
        {
            bool active = _jumperDragOriginal != null;
            _jumperDragOriginal = null;
            _jumperDragCandidate = null;
            _jumperDragMoved = false;
            if (active)
            {
                InvalidateJumperGeometryPreparation();
                _scene.ClearCableGeometryPreview();
                StatusLine.Text = "Jumper bend drag cancelled. Saved wire, electrical model and history unchanged.";
            }
            if (releaseCapture && LabViewport.IsMouseCaptured)
                LabViewport.ReleaseMouseCapture();
        }
    }
}
