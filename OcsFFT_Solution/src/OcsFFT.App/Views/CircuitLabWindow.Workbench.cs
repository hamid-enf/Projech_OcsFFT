// =====================================================================
// ENF OcsFFT — App / Views / CircuitLabWindow.Workbench.cs
// ---------------------------------------------------------------------
// Direct 3D workbench interaction. Gestures are mutually exclusive:
// empty-space left drag = orbit, middle drag = pan, component drag = move,
// wheel = zoom. A pin click selects the electrical terminal without moving it.
// =====================================================================

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private enum WorkbenchGesture
        {
            None,
            Orbit,
            Pan,
            MoveComponent,
            Zoom,
            ConnectPins
        }

        private WorkbenchGesture _workbenchGesture;
        private Point _workbenchLastPointer;
        private Point _workbenchDownPointer;
        private bool _workbenchGestureStarted;
        private ComponentInstanceId _workbenchMovingComponent;
        private PinId _workbenchConnectingPin;

        private void OnWorkbenchMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                _workbenchGesture = WorkbenchGesture.Pan;
                _workbenchLastPointer = e.GetPosition(LabViewport);
                _workbenchDownPointer = _workbenchLastPointer;
                _workbenchGestureStarted = false;
                LabViewport.Focus();
                LabViewport.CaptureMouse();
                e.Handled = true;
                return;
            }

            if (e.ChangedButton == MouseButton.Right)
            {
                // Right-button vertical drag is a dedicated dolly gesture.
                // A plain right click does not trigger a context action.
                _workbenchGesture = WorkbenchGesture.Zoom;
                _workbenchLastPointer = e.GetPosition(LabViewport);
                _workbenchDownPointer = _workbenchLastPointer;
                _workbenchGestureStarted = false;
                LabViewport.Focus();
                LabViewport.CaptureMouse();
                e.Handled = true;
                return;
            }

            if (e.ChangedButton != MouseButton.Left) return;

            Point point = e.GetPosition(LabViewport);
            WirePreviewLine.Visibility = Visibility.Collapsed;
            PickedObject hit = _scene.PickAt(point,
                new Size(LabViewport.ActualWidth, LabViewport.ActualHeight));

            _workbenchMovingComponent = default(ComponentInstanceId);
            _workbenchConnectingPin = default(PinId);
            if (hit.Hit)
            {
                ComponentInstance component = _graph.Component(hit.Component);
                string name = component == null ? hit.Component.Value : component.Reference;
                _lastPicked = hit.Component;
                _lastPin = hit.Pin;
                ShowValue(_lastPicked);

                if (hit.Pin.IsEmpty)
                {
                    SelectionLine.Text = "Selected " + name + " (" + hit.Component
                        + "). Drag to move; double-click to focus; press R to rotate.";
                    if (e.ClickCount >= 2)
                    {
                        Placement focus;
                        if (_placements.TryGetValue(hit.Component, out focus))
                            _scene.FocusPlacement(focus);
                        e.Handled = true;
                        return;
                    }

                    _workbenchMovingComponent = hit.Component;
                    _workbenchGesture = WorkbenchGesture.MoveComponent;
                }
                else
                {
                    SelectionLine.Text = "Selected terminal " + hit.Pin + " of " + name
                        + ". Drag this terminal onto another terminal to create or join a net.";
                    _workbenchConnectingPin = hit.Pin;
                    _workbenchGesture = WorkbenchGesture.ConnectPins;
                }
            }
            else
            {
                // Starting on empty scenery is the only gesture that orbits.
                _workbenchGesture = WorkbenchGesture.Orbit;
            }

            _workbenchLastPointer = point;
            _workbenchDownPointer = point;
            _workbenchGestureStarted = false;
            LabViewport.Focus();
            if (_workbenchGesture != WorkbenchGesture.None)
                LabViewport.CaptureMouse();
            e.Handled = true;
        }

        private void OnWorkbenchMouseMove(object sender, MouseEventArgs e)
        {
            if (_workbenchGesture == WorkbenchGesture.None) return;

            if ((_workbenchGesture == WorkbenchGesture.Orbit
                 || _workbenchGesture == WorkbenchGesture.MoveComponent
                 || _workbenchGesture == WorkbenchGesture.ConnectPins)
                && e.LeftButton != MouseButtonState.Pressed)
                return;
            if (_workbenchGesture == WorkbenchGesture.Pan && e.MiddleButton != MouseButtonState.Pressed)
                return;
            if (_workbenchGesture == WorkbenchGesture.Zoom && e.RightButton != MouseButtonState.Pressed)
                return;

            Point point = e.GetPosition(LabViewport);
            Vector fromDown = point - _workbenchDownPointer;
            if (!_workbenchGestureStarted
                && fromDown.Length < 3.5)
                return;

            _workbenchGestureStarted = true;
            double dx = point.X - _workbenchLastPointer.X;
            double dy = point.Y - _workbenchLastPointer.Y;
            _workbenchLastPointer = point;

            switch (_workbenchGesture)
            {
                case WorkbenchGesture.Orbit:
                    _scene.OrbitPixels(dx, dy);
                    break;

                case WorkbenchGesture.Pan:
                    _scene.PanPixels(dx, dy, LabViewport.ActualHeight);
                    break;

                case WorkbenchGesture.Zoom:
                    _scene.ZoomByDrag(dy);
                    break;

                case WorkbenchGesture.ConnectPins:
                    WirePreviewLine.X1 = _workbenchDownPointer.X;
                    WirePreviewLine.Y1 = _workbenchDownPointer.Y;
                    WirePreviewLine.X2 = point.X;
                    WirePreviewLine.Y2 = point.Y;
                    WirePreviewLine.Visibility = Visibility.Visible;
                    SelectionLine.Text = "Wiring from " + _workbenchConnectingPin
                        + " — release on another terminal to connect the two.";
                    break;

                case WorkbenchGesture.MoveComponent:
                    Vector boardDelta = _scene.BoardDeltaFromPixels(
                        dx, dy, LabViewport.ActualHeight);
                    if (boardDelta.Length > 0.00001)
                        MoveSelectedBy(boardDelta.X, boardDelta.Y);
                    break;
            }

            e.Handled = true;
        }

        private void OnWorkbenchMouseUp(object sender, MouseButtonEventArgs e)
        {
            bool isGestureButton =
                (e.ChangedButton == MouseButton.Left
                    && (_workbenchGesture == WorkbenchGesture.Orbit
                        || _workbenchGesture == WorkbenchGesture.MoveComponent
                        || _workbenchGesture == WorkbenchGesture.ConnectPins))
                || (e.ChangedButton == MouseButton.Middle && _workbenchGesture == WorkbenchGesture.Pan)
                || (e.ChangedButton == MouseButton.Right && _workbenchGesture == WorkbenchGesture.Zoom);
            if (!isGestureButton) return;

            if (e.ChangedButton == MouseButton.Left
                && _workbenchGesture == WorkbenchGesture.MoveComponent
                && _workbenchGestureStarted)
                SnapSelectedToBreadboard();

            // A pin click only selects it. A pin drag that ends on a second pin
            // performs an actual CircuitGraph edit; scenery never implies a net.
            if (e.ChangedButton == MouseButton.Left
                && _workbenchGesture == WorkbenchGesture.ConnectPins
                && _workbenchGestureStarted)
            {
                Point point = e.GetPosition(LabViewport);
                PickedObject target = _scene.PickAt(point,
                    new Size(LabViewport.ActualWidth, LabViewport.ActualHeight));
                if (target.Hit && !target.Pin.IsEmpty
                    && !target.Pin.Equals(_workbenchConnectingPin))
                {
                    ConnectWorkbenchPins(_workbenchConnectingPin, target.Pin);
                }
                else
                {
                    SelectionLine.Text = "Wire cancelled: release on a different component terminal.";
                }
            }

            WirePreviewLine.Visibility = Visibility.Collapsed;
            _workbenchGesture = WorkbenchGesture.None;
            _workbenchMovingComponent = default(ComponentInstanceId);
            _workbenchConnectingPin = default(PinId);
            if (LabViewport.IsMouseCaptured)
                LabViewport.ReleaseMouseCapture();
            e.Handled = true;
        }

        private void OnWorkbenchLostMouseCapture(object sender, MouseEventArgs e)
        {
            WirePreviewLine.Visibility = Visibility.Collapsed;
            _workbenchGesture = WorkbenchGesture.None;
            _workbenchMovingComponent = default(ComponentInstanceId);
            _workbenchConnectingPin = default(PinId);
        }

        private void OnWorkbenchMouseWheel(object sender, MouseWheelEventArgs e)
        {
            _scene.ZoomByWheel(e.Delta);
            e.Handled = true;
        }

        private void OnWorkbenchKeyDown(object sender, KeyEventArgs e)
        {
            const double pitch = 2.54e-3;
            switch (e.Key)
            {
                case Key.Left:
                    MoveSelectedBy(-pitch, 0);
                    e.Handled = true;
                    break;
                case Key.Right:
                    MoveSelectedBy(pitch, 0);
                    e.Handled = true;
                    break;
                case Key.Up:
                    MoveSelectedBy(0, pitch);
                    e.Handled = true;
                    break;
                case Key.Down:
                    MoveSelectedBy(0, -pitch);
                    e.Handled = true;
                    break;
                case Key.R:
                    RotateSelected(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -90.0 : 90.0);
                    e.Handled = true;
                    break;
                case Key.Delete:
                    DeleteSelectedComponent();
                    e.Handled = true;
                    break;
                case Key.F:
                    _scene.FitWorkbench();
                    e.Handled = true;
                    break;
                case Key.D1:
                case Key.NumPad1:
                    _scene.SetCamera(LabScene3D.LabCameraPreset.Isometric, 55.0);
                    e.Handled = true;
                    break;
                case Key.D2:
                case Key.NumPad2:
                    _scene.SetCamera(LabScene3D.LabCameraPreset.Top, 0.0);
                    e.Handled = true;
                    break;
                case Key.D3:
                case Key.NumPad3:
                    _scene.SetCamera(LabScene3D.LabCameraPreset.Front, 0.0);
                    e.Handled = true;
                    break;
            }
        }

        private void OnDeleteSelected(object sender, RoutedEventArgs e)
        {
            DeleteSelectedComponent();
        }

        /// <summary>
        /// Deletes a physical component as one document edit: graph pins and
        /// nets, value record, and board placement are all updated together.
        /// The internal measurement probe is protected because it is owned by
        /// the instrument, not by the user's circuit.
        /// </summary>
        private void DeleteSelectedComponent()
        {
            if (_lastPicked.IsEmpty)
            {
                SelectionLine.Text = "Select a component first.";
                return;
            }

            if (_lastPicked.Equals(ProbeOwner))
            {
                SelectionLine.Text = "The internal ×10 probe is part of the measurement system and cannot be deleted here.";
                return;
            }

            ComponentInstance component = _graph.Component(_lastPicked);
            if (component == null)
            {
                SelectionLine.Text = "The selected component no longer exists.";
                return;
            }

            MessageBoxResult answer = MessageBox.Show(this,
                "Delete " + component.Reference + " (" + component.Id + ")?\n\n"
                + "Its terminals will be disconnected, and its saved value and placement will be removed.",
                "Delete circuit component",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
                return;

            ComponentInstanceId removed = _lastPicked;
            EditResult result = _editor.Remove(removed);
            if (!result.Ok)
            {
                ResultBox.Text = "The component was not deleted.\n\n" + result;
                return;
            }

            _placements.Remove(removed);
            _values.Remove(removed);
            _lastPicked = default(ComponentInstanceId);
            _lastPin = default(PinId);

            RefreshAfterConnectivityEdit();
            ShowValue(default(ComponentInstanceId));
            SelectionLine.Text = "Deleted " + component.Reference
                + ". Its pins were disconnected and the circuit model was rebuilt.";
            StatusLine.Text = "Removed " + component.Reference + " from the circuit and workbench.";
            ResultBox.Text = "COMPONENT REMOVED\n" + result + "\n\n"
                + NetlistText() + "\n"
                + (_editor.IsClean() ? "Graph validation: clean."
                    : "GRAPH ERRORS:\n" + ProblemsText());
        }

        /// <summary>
        /// Connects two picked terminals by editing the one authoritative
        /// CircuitGraph. Unconnected pins create a new net; one connected pin
        /// lends its net to the other; two different nets are merged while
        /// preserving the ground net as the survivor.
        /// </summary>
        private void ConnectWorkbenchPins(PinId first, PinId second)
        {
            if (first.IsEmpty || second.IsEmpty || first.Equals(second) || _editor == null)
                return;

            NetId firstNet = _graph.NetOf(first);
            NetId secondNet = _graph.NetOf(second);
            if (!firstNet.IsEmpty && firstNet.Equals(secondNet))
            {
                SelectionLine.Text = "These terminals are already electrically connected on " + firstNet + ".";
                return;
            }

            string operation;
            bool attemptedEdit = false;

            if (firstNet.IsEmpty && secondNet.IsEmpty)
            {
                NetId created = _editor.NextNetId();
                var add = _editor.AddNet(created);
                if (!add.Ok)
                {
                    SelectionLine.Text = "Could not create a wire net: " + add;
                    return;
                }

                attemptedEdit = true;
                var connectFirst = _editor.Connect(first, created);
                var connectSecond = connectFirst.Ok
                    ? _editor.Connect(second, created)
                    : connectFirst;
                operation = "Created " + created + ".\n"
                    + connectFirst + "\n" + connectSecond;
            }
            else if (firstNet.IsEmpty || secondNet.IsEmpty)
            {
                NetId destination = firstNet.IsEmpty ? secondNet : firstNet;
                PinId unconnected = firstNet.IsEmpty ? first : second;
                var connect = _editor.Connect(unconnected, destination);
                attemptedEdit = connect.Ok;
                operation = connect.ToString();
            }
            else
            {
                Net firstNode = _graph.Net(firstNet);
                Net secondNode = _graph.Net(secondNet);
                if (firstNode == null || secondNode == null)
                {
                    SelectionLine.Text = "Wire refused: one terminal refers to a net that no longer exists.";
                    return;
                }

                // Never merge ground into an ordinary net: keep the reference
                // node and move the ordinary net's pins into it.
                NetId from = secondNet;
                NetId into = firstNet;
                if (firstNode.IsGround && !secondNode.IsGround)
                {
                    from = secondNet;
                    into = firstNet;
                }
                else if (!firstNode.IsGround && secondNode.IsGround)
                {
                    from = firstNet;
                    into = secondNet;
                }

                var merge = _editor.MergeNets(from, into);
                attemptedEdit = merge.Ok;
                operation = "Merged " + from + " into " + into + ".\n" + merge;
            }

            if (attemptedEdit)
                RefreshAfterConnectivityEdit();

            _lastPin = second;
            _lastPicked = second.Owner;
            ShowValue(_lastPicked);
            SelectionLine.Text = "Terminal connection: " + first + " ↔ " + second
                + ". " + (attemptedEdit ? "CircuitGraph updated." : "No graph change was accepted.");
            ResultBox.Text = "DIRECT 3D TERMINAL WIRING\n"
                + operation + "\n\n"
                + NetlistText() + "\n"
                + (_editor.IsClean() ? "Graph validation: clean."
                    : "GRAPH ERRORS:\n" + ProblemsText());
        }

        /// <summary>
        /// Rebuilds the solver's element list after a netlist edit. This is
        /// essential: LabElements contain resolved node identities and cannot
        /// be left pointing at the topology from before the wire was moved.
        /// The measurement probe is then reattached to the newly selected
        /// measurement and reference nets.
        /// </summary>
        private void RefreshAfterConnectivityEdit()
        {
            RebuildElements();
            ResolveMeasurementNets();

            if (_graph.Component(ProbeOwner) != null)
            {
                if (!_measuredNet.IsEmpty)
                    _editor.Rewire(PinId.Of(ProbeOwner, "tip"), _measuredNet);
                if (!_groundNet.IsEmpty)
                    _editor.Rewire(PinId.Of(ProbeOwner, "ref"), _groundNet);
            }

            BuildProbe();
            try
            {
                _scene.Rebuild(_graph, _placements);
            }
            catch (InvalidOperationException ex)
            {
                StatusLine.Text = ex.Message;
            }

            RefreshNetChoices();
            GraphLine.Text = _graph.NetCount + " nets, " + _graph.ComponentCount
                + " components, " + _graph.PinConnectionCount + " connections";
        }

        /// <summary>
        /// A dropped part is aligned to the physical 0.1-inch board grid.
        /// This is a geometric placement aid only: it does not create or alter
        /// a net. Electrical connection still requires an explicit wire gesture.
        /// </summary>
        private void SnapSelectedToBreadboard()
        {
            if (_lastPicked.IsEmpty) return;
            Placement placement;
            if (!_placements.TryGetValue(_lastPicked, out placement)) return;

            ComponentInstance component = _graph.Component(_lastPicked);
            PartTemplate template = component == null ? null : PartLibrary.Find(component.Definition);
            if (template != null && template.Footprint != null)
            {
                Placement snapped;
                if (!BreadboardLayout.TrySnapPlacement(placement, template.Footprint, out snapped))
                {
                    SelectionLine.Text = "Drop refused: both leads must align to real 2.54 mm board holes. "
                        + "Use R to rotate by 90 degrees.";
                    return;
                }
                if (IsPlacementOccupied(snapped, template.Footprint, _lastPicked))
                {
                    SelectionLine.Text = "Not seated on board: the package overlaps another part "
                        + "or extends beyond the breadboard. It remains at its free bench position.";
                    return;
                }
                placement = snapped;
            }
            else
            {
                // The built-in measurement probe is not a catalogue package;
                // keep its legacy visual placement without inventing a footprint.
                const double pitch = BreadboardLayout.PitchM;
                double x = Math.Round(placement.X / (pitch * 0.5),
                    MidpointRounding.AwayFromZero) * (pitch * 0.5);
                double bestY = placement.Y;
                double bestDistance = double.MaxValue;
                for (int row = 0; row < BreadboardLayout.RowsPerField; row++)
                {
                    double y = BreadboardLayout.FirstRowYM + row * pitch;
                    double d1 = Math.Abs(placement.Y - y);
                    if (d1 < bestDistance) { bestDistance = d1; bestY = y; }
                    double d2 = Math.Abs(placement.Y + y);
                    if (d2 < bestDistance) { bestDistance = d2; bestY = -y; }
                }
                placement = new Placement(x, bestY, placement.Z, placement.RotationRadians);
            }

            _placements[_lastPicked] = placement;
            try
            {
                _scene.Rebuild(_graph, _placements);
                SelectionLine.Text = "Snapped " + _lastPicked
                    + " so its terminal centres coincide with the breadboard hole grid. "
                    + "Electrical nets were not changed.";
            }
            catch (InvalidOperationException ex)
            {
                StatusLine.Text = ex.Message;
            }
        }

        private void RotateSelected(double degrees)
        {
            if (_lastPicked.IsEmpty) return;
            Placement placement;
            if (!_placements.TryGetValue(_lastPicked, out placement)) return;

            placement.RotationRadians += degrees * Math.PI / 180.0;
            ComponentInstance component = _graph.Component(_lastPicked);
            PartTemplate template = component == null ? null : PartLibrary.Find(component.Definition);
            if (template != null && template.Footprint != null)
            {
                Placement snapped;
                if (!BreadboardLayout.TrySnapPlacement(placement, template.Footprint, out snapped))
                {
                    SelectionLine.Text = "This package cannot fit the breadboard holes at that angle. "
                        + "Through-hole parts rotate in 90-degree increments.";
                    return;
                }
                if (IsPlacementOccupied(snapped, template.Footprint, _lastPicked))
                {
                    SelectionLine.Text = "Rotation refused: the package would overlap another part "
                        + "or extend beyond the breadboard.";
                    return;
                }
                placement = snapped;
            }

            _placements[_lastPicked] = placement;
            try
            {
                _scene.Rebuild(_graph, _placements);
                SelectionLine.Text = "Rotated " + _lastPicked + " by "
                    + degrees.ToString("F0", System.Globalization.CultureInfo.InvariantCulture)
                    + "° and aligned both leads to the board grid. Electrical nets are unchanged.";
            }
            catch (InvalidOperationException ex)
            {
                StatusLine.Text = ex.Message;
            }
        }

        private void OnCameraFit(object sender, RoutedEventArgs e)
        {
            _scene.FitWorkbench();
            LabViewport.Focus();
        }
    }
}