using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private BreadboardContactLocation? _jumperStart;
        private JumperRole _jumperRole = JumperRole.Signal;
        private string _jumperColor = "#E6B84D";
        private string _selectedJumperId;
        private ParameterSpec _newJumperResistance;
        private readonly List<WireRoutePoint> _jumperBends = new List<WireRoutePoint>();

        private void OnChooseJumperRole(object sender, RoutedEventArgs e)
        {
            string role = (sender as Button)?.Tag as string;
            _jumperRole = role == "Ground" ? JumperRole.Ground
                : role == "PositiveSupply" ? JumperRole.PositiveSupply : JumperRole.Signal;
            _jumperColor = _jumperRole == JumperRole.Ground ? "#252B32"
                : _jumperRole == JumperRole.PositiveSupply ? "#DB4D4D" : "#E6B84D";
            JumperColorBox.Text = _jumperColor;
            if (!_wireToolMode) OnToggleWireTool(sender, e);
            StatusLine.Text = "Jumper: " + _jumperRole
                + ". Click any two free breadboard holes; no component or active-board selection needed."
                + " Colour is a wiring convention, not an assigned voltage.";
        }

        private bool TryHandleHoleJumperClick(Point point, PickedObject hit)
        {
            if (!_wireToolStartPin.IsEmpty) return false;
            BreadboardInstance board;
            if (!hit.BoardHit || !_breadboards.TryGet(hit.Board, out board))
            {
                if (_jumperStart.HasValue)
                {
                    BreadboardInstance sourceBoard;
                    System.Windows.Media.Media3D.Point3D bendWorld;
                    if (_breadboards.TryGet(_jumperStart.Value.BoardId, out sourceBoard)
                        && _scene.TryProjectToWorkbenchPlane(point,
                            new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),
                            sourceBoard.Placement.Z+0.006,out bendWorld))
                    {
                        double bx,by,bz;
                        sourceBoard.WorldToLocal(bendWorld.X,bendWorld.Y,bendWorld.Z,out bx,out by,out bz);
                        if (_jumperBends.Count < 256)
                        {
                            _jumperBends.Add(new WireRoutePoint(bx,by,bz));
                            _wireToolScreenAnchors.Add(point);
                        }
                        SelectionLine.Text = "Added jumper bend. Click a free hole to finish; Esc cancels.";
                    }
                    return true;
                }
                return false;
            }
            System.Windows.Media.Media3D.Point3D world;
            double localX, localY, localZ;
            if (!_scene.TryProjectToWorkbenchPlane(point,
                new Size(LabViewport.ActualWidth, LabViewport.ActualHeight), board.Placement.Z, out world))
                return true;
            board.WorldToLocal(world.X, world.Y, world.Z, out localX, out localY, out localZ);
            BreadboardContactLocation location;
            double hx, hy, distance;
            if (!board.Definition.TryFindNearestHole(localX, localY, board.Id,
                board.Definition.PitchM * 0.4, out location, out hx, out hy, out distance))
            {
                SelectionLine.Text = "Click a hole, not the plastic between contact banks.";
                return true;
            }
            if (_breadboardSeats.IsOccupied(location) || _breadboards.IsJumperHoleOccupied(location) || _dcSupply.IsOccupied(location) || _generator.IsOccupied(location) || _scope.IsOccupied(location))
            {
                SelectionLine.Text = "That hole is occupied. Use a free hole on the same copper strip.";
                return true;
            }
            if (!_jumperStart.HasValue)
            {
                _jumperStart = location;
                _jumperBends.Clear();
                _wireToolScreenAnchors.Clear();
                _wireToolScreenAnchors.Add(point);
                _scene.JumperStart = location;
                _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
                SelectionLine.Text = "Jumper starts at " + location + ". Click the destination hole on any board.";
                return true;
            }
            if (_jumperStart.Value.Equals(location))
            {
                CancelWireToolPath();
                return true;
            }
            string id;
            int ordinal = 1;
            do { id = "jumper." + ordinal++; }
            while (HasJumperId(id));
            BreadboardJumper wire = BreadboardJumper.Estimated(id, _jumperStart.Value,
                location, _jumperRole, _jumperColor);
            wire = new BreadboardJumper(id, wire.Start, wire.End, wire.Role,
                wire.ColorHex, _newJumperResistance ?? wire.Resistance, _jumperBends);
            try
            {
                _breadboards.AddJumper(wire);
                RebuildElements();
                _selectedJumperId = wire.Id;
                CancelWireToolPath();
                _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
                StatusLine.Text = "Created " + id + " · " + wire.Role
                    + " · " + wire.Resistance.Typ + " Ω wire + both board contacts. DC/low-frequency model, not RF-calibrated.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                _breadboards.RemoveJumper(id);
                RebuildElements();
                StatusLine.Text = "Jumper not created: " + ex.Message;
            }
            return true;
        }

        private void ShowJumperSettings(string id)
        {
            foreach (BreadboardJumper wire in _breadboards.Jumpers)
                if (wire.Id == id)
                {
                    JumperInspectorCard.BringIntoView();
                    _jumperRole = wire.Role;
                    JumperColorBox.Text = wire.ColorHex;
                    JumperResistanceBox.Text = wire.Resistance.Typ.ToString("G9",
                        System.Globalization.CultureInfo.InvariantCulture);
                    JumperSettingsNote.Text = id + " · " + wire.Role + " · " + wire.Start + " → " + wire.End;
                    break;
                }
        }

        private void OnApplyJumperSettings(object sender, RoutedEventArgs e)
        {
            try
            {
                double resistance = ReadBoardNumber(JumperResistanceBox.Text, "Wire resistance");
                var parameter = ParameterSpec.Exact("Rjumper", "ohm", resistance,
                    new Provenance(SourceKind.UserDefined, "workbench jumper inspector",
                        "User-entered DC/low-frequency resistance, excluding board contacts"));
                if (resistance < 0) throw new ArgumentException("Wire resistance cannot be negative.");
                string colour = BreadboardJumper.NormalizeColor(JumperColorBox.Text.Trim());
                if (!string.IsNullOrEmpty(_selectedJumperId))
                {
                    foreach (BreadboardJumper wire in _breadboards.Jumpers)
                        if (wire.Id == _selectedJumperId)
                        {
                            _breadboards.ReplaceJumper(new BreadboardJumper(wire.Id,wire.Start,wire.End,
                                _jumperRole,colour,parameter,wire.Bends));
                            break;
                        }
                    RebuildElements();
                    _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                }
                _jumperColor = colour;
                _newJumperResistance = parameter;
                JumperSettingsNote.Text = "Applied to the selected jumper (if any) and future jumpers. Board contact resistances are additional.";
            }
            catch (ArgumentException ex) { JumperSettingsNote.Text = "Not applied: " + ex.Message; }
        }

        private bool HasJumperId(string id)
        {
            foreach (BreadboardJumper wire in _breadboards.Jumpers)
                if (wire.Id == id) return true;
            return false;
        }

        private void DeleteSelectedJumper()
        {
            if (string.IsNullOrEmpty(_selectedJumperId)) return;
            string id = _selectedJumperId;
            _breadboards.RemoveJumper(id);
            _selectedJumperId = null;
            RebuildElements();
            _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
            StatusLine.Text = "Removed " + id + " and its electrical branch.";
        }
    }
}
