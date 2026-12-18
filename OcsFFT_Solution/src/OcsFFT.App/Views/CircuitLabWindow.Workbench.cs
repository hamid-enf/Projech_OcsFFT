// =====================================================================
// ENF OcsFFT — App / Views / CircuitLabWindow.Workbench.cs
// ---------------------------------------------------------------------
// Direct 3D workbench interaction. Gestures are mutually exclusive:
// right drag = orbit, Ctrl+left drag = zoom, middle drag = pan, left = select/move,
// wheel = zoom. A pin click selects the electrical terminal without moving it.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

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
            MoveBoard,
            Zoom,
            ConnectPins
        }

        private WorkbenchGesture _workbenchGesture;
        private Point _workbenchLastPointer;
        private Point _workbenchDownPointer;
        private bool _workbenchGestureStarted;

        private bool _wireToolMode;
        private bool _wireBendEditMode;
        private bool _suppressWireRouteSelection;
        private PinId _wireToolStartPin;
        private readonly List<WireRoutePoint> _wireToolBends =
            new List<WireRoutePoint>();
        private readonly List<Point> _wireToolScreenAnchors =
            new List<Point>();
        private Point _wireToolLastAnchorScreen;
        private WireRouteId _selectedWireRouteId;
        private ComponentInstanceId _workbenchMovingComponent;
        private PinId _workbenchConnectingPin;

        private void OnWorkbenchMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_jumperDragOriginal != null) { e.Handled = true; return; }
            if(_movingInstrument!=null) { e.Handled=true; return; }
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
                _workbenchGesture = WorkbenchGesture.Orbit;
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
            if(_referencePlacementArmed) { PlaceVoltageReference(point); e.Handled=true; return; }
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                _workbenchGesture = WorkbenchGesture.Zoom;
                _workbenchLastPointer = point;
                _workbenchDownPointer = point;
                _workbenchGestureStarted = false;
                LabViewport.Focus();
                LabViewport.CaptureMouse();
                e.Handled = true;
                return;
            }
            // Handle empty space before armed lead handlers can consume it.
            // A background click dismisses UI, never disconnects an instrument.
            // One hit test serves both the empty-space check and the selection
            // below: the scene is not rebuilt between them, so the result is identical.
            PickedObject pointerHit = default(PickedObject);
            bool pointerHitKnown = false;
            if(!_wireToolMode&&!_wireBendEditMode)
            {
                pointerHit=_scene.PickAt(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight));
                pointerHitKnown=true;
            }
            if(pointerHitKnown&&!pointerHit.Hit)
            {
                DismissWorkbenchPanels(); _workbenchGesture=WorkbenchGesture.None;
                e.Handled=true; return;
            }
            if(_scopeTipChannel!=0)
            { HandleScopeTipClick(point); e.Handled=true; return; }
            if(_generatorTipChannel!=0)
            { HandleGeneratorTipClick(point); e.Handled=true; return; }
            if (_supplyTipChannel != 0)
            {
                HandleSupplyTipClick(point); e.Handled=true; return;
            }
            if (HandleJumperRetargetClick(point)) { e.Handled = true; return; }
            if (_wireToolMode)
            {
                HandleWireToolClick(point);
                LabViewport.Focus();
                e.Handled = true;
                return;
            }
            if (_wireBendEditMode)
            {
                HandleWireBendEditClick(point);
                LabViewport.Focus();
                e.Handled = true;
                return;
            }

            WirePreviewLine.Visibility = Visibility.Collapsed;
            PickedObject hit = pointerHitKnown ? pointerHit : _scene.PickAt(point,
                new Size(LabViewport.ActualWidth, LabViewport.ActualHeight));

            if(string.IsNullOrEmpty(hit.JumperId)||hit.JumperId.StartsWith("$",StringComparison.Ordinal)) CompactWireSelection.Visibility=Visibility.Collapsed;
            if (hit.Hit && TryBeginJumperBendDrag(hit.JumperId, point)) { e.Handled = true; return; }
            _selectedBenchInstrument=null;
            if(hit.Hit&&BeginInstrumentMove(hit.JumperId,point)) { e.Handled=true; return; }
            if(hit.Hit&&hit.JumperId!=null&&hit.JumperId.StartsWith("$scope",StringComparison.Ordinal))
            {
                SelectScopeHit(hit.JumperId);
                if(_scopeTipChannel!=0) { _supplyTipDown=point; _supplyTipDragging=false; LabViewport.CaptureMouse(); }
                e.Handled=true; return;
            }
            if(hit.Hit&&hit.JumperId!=null&&hit.JumperId.StartsWith("$generator",StringComparison.Ordinal))
            {
                SelectGeneratorHit(hit.JumperId);
                if(_generatorTipChannel!=0) { _supplyTipDown=point; _supplyTipDragging=false; LabViewport.CaptureMouse(); }
                e.Handled=true; return;
            }
            if (hit.Hit && hit.JumperId != null && hit.JumperId.StartsWith("$supply",StringComparison.Ordinal))
            {
                SelectSupplyHit(hit.JumperId);
                if(_supplyTipChannel!=0) { _supplyTipDown=point; _supplyTipDragging=false; LabViewport.CaptureMouse(); }
                e.Handled=true; return;
            }
            _workbenchMovingComponent = default(ComponentInstanceId);
            _workbenchConnectingPin = default(PinId);
            _selectedJumperId = null;
            if (hit.Hit && !string.IsNullOrEmpty(hit.JumperId))
            {
                _selectedJumperId = hit.JumperId;
                ShowJumperSettings(hit.JumperId);
                _lastPicked = default(ComponentInstanceId);
                _lastPin = default(PinId);
                _workbenchGesture = WorkbenchGesture.None;
                SelectionLine.Text = "Selected " + hit.JumperId + ". Delete removes the physical and electrical jumper.";
            }
            else if (hit.Hit && hit.BoardHit)
            {
                SelectWorkbenchBoard(hit.Board);
                BeginBoardDrag(hit.Board,point);
                _workbenchGesture = WorkbenchGesture.MoveBoard;
            }
            else if (hit.Hit)
            {
                ComponentInstance component = _graph.Component(hit.Component);
                string name = component == null ? hit.Component.Value : component.Reference;
                _lastPicked = hit.Component;
                _lastPin = hit.Pin;
                ShowValue(_lastPicked);

                if (hit.Pin.IsEmpty)
                {
                    SelectionLine.Text = "Selected " + name + " (" + hit.Component
                        + "). Drag to move; Space: 90° board orientation; Ctrl+Space: 180° half-turn (swaps terminal positions on polarized parts); Shift reverses.";
                    if (e.ClickCount >= 2)
                    {
                        Placement focus;
                        if (_placements.TryGetValue(hit.Component, out focus))
                            _scene.FocusPlacement(focus);
                        e.Handled = true;
                        return;
                    }

                    _workbenchMovingComponent = hit.Component;
                    BeginComponentDrag(hit.Component);
                    _workbenchGesture = WorkbenchGesture.MoveComponent;
                }
                else
                {
                    SelectionLine.Text = "Selected terminal " + hit.Pin + " of " + name
                        + ". Space rotates 90° about this exact aperture; Ctrl+Space turns 180° about the package centre (physical polarity is reversed where applicable). Drag to another terminal to create or join a net.";
                    _workbenchConnectingPin = hit.Pin;
                    _workbenchGesture = WorkbenchGesture.ConnectPins;
                }
            }
            else
            {
                _workbenchGesture = WorkbenchGesture.None;
                CompactWireSelection.Visibility=Visibility.Collapsed;
                SelectionLine.Text = "Left: select / move · Right-drag: orbit · Ctrl+left: zoom · Middle: pan";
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
            if (MoveJumperBendDrag(e.GetPosition(LabViewport), e.LeftButton)) { e.Handled = true; return; }
            if(_movingInstrument!=null) { MoveInstrument(e.GetPosition(LabViewport)); e.Handled=true; return; }
            if(_scopeTipChannel!=0&&_workbenchGesture==WorkbenchGesture.None)
            {
                Point pointer=e.GetPosition(LabViewport);
                if(_supplyTipDown.HasValue&&e.LeftButton==MouseButtonState.Pressed&&(pointer-_supplyTipDown.Value).Length>4) _supplyTipDragging=true;
                PreviewScopeAttachment(pointer); e.Handled=true; return;
            }
            if(_generatorTipChannel!=0&&_workbenchGesture==WorkbenchGesture.None)
            {
                Point pointer=e.GetPosition(LabViewport);
                if(_supplyTipDown.HasValue&&e.LeftButton==MouseButtonState.Pressed
                    &&(pointer-_supplyTipDown.Value).Length>4) _supplyTipDragging=true;
                PreviewGeneratorAttachment(pointer); e.Handled=true; return;
            }
            if(_supplyTipChannel!=0 && _workbenchGesture==WorkbenchGesture.None)
            {
                Point pointer=e.GetPosition(LabViewport);
                if(_supplyTipDown.HasValue&&e.LeftButton==MouseButtonState.Pressed
                    &&(pointer-_supplyTipDown.Value).Length>4) _supplyTipDragging=true;
                PreviewSupplyAttachment(pointer); e.Handled=true; return;
            }
            if (_wireToolMode && (!_wireToolStartPin.IsEmpty || _jumperStart.HasValue)
                && _workbenchGesture == WorkbenchGesture.None)
            {
                UpdateWireToolPreview(e.GetPosition(LabViewport));
                e.Handled = true;
                return;
            }
            if (_workbenchGesture == WorkbenchGesture.None) return;

            if ((_workbenchGesture == WorkbenchGesture.MoveBoard
                 || _workbenchGesture == WorkbenchGesture.MoveComponent
                 || _workbenchGesture == WorkbenchGesture.ConnectPins)
                && e.LeftButton != MouseButtonState.Pressed)
                return;
            if (_workbenchGesture == WorkbenchGesture.Pan && e.MiddleButton != MouseButtonState.Pressed)
                return;
            if (_workbenchGesture == WorkbenchGesture.Orbit && e.RightButton != MouseButtonState.Pressed)
                return;
            if (_workbenchGesture == WorkbenchGesture.Zoom && e.LeftButton != MouseButtonState.Pressed)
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
                    _scene.PanPixels(dx, dy, LabViewport.ActualWidth);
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

                case WorkbenchGesture.MoveBoard:
                    PreviewBoardDrag(point);
                    break;

                case WorkbenchGesture.MoveComponent:
                    PreviewComponentDragAt(point);
                    break;
            }

            e.Handled = true;
        }

        private void OnWorkbenchMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && FinishJumperBendDrag()) { e.Handled = true; return; }
            if(_movingInstrument!=null&&e.ChangedButton==MouseButton.Left) { FinishInstrumentMove(false); e.Handled=true; return; }
            if(e.ChangedButton==MouseButton.Left&&_supplyTipDown.HasValue)
            {
                bool dragged=_supplyTipDragging; _supplyTipDown=null; _supplyTipDragging=false;
                if(dragged&&_scopeTipChannel!=0) HandleScopeTipClick(e.GetPosition(LabViewport));
                if(dragged&&_generatorTipChannel!=0) HandleGeneratorTipClick(e.GetPosition(LabViewport));
                if(dragged&&_supplyTipChannel!=0) HandleSupplyTipClick(e.GetPosition(LabViewport));
                if(LabViewport.IsMouseCaptured) LabViewport.ReleaseMouseCapture();
                e.Handled=true; return;
            }
            bool isGestureButton =
                (e.ChangedButton == MouseButton.Left
                    && (_workbenchGesture == WorkbenchGesture.Zoom
                        || _workbenchGesture == WorkbenchGesture.MoveBoard
                        || _workbenchGesture == WorkbenchGesture.MoveComponent
                        || _workbenchGesture == WorkbenchGesture.ConnectPins))
                || (e.ChangedButton == MouseButton.Middle && _workbenchGesture == WorkbenchGesture.Pan)
                || (e.ChangedButton == MouseButton.Right && _workbenchGesture == WorkbenchGesture.Orbit);
            if (!isGestureButton) return;

            if (e.ChangedButton == MouseButton.Left
                && _workbenchGesture == WorkbenchGesture.MoveComponent
                && _workbenchGestureStarted)
                FinishComponentDrag();
            if(e.ChangedButton==MouseButton.Left&&_workbenchGesture==WorkbenchGesture.MoveBoard)
            {
                if(_workbenchGestureStarted) FinishBoardDrag(e.GetPosition(LabViewport));
                else CancelBoardDrag();
            }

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
            CancelJumperBendDrag(false);
            if(_movingInstrument!=null) FinishInstrumentMove(true);
            _supplyTipDown=null; _supplyTipDragging=false;
            CancelComponentDrag();
            CancelBoardDrag();
            WirePreviewLine.Visibility = Visibility.Collapsed;
            _workbenchGesture = WorkbenchGesture.None;
            _workbenchMovingComponent = default(ComponentInstanceId);
            _workbenchConnectingPin = default(PinId);
        }

        private void OnWorkbenchMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_jumperDragOriginal != null) CancelJumperBendDrag(true);
            if(_movingInstrument!=null) FinishInstrumentMove(true);
            if(_boardDrag!=null)
            {
                CancelBoardDrag();
                _workbenchGesture=WorkbenchGesture.None;
                if(LabViewport.IsMouseCaptured) LabViewport.ReleaseMouseCapture();
            }
            // A changed camera changes the pointer ray. Cancel the old anchor
            // before zooming rather than moving a package on the next event.
            if(!_componentDragOwner.IsEmpty)
            {
                CancelComponentDrag();
                _workbenchGesture=WorkbenchGesture.None;
                _workbenchMovingComponent=default(ComponentInstanceId);
                if(LabViewport.IsMouseCaptured) LabViewport.ReleaseMouseCapture();
                SelectionLine.Text="Component drag cancelled before zoom; original contacts retained.";
            }
            _scene.ZoomByWheel(e.Delta);
            e.Handled = true;
        }

        private void OnWorkbenchKeyDown(object sender, KeyEventArgs e)
        {
            if(e.Key==Key.Escape&&_referencePlacementArmed) { _referencePlacementArmed=false; StatusLine.Text="Reference placement cancelled."; e.Handled=true; return; }
            if((!_componentDragOwner.IsEmpty||_movingInstrument!=null||_boardDrag!=null) && e.Key!=Key.Escape)
            {
                SelectionLine.Text="Finish or cancel dragging before keyboard edits or camera navigation.";
                e.Handled=true;
                return;
            }
            if(TryAdjustSelectedPotentiometer(e)) return;
            const double pitch = 2.54e-3;
            switch (e.Key)
            {
                case Key.Escape:
                    if (_jumperRetargetSource != null) { CancelJumperRetarget(); e.Handled = true; return; }
                    if (_jumperDragOriginal != null) { CancelJumperBendDrag(true); e.Handled = true; return; }
                    if(_movingInstrument!=null) { FinishInstrumentMove(true); e.Handled=true; return; }
                    CancelSupplyAttachment();
                    CancelGeneratorAttachment(); CancelScopeAttachment();
                    if (_wireToolMode)
                    {
                        CancelWireToolPath();
                        SelectionLine.Text = "Current wire path cancelled. Wire tool remains active.";
                    }
                    else if (_wireBendEditMode)
                    {
                        _wireBendEditMode = false;
                        if (WireBendEditButton != null)
                        {
                            WireBendEditButton.Content = "Edit path bends";
                            WireBendEditButton.Background = SystemColors.ControlBrush;
                        }
                        StatusLine.Text = "Wire path edit finished.";
                    }
                    else
                    {
                        _workbenchGesture = WorkbenchGesture.None;
                        _workbenchMovingComponent = default(ComponentInstanceId);
                        _workbenchConnectingPin = default(PinId);
                        WirePreviewLine.Visibility = Visibility.Collapsed;
                    }
                    CancelComponentDrag();
                    _workbenchGesture = WorkbenchGesture.None;
                    CancelBoardDrag();
                    if (LabViewport.IsMouseCaptured) LabViewport.ReleaseMouseCapture();
                    e.Handled = true;
                    break;
                case Key.Back:
                    if (_wireBendEditMode)
                    {
                        RemoveLastWireBend();
                        e.Handled = true;
                    }
                    break;
                case Key.Left:
                case Key.A:
                case Key.Right:
                case Key.D:
                case Key.Up:
                case Key.W:
                case Key.Down:
                case Key.S:
                    double horizontal=(e.Key==Key.Left||e.Key==Key.A)?-1:(e.Key==Key.Right||e.Key==Key.D)?1:0;
                    double vertical=(e.Key==Key.Up||e.Key==Key.W)?1:(e.Key==Key.Down||e.Key==Key.S)?-1:0;
                    if((Keyboard.Modifiers&ModifierKeys.Control)!=0) MoveSelectedBy(horizontal*pitch,vertical*pitch);
                    else StartWorkbenchNavigation();
                    e.Handled=true;
                    break;
                case Key.Space:
                case Key.R:
                    // Space changes installation orientation, not arbitrary CAD heading.
                    // Ctrl+Space performs a 180-degree body flip for deliberate polarity reversal.
                    bool reverse=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
                    bool halfTurn=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
                    double turn=halfTurn?(reverse?-180.0:180.0):(reverse?-90.0:90.0);
                    if(!RotateBenchInstrument(turn)) RotateSelected(turn);
                    e.Handled = true;
                    break;
                case Key.Delete:
                    if (!string.IsNullOrEmpty(_selectedJumperId)) DeleteSelectedJumper();
                    else DeleteSelectedComponent();
                    e.Handled = true;
                    break;
                case Key.I:
                    ShowSelectedNativePoseReview();
                    e.Handled = true;
                    break;
                case Key.F:
                    _scene.FitWorkbench(_breadboards, _placements);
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
        { LabLogOperation();
            DeleteSelectedComponent();
        }

        private void OnInsertSelectedPin(object sender, RoutedEventArgs e)
        { LabLogOperation();
            InsertSelectedPinIntoBreadboard();
        }

        private void OnDisconnectSelectedPin(object sender, RoutedEventArgs e)
        { LabLogOperation();
            DisconnectSelectedPin();
        }

        /// <summary>
        /// Rebinds the board selector to the document's current instances.
        /// Selection events are suppressed while the items are being rebuilt.
        /// </summary>
        private void RefreshBreadboardChoices(BoardId selected)
        {
            if (BreadboardCombo == null) return;

            _suppressBoardSelection = true;
            try
            {
                BreadboardCombo.Items.Clear();
                int selectedIndex = -1;
                IReadOnlyList<BreadboardInstance> boards = _breadboards == null
                    ? new List<BreadboardInstance>() : _breadboards.Boards;
                for (int i = 0; i < boards.Count; i++)
                {
                    BreadboardCombo.Items.Add(boards[i]);
                    if (boards[i].Id.Equals(selected))
                        selectedIndex = i;
                }

                if (selectedIndex < 0 && BreadboardCombo.Items.Count > 0)
                    selectedIndex = 0;
                BreadboardCombo.SelectedIndex = selectedIndex;

                BreadboardInstance active = BreadboardCombo.SelectedItem as BreadboardInstance;
                if (active != null)
                {
                    _activeBoardId = active.Id;
                    _breadboardProfile = active.ElectricalProfile;
                    UpdateBreadboardProfileFields();
                    RefreshBoardGeometryFields();
                    _scene.SelectedBoard = active.Id;
                }
            }
            finally
            {
                _suppressBoardSelection = false;
            }
        }

        private void OnBreadboardSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressBoardSelection) return;
            BreadboardInstance selected = BreadboardCombo == null
                ? null : BreadboardCombo.SelectedItem as BreadboardInstance;
            if (selected == null) return;

            _lastPicked = default(ComponentInstanceId);
            _lastPin = default(PinId);
            _activeBoardId = selected.Id;
            _breadboardProfile = selected.ElectricalProfile;
            UpdateBreadboardProfileFields();
            RefreshBoardGeometryFields();
            _scene.SelectedBoard = selected.Id;
            _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);

            if (SceneNote != null)
                SceneNote.Text = _scene.PickableCount + " pickable objects · "
                    + _breadboards.Count + " board(s) · active: " + selected.Name;
            StatusLine.Text = "Active board: " + selected.Name
                + ". Placement and physical pin insertion now use this board's local grid.";
            LabViewport.Focus();
        }

        private void OnAddBreadboard(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_breadboards == null)
                _breadboards = BreadboardWorkspace.CreateDefault(_breadboardProfile);

            int ordinal = 1;
            BoardId id;
            do
            {
                id = new BoardId("board.extra." + ordinal.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
                ordinal++;
            }
            while (_breadboards.Contains(id));

            // Keep the main instrument rack clear. Four columns with 190 mm
            // pitch and unlimited rows fit 10–20 boards on the expanded ESD mat.
            int slot = Math.Max(0, _breadboards.Count - 1);
            int column = slot % 4;
            int row = slot / 4;
            var placement = new Placement(
                0.22 + column * 0.19,
                -0.20 - row * 0.09,
                0.0, 0.0);

            BreadboardInstance profileSource;
            BreadboardElectricalProfile profile = _breadboards.TryGet(
                _activeBoardId, out profileSource)
                ? profileSource.ElectricalProfile : _breadboardProfile;
            var board = new BreadboardInstance(id,
                "Breadboard " + (_breadboards.Count + 1).ToString(
                    System.Globalization.CultureInfo.InvariantCulture),
                BreadboardInstance.FullSize830DefinitionId,
                placement, profile);
            _breadboards.Add(board);

            BoardId previous = _activeBoardId;
            try
            {
                _activeBoardId = id;
                RefreshBreadboardChoices(id);
                _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
                _scene.FitWorkbench(_breadboards, _placements);
                SceneNote.Text = _scene.PickableCount + " pickable objects · "
                    + _breadboards.Count + " board(s) · active: " + board.Name;
                StatusLine.Text = "Added " + board.Name + ". Select parts from the library to place "
                    + "them on this board, then seat each terminal explicitly.";
                LabViewport.Focus();
            }
            catch (InvalidOperationException ex)
            {
                LabLogException(ex);
                _breadboards.Remove(id);
                _activeBoardId = previous;
                RefreshBreadboardChoices(previous);
                StatusLine.Text = "Could not add " + board.Name + ": " + ex.Message;
            }
        }

        private bool TryGetActiveBreadboard(out BreadboardInstance board)
        {
            board = null;
            return _breadboards != null && _breadboards.TryGet(_activeBoardId, out board);
        }

        private void RefreshWireRouteChoices(WireRouteId selected)
        {
            if (WireRouteCombo == null) return;

            _suppressWireRouteSelection = true;
            try
            {
                WireRouteCombo.Items.Clear();
                int selectedIndex = -1;
                IReadOnlyList<WireRoute> routes = _wireRoutes == null
                    ? new List<WireRoute>() : _wireRoutes.Routes;
                for (int i = 0; i < routes.Count; i++)
                {
                    WireRoute route = routes[i];
                    WireRouteCombo.Items.Add(route.Id.Value);
                    if (route.Id.Equals(selected))
                        selectedIndex = i;
                }

                WireRouteCombo.SelectedIndex = selectedIndex;
                if (selectedIndex >= 0)
                    ShowWireRoute(routes[selectedIndex]);
                else
                {
                    _selectedWireRouteId = default(WireRouteId);
                    WireRouteNote.Text = routes.Count == 0
                        ? "No saved routes. Activate Wire tool, choose a source pin, add bends on empty space, then choose a destination pin."
                        : "Select a route to edit its appearance or clear its bends.";
                }
            }
            finally
            {
                _suppressWireRouteSelection = false;
            }
        }

        private void OnWireRouteSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressWireRouteSelection || WireRouteCombo == null) return;
            string id = WireRouteCombo.SelectedItem as string;
            if (string.IsNullOrEmpty(id))
            {
                _selectedWireRouteId = default(WireRouteId);
                return;
            }

            WireRoute route;
            var routeId = new WireRouteId(id);
            if (_wireRoutes != null && _wireRoutes.TryGet(routeId, out route))
                ShowWireRoute(route);
        }

        private void ShowWireRoute(WireRoute route)
        {
            if (route == null) return;
            _selectedWireRouteId = route.Id;
            WireColorBox.Text = "#" + route.ColorArgb.ToString("X8",
                System.Globalization.CultureInfo.InvariantCulture);
            WireRadiusBox.Text = (route.RadiusMetres * 1000.0).ToString("F3",
                System.Globalization.CultureInfo.InvariantCulture);
            if (WireRoutingModeCombo != null)
                WireRoutingModeCombo.SelectedIndex =
                    route.Mode==WireRoutingMode.SmoothCurve?0:route.Mode==WireRoutingMode.Polyline?1:(int)route.Mode;
            WireRouteNote.Text = route.StartPin + "  ↔  " + route.EndPin
                + " · " + route.Mode
                + " · " + route.ControlPoints.Count + " bend point(s)";
        }

        private bool TryGetSelectedWireRoute(out WireRoute route)
        {
            route = null;
            return !_selectedWireRouteId.IsEmpty
                && _wireRoutes != null
                && _wireRoutes.TryGet(_selectedWireRouteId, out route);
        }

        private void OnApplyWireAppearance(object sender, RoutedEventArgs e)
        { LabLogOperation();
            WireRoute route;
            if (!TryGetSelectedWireRoute(out route))
            {
                StatusLine.Text = "Select a saved wire route first.";
                return;
            }

            try
            {
                int index=WireRoutingModeCombo==null?0:Math.Max(0,WireRoutingModeCombo.SelectedIndex);
                WireRoutingMode mode=index==0?WireRoutingMode.SmoothCurve:index==1?WireRoutingMode.Polyline:(WireRoutingMode)index;
                var input=WireAppearanceInput.Parse(WireColorBox.Text,WireRadiusBox.Text,mode);
                var source=SnapshotBenchDocument();
                PublishWirePathDraft(input.Prepare(source,route.Id),source);
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                LabLogException(error);
                StatusLine.Text="Wire appearance refused: "+error.Message;
            }
        }

        private void OnToggleWireBendEditMode(object sender, RoutedEventArgs e)
        { LabLogOperation();
            WireRoute route;
            if (!TryGetSelectedWireRoute(out route))
            {
                _wireBendEditMode = false;
                StatusLine.Text = "Select a saved wire route before editing its path.";
                return;
            }

            _wireBendEditMode = !_wireBendEditMode;
            if (_wireBendEditMode && _wireToolMode)
            {
                _wireToolMode = false;
                CancelWireToolPath();
                if (WireToolButton != null)
                {
                    WireToolButton.Content = "⌁";
                    WireToolButton.Background = SystemColors.ControlBrush;
                }
            }
            if (WireBendEditButton != null)
            {
                WireBendEditButton.Content = _wireBendEditMode
                    ? "Finish path edit" : "Edit path bends";
                WireBendEditButton.Background = _wireBendEditMode
                    ? new SolidColorBrush(Color.FromRgb(57, 111, 153))
                    : SystemColors.ControlBrush;
            }

            StatusLine.Text = _wireBendEditMode
                ? "Path edit active: click empty workbench space to append bend points. Backspace removes the last point; Esc finishes."
                : "Wire path edit finished.";
            LabViewport.Focus();
        }

        private void HandleWireBendEditClick(Point point)
        {
            WireRoute route;
            if (!TryGetSelectedWireRoute(out route))
            {
                _wireBendEditMode = false;
                StatusLine.Text = "The selected route no longer exists. Path edit cancelled.";
                return;
            }

            PickedObject hit = _scene.PickAt(point,
                new Size(LabViewport.ActualWidth, LabViewport.ActualHeight));
            if (hit.Hit && !hit.Pin.IsEmpty)
            {
                StatusLine.Text = "Path-edit mode adds bends on empty workbench space. Use Wire tool to change route endpoints.";
                return;
            }

            BreadboardInstance board;
            double planeZ = _breadboards != null
                && _breadboards.TryGet(_activeBoardId, out board)
                    ? board.Placement.Z + 0.010 : 0.010;
            try
            {
                if(!_scene.TryCaptureWorkbenchProjection(
                    new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),out var frame))
                    throw new ArgumentException("No finite perspective frame available for authored bend click.");
                var source=SnapshotBenchDocument();
                var draft=WirePointerAppend.Prepare(source,route.Id,frame,point.X,point.Y,planeZ);
                PublishWirePathDraft(draft,source);
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                LabLogException(error);
                StatusLine.Text="Bend point refused: "+error.Message;
            }
        }

        private void RemoveLastWireBend()
        {
            WireRoute route;
            if (!TryGetSelectedWireRoute(out route)) return;
            if (route.ControlPoints.Count == 0)
            {
                StatusLine.Text = "The selected route has no bend points.";
                return;
            }

            ApplySelectedWirePathEdit(WirePathEdit.Remove(route.ControlPoints.Count-1));
        }

        private void OnClearWireBends(object sender, RoutedEventArgs e)
        { LabLogOperation(); ApplySelectedWirePathEdit(WirePathEdit.Clear()); }

        private void OnDeleteWireRoute(object sender, RoutedEventArgs e)
        { LabLogOperation();
            WireRoute route;
            if (!TryGetSelectedWireRoute(out route))
            {
                StatusLine.Text = "Select a saved wire route first.";
                return;
            }

            WireRouteId removed = route.Id;
            _wireRoutes.Remove(removed);
            _selectedWireRouteId = default(WireRouteId);
            _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
            RefreshWireRouteChoices(default(WireRouteId));
            _wireBendEditMode = false;
            if (WireBendEditButton != null)
            {
                WireBendEditButton.Content = "Edit path bends";
                WireBendEditButton.Background = SystemColors.ControlBrush;
            }
            StatusLine.Text = "Deleted custom path " + removed
                + ". The electrical connection remains in CircuitGraph; the scene now displays its automatic route.";
        }

        private void OnToggleWireTool(object sender, RoutedEventArgs e)
        { LabLogOperation();
            CancelSupplyAttachment(); CancelGeneratorAttachment(); CancelScopeAttachment();
            _wireToolMode = !_wireToolMode;
            if (_wireToolMode && _wireBendEditMode)
            {
                _wireBendEditMode = false;
                if (WireBendEditButton != null)
                {
                    WireBendEditButton.Content = "Edit path bends";
                    WireBendEditButton.Background = SystemColors.ControlBrush;
                }
            }
            if (!_wireToolMode)
                CancelWireToolPath();

            if (WireToolButton != null)
            {
                WireToolButton.Content = _wireToolMode ? "⌁ ●" : "⌁";
                WireToolButton.Background = _wireToolMode
                    ? new SolidColorBrush(Color.FromRgb(57, 111, 153))
                    : SystemColors.ControlBrush;
            }

            StatusLine.Text = _wireToolMode
                ? "Wire tool active: click a source pin, click empty workbench space for bend points, then click a destination pin. Esc cancels the current route."
                : "Wire tool deactivated.";
            LabViewport.Focus();
        }

        private void CancelWireToolPath()
        {
            bool hadJumperStart = _jumperStart.HasValue;
            _jumperStart = null;
            _jumperBends.Clear();
            _scene.JumperStart = null;
            if (hadJumperStart)
                _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
            _wireToolStartPin = default(PinId);
            _wireToolBends.Clear();
            _wireToolScreenAnchors.Clear();
            _wireToolLastAnchorScreen = new Point();
            WirePreviewLine.Visibility = Visibility.Collapsed;
            WirePreviewPolyline.Visibility = Visibility.Collapsed;
            WirePreviewPolyline.Points = new PointCollection();
        }

        private void HandleWireToolClick(Point point)
        {
            PickedObject hit = _scene.PickAt(point,
                new Size(LabViewport.ActualWidth, LabViewport.ActualHeight));
            if(hit.JumperId!=null&&(hit.JumperId.StartsWith("$supply",StringComparison.Ordinal)||hit.JumperId.StartsWith("$generator",StringComparison.Ordinal)||hit.JumperId.StartsWith("$scope",StringComparison.Ordinal)))
                hit=_scene.PickAt(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),true);
            if (TryHandleHoleJumperClick(point, hit)) return;
            if (hit.Hit && !hit.Pin.IsEmpty)
            {
                if (_wireToolStartPin.IsEmpty)
                {
                    _wireToolStartPin = hit.Pin;
                    _wireToolBends.Clear();
                    _wireToolScreenAnchors.Clear();
                    _wireToolScreenAnchors.Add(point);
                    _wireToolLastAnchorScreen = point;
                    WirePreviewLine.X1 = point.X;
                    WirePreviewLine.Y1 = point.Y;
                    WirePreviewLine.X2 = point.X;
                    WirePreviewLine.Y2 = point.Y;
                    WirePreviewLine.Visibility = Visibility.Visible;
                    SelectionLine.Text = "Wire source: " + hit.Pin
                        + ". Click empty space to add bends, or another terminal to finish.";
                    return;
                }

                if (hit.Pin.Equals(_wireToolStartPin))
                {
                    CancelWireToolPath();
                    SelectionLine.Text = "Current wire path cancelled.";
                    return;
                }

                PinId start = _wireToolStartPin;
                var bends = new List<WireRoutePoint>(_wireToolBends);
                ConnectWorkbenchPins(start, hit.Pin, bends);
                CancelWireToolPath();
                return;
            }

            if (_wireToolStartPin.IsEmpty)
            {
                SelectionLine.Text = "Wire tool: select a source terminal first.";
                return;
            }

            BreadboardInstance board;
            double planeZ = _breadboards != null
                && _breadboards.TryGet(_activeBoardId, out board)
                    ? board.Placement.Z + 0.010 : 0.010;
            Point3D worldPoint;
            if (!_scene.TryProjectToWorkbenchPlane(point,
                new Size(LabViewport.ActualWidth, LabViewport.ActualHeight),
                planeZ, out worldPoint))
            {
                StatusLine.Text = "Could not project this pointer position onto the workbench plane.";
                return;
            }

            if (_wireToolBends.Count > 0)
            {
                WireRoutePoint previous = _wireToolBends[_wireToolBends.Count - 1];
                double dx = worldPoint.X - previous.X;
                double dy = worldPoint.Y - previous.Y;
                double dz = worldPoint.Z - previous.Z;
                if (dx * dx + dy * dy + dz * dz < 1e-8)
                    return;
            }

            _wireToolBends.Add(new WireRoutePoint(worldPoint.X,
                worldPoint.Y, worldPoint.Z));
            _wireToolScreenAnchors.Add(point);
            _wireToolLastAnchorScreen = point;
            WirePreviewLine.X1 = point.X;
            WirePreviewLine.Y1 = point.Y;
            WirePreviewLine.X2 = point.X;
            WirePreviewLine.Y2 = point.Y;
            WirePreviewLine.Visibility = Visibility.Visible;
            SelectionLine.Text = "Added bend point " + _wireToolBends.Count
                + ". Continue clicking empty space, or click a destination terminal.";
        }

        private void UpdateWireToolPreview(Point cursor)
        {
            var preview = new PointCollection();
            for (int i = 0; i < _wireToolScreenAnchors.Count; i++)
                preview.Add(_wireToolScreenAnchors[i]);
            preview.Add(cursor);
            WirePreviewPolyline.Points = preview;
            WirePreviewPolyline.Visibility = Visibility.Visible;
        }

        private void OnMoveBoardLeft(object sender, RoutedEventArgs e)
        { LabLogOperation();
            MoveActiveBreadboard(-0.010, 0.0, 0.0);
        }

        private void OnMoveBoardRight(object sender, RoutedEventArgs e)
        { LabLogOperation();
            MoveActiveBreadboard(0.010, 0.0, 0.0);
        }

        private void OnMoveBoardUp(object sender, RoutedEventArgs e)
        { LabLogOperation();
            MoveActiveBreadboard(0.0, 0.010, 0.0);
        }

        private void OnMoveBoardDown(object sender, RoutedEventArgs e)
        { LabLogOperation();
            MoveActiveBreadboard(0.0, -0.010, 0.0);
        }

        private void OnRotateBoard(object sender, RoutedEventArgs e)
        { LabLogOperation();
            // A breadboard is a rectangular hole lattice: its orientation is
            // a multiple of 90° only. The old 45° step put the whole board
            // diagonal, and every part seated afterwards necessarily landed
            // at 45° (leads must meet their holes) — the reported "IGBTs
            // come onto the board at 45°" defect. One click = one quarter
            // turn; MoveActiveBreadboard also snaps legacy diagonal boards
            // back onto the orthogonal lattice.
            MoveActiveBreadboard(0.0, 0.0, Math.PI / 2.0);
        }

        /// <summary>
        /// Moves/rotates a board and every component that has at least one
        /// physically seated terminal on it. The transform is applied in the
        /// board-local frame so seated terminals remain in the same holes.
        /// A component seated on two different boards makes the operation
        /// ambiguous and is refused.
        /// </summary>
        private void MoveActiveBreadboard(double dx, double dy, double rotationDelta)
        {
            try
            {
                RequirePhysicalPublicationIdle();
                if(!TryGetActiveBreadboard(out var board))
                    throw new ArgumentException("Select an existing board before changing its placement.");
                if(!double.IsFinite(dx)||!double.IsFinite(dy)||!double.IsFinite(rotationDelta))
                    throw new ArgumentException("Finite board transform required.");
                var source=SnapshotBenchDocument();
                var pose=board.Placement;
                double rotation=pose.RotationRadians+rotationDelta;
                if(rotationDelta!=0)
                {
                    // Quarter-turn law: the requested heading snaps to the
                    // nearest 90° multiple. A legacy 45° board recovers to
                    // the orthogonal lattice on the next rotate click
                    // (45+90=135 -> 180); translation never re-snaps.
                    rotation=Math.Round(rotation/(Math.PI/2),MidpointRounding.AwayFromZero)*(Math.PI/2);
                }
                var requested=new Placement(pose.X+dx,pose.Y+dy,pose.Z,rotation);
                var draft=BoardMotionDraft.Prepare(source,board.Id,requested);
                var plan=draft.Authorize(SnapshotBenchDocument());
                if(plan.ChangesDocument)
                    AdoptPhysicalProjectAtomically(plan.After(),source,plan.Label);
                StatusLine.Text="Board assembly transform published; Undo restores the complete prior assembly."
                    +(draft.BodyCoverageComplete?"":" Unsupported body coverage remains explicitly incomplete.");
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                StatusLine.Text="Board transform refused; authoritative contacts and placement retained. "+error.Message;
            }
        }

        private PlacementMap CreatePlacementMapSnapshot()
        {
            var snapshot = new PlacementMap();
            foreach (KeyValuePair<ComponentInstanceId, Placement> pair in _placements)
                snapshot.Set(pair.Key, pair.Value);
            return snapshot;
        }

        private static bool IsBreadboardNet(NetId net)
        {
            return !net.IsEmpty
                && net.Value.StartsWith("bb.", StringComparison.Ordinal);
        }

        /// <summary>
        /// True when two holes belong to the same uninterrupted copper section.
        /// A power rail split creates two independent sections even though both
        /// retain the same logical rail id.
        /// </summary>
        private bool IsSameCopperSection(BreadboardContactLocation first,
            BreadboardContactLocation second)
        {
            if (first.BoardId != second.BoardId
                || first.Kind != second.Kind
                || !first.StripId.Equals(second.StripId))
                return false;

            BreadboardInstance board;
            if (_breadboards == null || !_breadboards.TryGet(first.BoardId, out board))
                return false;
            int split = board.ElectricalProfile == null ? 0
                : board.ElectricalProfile.RailSecondSegmentStartsAtColumn;
            if (first.Kind == BreadboardContactKind.PowerRail && split > 0)
                return (first.Position < split) == (second.Position < split);

            return true;
        }

        /// <summary>
        /// Gets the physical hole beneath a component terminal from the
        /// persisted package placement and footprint pin pitch.
        /// </summary>
        private bool TryGetPinContactLocation(PinId pin,
            out BreadboardContactLocation location)
        {
            location = default(BreadboardContactLocation);
            ComponentInstance component = _graph.Component(pin.Owner);
            if (component == null || component.Pins.Count != 2)
                return false;

            PartTemplate template = PartLibrary.Resolve(component,_values);
            if (template == null || template.Footprint == null)
                return false;

            Placement placement;
            if (!_placements.TryGetValue(component.Id, out placement))
                return false;

            int index = -1;
            for (int i = 0; i < component.Pins.Count; i++)
            {
                if (string.Equals(component.Pins[i].Name, pin.PinName,
                    StringComparison.Ordinal))
                {
                    index = i;
                    break;
                }
            }
            if (index < 0) return false;

            BreadboardInstance board;
            if (_breadboards == null || !_breadboards.TryGet(_activeBoardId, out board))
                return false;

            double t = (index / (double)(component.Pins.Count - 1)) - 0.5;
            double along = t * template.Footprint.PinPitchM;
            double c = Math.Cos(placement.RotationRadians);
            double s = Math.Sin(placement.RotationRadians);
            double x = placement.X + along * c;
            double y = placement.Y + along * s;
            return board.TryGetContactLocationFromWorld(x, y, out location);
        }

        /// <summary>A component is mechanically locked when any of its
        /// terminals has an explicit physical seat. Graph net membership is
        /// deliberately not used for this decision.</summary>
        private bool HasBreadboardInsertedPins(ComponentInstanceId id)
        {
            if (_breadboardSeats != null && _breadboardSeats.ContainsOwner(id))
                return true;

            // Pre-v4 documents kept inserted terminals on ideal bb.* nets.
            // Their hole positions are unknowable, but moving them would still
            // detach the visible package from the preserved legacy topology.
            ComponentInstance component = _graph.Component(id);
            if (component == null) return false;
            for (int i = 0; i < component.Pins.Count; i++)
                if (IsBreadboardNet(_graph.NetOf(
                    PinId.Of(id, component.Pins[i].Name))))
                    return true;
            return false;
        }

        private void InsertSelectedPinIntoBreadboard()
        {
            if (_lastPin.IsEmpty)
            {
                SelectionLine.Text = "Select a component terminal in the 3D workbench first.";
                return;
            }

            BreadboardContactLocation location;
            if (!TryGetPinContactLocation(_lastPin, out location))
            {
                SelectionLine.Text = "The selected terminal is not over a recognised 2.54 mm breadboard hole. "
                    + "Move and snap the component to the board first.";
                return;
            }

            BreadboardContactLocation previousSeat;
            if (_breadboardSeats.TryGet(_lastPin, out previousSeat))
            {
                SelectionLine.Text = previousSeat.Equals(location)
                    ? _lastPin + " is already seated in " + location + "."
                    : _lastPin + " is already seated in " + previousSeat
                        + ". Disconnect it before changing its physical hole.";
                return;
            }

            if ((_breadboardSeats.IsOccupied(location) || _breadboards.IsJumperHoleOccupied(location) || _dcSupply.IsOccupied(location) || _generator.IsOccupied(location) || _scope.IsOccupied(location)))
            {
                SelectionLine.Text = "The physical hole " + location
                    + " is already occupied by another terminal. Choose a different hole.";
                return;
            }

            NetId logicalNet = _graph.NetOf(_lastPin);
            if (IsBreadboardNet(logicalNet))
            {
                SelectionLine.Text = "This is a legacy ideal bb.* connection. Disconnect and rewire "
                    + "the terminal to a normal logical net before seating it in the v4 physical model.";
                return;
            }

            // A component whose two leads enter the same uninterrupted
            // copper strip is shunted by the breadboard itself. This is often
            // accidental with radial parts or a 90-degree rotation. Keep the
            // operation possible for deliberate fault experiments, but require
            // explicit acknowledgement before creating that low-ohmic path.
            ComponentInstance seatingComponent = _graph.Component(_lastPin.Owner);
            if (seatingComponent != null)
            {
                for (int p = 0; p < seatingComponent.Pins.Count; p++)
                {
                    PinId otherPin = PinId.Of(seatingComponent.Id, seatingComponent.Pins[p].Name);
                    if (otherPin.Equals(_lastPin)) continue;

                    BreadboardContactLocation otherLocation;
                    if (!_breadboardSeats.TryGet(otherPin, out otherLocation)
                        || !IsSameCopperSection(location, otherLocation))
                        continue;

                    string reference = string.IsNullOrEmpty(seatingComponent.Reference)
                        ? seatingComponent.Id.Value : seatingComponent.Reference;
                    MessageBoxResult answer = MessageBox.Show(this,
                        "Both terminals of " + reference + " would be inserted into the same "
                        + "continuous copper strip (" + location.StripId + ").\n\n"
                        + "The breadboard will create a low-resistance shunt across this part. "
                        + "For a capacitor or source this is likely an unintended short circuit.\n\n"
                        + "Continue anyway? (Useful for deliberate fault experiments.)",
                        "Potential breadboard short circuit",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning,
                        MessageBoxResult.No);
                    if (answer != MessageBoxResult.Yes)
                    {
                        SelectionLine.Text = "Insertion cancelled: both terminals would share "
                            + "the same conductive strip. Move or rotate the part first.";
                        return;
                    }
                    break;
                }
            }

            string operation;
            if (logicalNet.IsEmpty)
            {
                // A mechanically seated pin still needs its own logical
                // terminal node. The board copper is a DIFFERENT node joined
                // through a resistive contact interface by the physical model.
                NetId created = _editor.NextNetId();
                EditResult added = _editor.AddNet(created);
                if (!added.Ok)
                {
                    SelectionLine.Text = "Could not create the terminal-side net: " + added;
                    return;
                }
                EditResult connected = _editor.Connect(_lastPin, created);
                if (!connected.Ok)
                {
                    // Roll back the empty net created moments earlier. A
                    // failed insertion must not leave a ghost logical node.
                    _graph.RemoveEmptyNet(created);
                    SelectionLine.Text = "The terminal-side net was created but the pin could not be connected: "
                        + connected;
                    return;
                }
                operation = "Created terminal-side net " + created + ".";
            }
            else
            {
                if (_graph.Net(logicalNet) == null)
                {
                    SelectionLine.Text = "The selected pin refers to a logical net that no longer exists.";
                    return;
                }
                operation = "Preserved logical net " + logicalNet + ".";
            }

            _breadboardSeats.Seat(_lastPin, location);
            var ownerBoards = new HashSet<BoardId>();
            foreach (BreadboardSeat seat in _breadboardSeats.Seats)
                if (seat.Pin.Owner == _lastPin.Owner) ownerBoards.Add(seat.Location.BoardId);
            if (ownerBoards.Count == 1) _breadboards.Mount(_lastPin.Owner,location.BoardId);
            else _breadboards.Unmount(_lastPin.Owner);
            RefreshAfterConnectivityEdit();
            _lastPicked = _lastPin.Owner;
            ShowValue(_lastPicked);
            SelectionLine.Text = "Mechanically seated " + _lastPin + " at " + location
                + ". A contact resistance and the distributed copper path are now part of the circuit.";
            ResultBox.Text = "PHYSICAL BREADBOARD INSERTION\n"
                + operation + "\n"
                + "Contact location: " + location + "\n"
                + "Electrical model: contact interface + per-pitch copper resistance.\n\n"
                + NetlistText() + "\n"
                + (_editor.IsClean() ? "Graph validation: clean."
                    : "GRAPH ERRORS:\n" + ProblemsText());
        }

        /// <summary>
        /// Clears the legacy v3 ideal breadboard ground roots when they have
        /// no remaining pins. New v4 seats do not turn physical copper into
        /// the circuit reference node.
        /// </summary>
        private void ClearUnusedBreadboardGroundRoots()
        {
            // Iterate backwards because empty legacy bb.* roots can now be
            // removed from the graph after their final pin is disconnected.
            for (int i = _graph.Nets.Count - 1; i >= 0; i--)
            {
                Net net = _graph.Nets[i];
                if (!IsBreadboardNet(net.Id) || net.Pins.Count != 0)
                    continue;
                if (net.IsGround) net.IsGround = false;
                _graph.RemoveEmptyNet(net.Id);
            }
        }

        private void DisconnectSelectedPin()
        {
            if (_lastPin.IsEmpty)
            {
                SelectionLine.Text = "Select a terminal before disconnecting it.";
                return;
            }

            NetId previous = _graph.NetOf(_lastPin);
            bool wasSeated = _breadboardSeats.Contains(_lastPin);
            if (previous.IsEmpty && !wasSeated)
            {
                SelectionLine.Text = _lastPin + " is neither connected to a logical net nor seated in a board contact.";
                return;
            }

            if (!previous.IsEmpty)
            {
                EditResult disconnected = _editor.Disconnect(_lastPin);
                if (!disconnected.Ok)
                {
                    SelectionLine.Text = "Disconnect refused: " + disconnected;
                    return;
                }
            }

            _breadboardSeats.Unseat(_lastPin);
            ClearUnusedBreadboardGroundRoots();
            RefreshAfterConnectivityEdit();
            _lastPicked = _lastPin.Owner;
            SelectionLine.Text = "Disconnected " + _lastPin
                + (wasSeated ? " from its physical breadboard contact" : " from " + previous)
                + ". The terminal is electrically isolated and may be moved.";
            ResultBox.Text = "TERMINAL DISCONNECTED\n"
                + "Logical net: " + (previous.IsEmpty ? "(none)" : previous.ToString()) + "\n"
                + "Physical seat removed: " + (wasSeated ? "yes" : "no") + "\n\n"
                + NetlistText();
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

            var original=SnapshotBenchDocument();
            var removed=component.Id;
            MessageBoxResult answer = MessageBox.Show(this,
                "Delete " + component.Reference + " (" + component.Id + ")?\n\n"
                + "Its terminals will be disconnected, and its saved value and placement will be removed.",
                "Delete circuit component",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
                return;

            try
            {
                RequirePhysicalPublicationIdle();
                var plan=WorkbenchTopologyCommands.RemoveComponent(original,removed,ProbeOwner);
                if(!plan.MatchesBefore(SnapshotBenchDocument()))
                    throw new InvalidOperationException("Workspace changed during deletion confirmation. Select the current component and retry.");
                AdoptPhysicalProjectAtomically(plan.After(),original);
                _lastPicked=default(ComponentInstanceId);
                _lastPin=default(PinId);
                ShowValue(_lastPicked);
                SelectionLine.Text="Deleted "+component.Reference+". Complete component/contact removal is in document history.";
                StatusLine.Text="Removed "+component.Reference+" from the circuit and workbench.";
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                ResultBox.Text="Deletion refused; previous document retained. "+error.Message;
            }
        }

        /// <summary>
        /// Connects two picked terminals by editing the one authoritative
        /// CircuitGraph. Unconnected pins create a new net; one connected pin
        /// lends its net to the other; two different nets are merged while
        /// preserving the ground net as the survivor.
        /// </summary>
        private void ConnectWorkbenchPins(PinId first, PinId second)
        {
            ConnectWorkbenchPins(first, second, null);
        }

        private void ConnectWorkbenchPins(PinId first, PinId second,
            IList<WireRoutePoint> controlPoints)
        {
            if (first.IsEmpty || second.IsEmpty || first.Equals(second) || _editor == null)
                return;

            NetId firstNet = _graph.NetOf(first);
            NetId secondNet = _graph.NetOf(second);
            if (!firstNet.IsEmpty && firstNet.Equals(secondNet))
            {
                if (EnsureVisualWireRoute(first, second, controlPoints))
                {
                    RefreshWireRouteChoices(FindWireRouteId(first, second));
                    try
                    {
                        _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
                        SelectionLine.Text = "These terminals already share " + firstNet
                            + ". Added/updated a visual wire route; electrical topology is unchanged.";
                    }
                    catch (InvalidOperationException ex)
                    {
                LabLogException(ex);
                        SelectionLine.Text = "The wire route was saved, but the scene could not be rebuilt: " + ex.Message;
                    }
                }
                else
                    SelectionLine.Text = "These terminals are already electrically connected on "
                        + firstNet + " and already have a saved route.";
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

                var connectFirst = _editor.Connect(first, created);
                if (!connectFirst.Ok)
                {
                    // Roll back the empty net created moments earlier — the
                    // same law as InsertSelectedPinIntoBreadboard: a refused
                    // wire must not leave a ghost logical node behind.
                    _graph.RemoveEmptyNet(created);
                    SelectionLine.Text = "Could not connect the first terminal: " + connectFirst;
                    return;
                }
                var connectSecond = _editor.Connect(second, created);
                if (!connectSecond.Ok)
                {
                    // The second terminal is stale (its component is gone).
                    // Undo the first connection too: a one-pin net plus a
                    // "CircuitGraph updated" status line would both be lies.
                    _editor.Disconnect(first);
                    _graph.RemoveEmptyNet(created);
                    SelectionLine.Text = "Could not connect the second terminal: " + connectSecond;
                    return;
                }
                attemptedEdit = true;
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

                // A breadboard strip is a physical contact identity. Keep
                // its NetId as the survivor so later pins inserted into any
                // already-bridged strip can resolve the same graph root.
                bool firstBoard = IsBreadboardNet(firstNet);
                bool secondBoard = IsBreadboardNet(secondNet);
                NetId from = secondNet;
                NetId into = firstNet;

                if (firstBoard || secondBoard)
                {
                    if (firstBoard)
                    {
                        from = secondNet;
                        into = firstNet;
                    }
                    else
                    {
                        from = firstNet;
                        into = secondNet;
                    }
                }
                else if (firstNode.IsGround && !secondNode.IsGround)
                {
                    from = secondNet;
                    into = firstNet;
                }
                else if (!firstNode.IsGround && secondNode.IsGround)
                {
                    from = firstNet;
                    into = secondNet;
                }

                Net sourceNode = _graph.Net(from);
                Net targetNode = _graph.Net(into);
                bool sourceWasGround = sourceNode != null && sourceNode.IsGround;

                var merge = _editor.MergeNets(from, into);
                attemptedEdit = merge.Ok;
                if (attemptedEdit && sourceWasGround)
                {
                    sourceNode.IsGround = false;
                    if (targetNode != null)
                        targetNode.IsGround = true;
                }
                operation = "Merged " + from + " into " + into + ".\n" + merge;
            }

            if (attemptedEdit)
            {
                EnsureVisualWireRoute(first, second, controlPoints);
                RefreshWireRouteChoices(FindWireRouteId(first, second));
                RefreshAfterConnectivityEdit();
            }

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
        /// Creates a persisted visual route only after CircuitGraph confirms
        /// both endpoints share a real net. This never changes graph topology.
        /// </summary>
        private bool EnsureVisualWireRoute(PinId first, PinId second,
            IList<WireRoutePoint> controlPoints)
        {
            if (_wireRoutes == null) _wireRoutes = new WireRouteMap();
            NetId firstNet = _graph.NetOf(first);
            NetId secondNet = _graph.NetOf(second);
            if (firstNet.IsEmpty || !firstNet.Equals(secondNet) || _graph.Net(firstNet) == null)
                return false;

            IReadOnlyList<WireRoute> existing = _wireRoutes.Routes;
            for (int i = 0; i < existing.Count; i++)
            {
                WireRoute route = existing[i];
                bool sameDirection = route.StartPin.Equals(first) && route.EndPin.Equals(second);
                bool reverseDirection = route.StartPin.Equals(second) && route.EndPin.Equals(first);
                if (sameDirection || reverseDirection)
                {
                    if (controlPoints != null && controlPoints.Count > 0)
                    {
                        _wireRoutes.Set(route.WithControlPoints(controlPoints));
                        return true;
                    }
                    return false;
                }
            }

            int sequence = _wireRoutes.Count + 1;
            WireRouteId id;
            do
            {
                id = new WireRouteId("wire.route."
                    + sequence.ToString("D5", System.Globalization.CultureInfo.InvariantCulture));
                sequence++;
            }
            while (_wireRoutes.TryGet(id, out _));

            _wireRoutes.Add(new WireRoute(id, first, second,
                controlPoints ?? new WireRoutePoint[0],
                WireRoutingMode.SmoothCurve,
                DefaultWireRouteColor(firstNet), 0.00036));
            return true;
        }

        private WireRouteId FindWireRouteId(PinId first, PinId second)
        {
            if (_wireRoutes == null) return default(WireRouteId);
            IReadOnlyList<WireRoute> routes = _wireRoutes.Routes;
            for (int i = 0; i < routes.Count; i++)
                if ((routes[i].StartPin.Equals(first) && routes[i].EndPin.Equals(second))
                    || (routes[i].StartPin.Equals(second) && routes[i].EndPin.Equals(first)))
                    return routes[i].Id;
            return default(WireRouteId);
        }

        private static uint DefaultWireRouteColor(NetId net)
        {
            uint[] palette =
            {
                0xFFE24B43u, // signal red
                0xFF347FBDu, // signal blue
                0xFFDBA83Bu, // signal amber
                0xFF3E9B70u, // signal green
                0xFF9A72B8u, // signal violet
                0xFF27A6A1u  // signal teal
            };
            uint hash = 2166136261u;
            string value = net.Value ?? string.Empty;
            for (int i = 0; i < value.Length; i++)
            {
                hash ^= value[i];
                hash *= 16777619u;
            }
            return palette[(int)(hash % (uint)palette.Length)];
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
                // A refused probe move keeps the probe on its previous, still
                // valid net. Report it instead of silently showing a reading
                // that no longer matches the wire the user just edited.
                string probeProblem = null;
                if (!_measuredNet.IsEmpty)
                {
                    EditResult tip = _editor.Rewire(PinId.Of(ProbeOwner, "tip"), _measuredNet);
                    if (tip == null || !tip.Ok) probeProblem = "Probe tip not moved: " + (tip == null ? "unknown refusal" : tip.Detail);
                }
                if (!_groundNet.IsEmpty)
                {
                    EditResult reference = _editor.Rewire(PinId.Of(ProbeOwner, "ref"), _groundNet);
                    if (reference == null || !reference.Ok) probeProblem = "Probe reference not moved: " + (reference == null ? "unknown refusal" : reference.Detail);
                }
                if (probeProblem != null) StatusLine.Text = probeProblem;
            }

            BuildProbe();
            try
            {
                _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
            }
            catch (InvalidOperationException ex)
            {
                LabLogException(ex);
                StatusLine.Text = ex.Message;
            }

            RefreshNetChoices();
            RefreshGraphLine();
        }

        /// <summary>
        /// An explicit snap command uses the same atomic insertion operation
        /// as a pointer drop. Mechanical alignment and electrical contacts
        /// cannot be committed independently.
        /// </summary>
        private void SnapSelectedToBreadboard()
        {
            Placement proposed;
            if (_lastPicked.IsEmpty || !_placements.TryGetValue(_lastPicked,out proposed)) return;
            CommitComponentDrop(_lastPicked,proposed);
        }

        /// <summary>
        /// Snaps a workspace-space component pose in the selected board's
        /// coordinate frame, then transforms the accepted pose back to world.
        /// This keeps package pitch correct when a board is translated/rotated.
        /// </summary>
        private static bool TrySnapPlacementOnBoard(Placement worldPlacement,
            PartFootprint footprint, BreadboardInstance board, out Placement snappedWorld)
        {
            snappedWorld = worldPlacement;
            if (board == null || footprint == null) return false;

            double localX, localY, localZ;
            board.WorldToLocal(worldPlacement.X, worldPlacement.Y, worldPlacement.Z,
                out localX, out localY, out localZ);
            double localRotation = worldPlacement.RotationRadians
                - board.Placement.RotationRadians;
            var localPlacement = new Placement(localX, localY, localZ, localRotation);
            Placement snappedLocal;
            if (!BreadboardLayout.TrySnapPlacement(localPlacement, footprint,
                board.Definition, out snappedLocal))
                return false;

            double worldX, worldY, worldZ;
            board.LocalToWorld(snappedLocal.X, snappedLocal.Y, snappedLocal.Z,
                out worldX, out worldY, out worldZ);
            snappedWorld = new Placement(worldX, worldY, worldZ,
                snappedLocal.RotationRadians + board.Placement.RotationRadians);
            return true;
        }

        private void RotateSelected(double degrees)
        {
            if (_lastPicked.IsEmpty) return;
            if(!_componentDragOwner.IsEmpty)
            {
                SelectionLine.Text="Finish or cancel the active drag before rotating authoritative placement.";
                return;
            }
            try
            {
                RequirePhysicalPublicationIdle();
                var source=SnapshotBenchDocument();
                var plan=BreadboardPackageRotation.Prepare(source,_lastPicked,degrees,_lastPin);
                if(plan.ChangesDocument)
                    AdoptPhysicalProjectAtomically(plan.After(),plan.Before(),plan.Label);
                SelectionLine.Text=Math.Abs(Math.Abs(degrees)-180.0)<1e-8
                    ?"180-degree body half-turn accepted; exact physical holes, package identity and named nets were revalidated."
                    :"90-degree board orientation accepted; selected/first actual terminal remained the rotation anchor and all other contacts were revalidated.";
            }
            catch(Exception error) when(error is ArgumentException || error is InvalidOperationException)
            {
                if(_physicalDocumentRecoveryRequired)
                {
                    SelectionLine.Text="Rotation publication recovery is unverified. Stop editing and reload a known project. "+error.Message;
                    return;
                }
                SelectionLine.Text="Board-aware rotation refused; original pose, actual contacts and named wiring retained. "+error.Message;
            }
        }

        private void RestoreAutomaticCableMode(WireRoutingMode mode)
        {
            _scene.AutomaticCableMode=mode;
            _loadingAutomaticCableMode=true;
            try
            {
                AutomaticCableModeCombo.SelectedIndex=mode==WireRoutingMode.Pcb45?1:mode==WireRoutingMode.Orthogonal?2:0;
            }
            finally
            {
                _loadingAutomaticCableMode=false;
            }
        }
        private bool _loadingAutomaticCableMode;
        private void OnAutomaticCableModeChanged(object sender,SelectionChangedEventArgs e)
        {
            if(_loadingAutomaticCableMode||!_built||_scene==null||AutomaticCableModeCombo==null) return;
            int index=AutomaticCableModeCombo.SelectedIndex;
            _scene.AutomaticCableMode=index==1?WireRoutingMode.Pcb45:index==2?WireRoutingMode.Orthogonal:WireRoutingMode.SmoothCurve;
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
            StatusLine.Text="Automatic cable geometry: "+_scene.AutomaticCableMode+". Saved manual bends and electrical connections unchanged.";
        }
        private void OnCameraFit(object sender, RoutedEventArgs e)
        { LabLogOperation();
            _scene.FitWorkbench(_breadboards, _placements);
            LabViewport.Focus();
        }
    }
}