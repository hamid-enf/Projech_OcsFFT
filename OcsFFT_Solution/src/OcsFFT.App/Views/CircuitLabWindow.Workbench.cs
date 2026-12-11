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
            MoveComponent
        }

        private WorkbenchGesture _workbenchGesture;
        private Point _workbenchLastPointer;
        private Point _workbenchDownPointer;
        private bool _workbenchGestureStarted;
        private ComponentInstanceId _workbenchMovingComponent;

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

            if (e.ChangedButton != MouseButton.Left) return;

            Point point = e.GetPosition(LabViewport);
            PickedObject hit = _scene.PickAt(point,
                new Size(LabViewport.ActualWidth, LabViewport.ActualHeight));

            _workbenchMovingComponent = default(ComponentInstanceId);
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
                        + ". Choose an electrical net in Connections to attach it.";
                    _workbenchGesture = WorkbenchGesture.None;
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

            if (_workbenchGesture == WorkbenchGesture.Orbit && e.LeftButton != MouseButtonState.Pressed)
                return;
            if (_workbenchGesture == WorkbenchGesture.MoveComponent && e.LeftButton != MouseButtonState.Pressed)
                return;
            if (_workbenchGesture == WorkbenchGesture.Pan && e.MiddleButton != MouseButtonState.Pressed)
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
            if (e.ChangedButton != MouseButton.Left && e.ChangedButton != MouseButton.Middle)
                return;

            _workbenchGesture = WorkbenchGesture.None;
            _workbenchMovingComponent = default(ComponentInstanceId);
            if (LabViewport.IsMouseCaptured)
                LabViewport.ReleaseMouseCapture();
            e.Handled = true;
        }

        private void OnWorkbenchLostMouseCapture(object sender, MouseEventArgs e)
        {
            _workbenchGesture = WorkbenchGesture.None;
            _workbenchMovingComponent = default(ComponentInstanceId);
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
                    RotateSelected(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -15.0 : 15.0);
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

        private void RotateSelected(double degrees)
        {
            if (_lastPicked.IsEmpty) return;
            Placement placement;
            if (!_placements.TryGetValue(_lastPicked, out placement)) return;

            placement.RotationRadians += degrees * Math.PI / 180.0;
            _placements[_lastPicked] = placement;
            try
            {
                _scene.Rebuild(_graph, _placements);
                SelectionLine.Text = "Rotated " + _lastPicked + " by "
                    + degrees.ToString("F0", System.Globalization.CultureInfo.InvariantCulture)
                    + "°. Electrical connectivity is unchanged.";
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