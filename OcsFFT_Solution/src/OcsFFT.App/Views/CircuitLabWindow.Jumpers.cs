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
        private string _jumperColor = "#38BDF8";
        private string _selectedJumperId;
        private ParameterSpec _newJumperResistance;
        private JumperConductorModel _newJumperConductor,_displayedJumperConductor;
        private readonly List<WireRoutePoint> _jumperBends = new List<WireRoutePoint>();

        private void OnChooseJumperRole(object sender, RoutedEventArgs e)
        { LabLogOperation();
            string role = (sender as Button)?.Tag as string;
            _jumperRole = role == "Ground" ? JumperRole.Ground
                : role == "PositiveSupply" ? JumperRole.PositiveSupply : JumperRole.Signal;
            _jumperColor = _jumperRole == JumperRole.Ground ? "#252B32"
                : _jumperRole == JumperRole.PositiveSupply ? "#DB4D4D" : "#38BDF8";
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
                wire.ColorHex, _newJumperResistance ?? wire.Resistance, _jumperBends,_newJumperConductor);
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
                LabLogException(ex);
                _breadboards.RemoveJumper(id);
                RebuildElements();
                StatusLine.Text = "Jumper not created: " + ex.Message;
            }
            return true;
        }

        private void ShowJumperSettings(string id)
        {
            // A previously opened properties pane must not masquerade as the
            // wire selection UI. Instrument/report docks are unrelated.
            if(WorkspaceDockContent.Content==InspectorTools||(_wireEditorHost!=null&&WorkspaceDockContent.Content==_wireEditorHost))
                OnHideWorkspaceDock(this,new RoutedEventArgs());
            CompactWireSelection.Visibility=Visibility.Collapsed;
            InlineWireEditor.Visibility=Visibility.Collapsed;
            foreach (BreadboardJumper wire in _breadboards.Jumpers)
                if (wire.Id == id)
                {
                    CompactWireSelectionText.Text=id+" · "+wire.Role+" · "+wire.Resistance.Typ.ToString("G4",System.Globalization.CultureInfo.InvariantCulture)+" Ω\n"+wire.Start+" → "+wire.End;
                    CompactWireSelection.Visibility=Visibility.Visible;
                    _jumperRole = wire.Role;
                    ShowJumperConductor(wire.Conductor);
                    JumperColorBox.Text = wire.ColorHex;
                    JumperResistanceBox.Text = wire.Resistance.Typ.ToString("G9",
                        System.Globalization.CultureInfo.InvariantCulture);
                    JumperSettingsNote.Text = id + " · " + wire.Role + " · " + wire.Start + " → " + wire.End;
                    break;
                }
        }

        private void OnApplyJumperSettings(object sender, RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                double resistance = ReadBoardNumber(JumperResistanceBox.Text, "Wire resistance");
                var parameter = ParameterSpec.Exact("Rjumper", "ohm", resistance,
                    new Provenance(SourceKind.UserDefined, "workbench jumper inspector",
                        "User-entered DC/low-frequency resistance, excluding board contacts"));
                if (resistance < 0) throw new ArgumentException("Wire resistance cannot be negative.");
                string colour = BreadboardJumper.NormalizeColor(JumperColorBox.Text.Trim());
                var conductor=ReadJumperConductor();
                if(conductor!=null) conductor.ResistanceAt(_ambientCelsius,parameter);
                if (!string.IsNullOrEmpty(_selectedJumperId))
                {
                    foreach (BreadboardJumper wire in _breadboards.Jumpers)
                        if (wire.Id == _selectedJumperId)
                        {
                            _breadboards.ReplaceJumper(new BreadboardJumper(wire.Id,wire.Start,wire.End,
                                _jumperRole,colour,parameter,wire.Bends,conductor,wire.ExactPolyline));
                            break;
                        }
                    RebuildElements();
                    _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                }
                _jumperColor = colour;
                _newJumperResistance = parameter; _newJumperConductor=conductor; _displayedJumperConductor=conductor;
                JumperSettingsNote.Text = "Applied to the selected jumper (if any) and future jumpers. Board contact resistances are additional. Explicit conductor length is independent of rendered bends.";
            }
            catch (ArgumentException ex) { LabLogException(ex); JumperSettingsNote.Text = "Not applied: " + ex.Message; }
        }

        private void ShowJumperConductor(JumperConductorModel model)
        {
            _displayedJumperConductor=model; JumperConductorCheck.IsChecked=model!=null;
            if(model==null) return;
            Func<double,string> format=value=>value.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
            JumperMaterialBox.Text=model.Material; JumperLengthBox.Text=format(model.Length.Typ*1000); JumperDiameterBox.Text=format(model.Diameter.Typ*1000);
            JumperResistivityBox.Text=format(model.Resistivity25.Typ); JumperAlphaBox.Text=format(model.TemperatureCoefficient.Typ); JumperInductanceBox.Text=format(model.Inductance.Typ);
        }
        private void OnJumperConductorPreset(object sender,RoutedEventArgs e)
        { LabLogOperation(); ShowJumperConductor(JumperConductorModel.Estimate(((Button)sender).Tag as string=="al")); JumperSettingsNote.Text="Generic estimated material loaded; Apply to change the selected / future jumper. Cut length and metal diameter are explicit inputs."; }
        private JumperConductorModel ReadJumperConductor()
        {
            if(JumperConductorCheck.IsChecked!=true) return null;
            var old=_displayedJumperConductor;
            Func<string,string,double,ParameterSpec,ParameterSpec> parameter=(name,unit,value,previous)=>previous!=null&&previous.Typ==value?previous:
                ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"Workbench jumper conductor inspector; not manufacturer calibration"));
            return new JumperConductorModel(JumperMaterialBox.Text.Trim(),
                parameter("length","m",ReadBoardNumber(JumperLengthBox.Text,"Cut length")/1000,old?.Length),
                parameter("diameter","m",ReadBoardNumber(JumperDiameterBox.Text,"Metal diameter")/1000,old?.Diameter),
                parameter("rho25","ohm*m",ReadBoardNumber(JumperResistivityBox.Text,"Resistivity"),old?.Resistivity25),
                parameter("alpha","1/K",ReadBoardNumber(JumperAlphaBox.Text,"Resistivity temperature coefficient"),old?.TemperatureCoefficient),
                parameter("Lwire","H",ReadBoardNumber(JumperInductanceBox.Text,"Wire inductance"),old?.Inductance));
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
            CompactWireSelection.Visibility=Visibility.Collapsed;
            _breadboards.RemoveJumper(id);
            _selectedJumperId = null;
            RebuildElements();
            _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
            StatusLine.Text = "Removed " + id + " and its electrical branch.";
        }
    }
}
