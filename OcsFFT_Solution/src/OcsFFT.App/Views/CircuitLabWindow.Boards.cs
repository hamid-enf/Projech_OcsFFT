using System;
using System.Globalization;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void SelectWorkbenchBoard(BoardId id)
        {
            BreadboardInstance board;
            if (_breadboards == null || !_breadboards.TryGet(id, out board)) return;
            _lastPicked = default(ComponentInstanceId);
            _lastPin = default(PinId);
            _activeBoardId = id;
            _breadboardProfile = board.ElectricalProfile;
            RefreshBreadboardChoices(id);
            UpdateBreadboardProfileFields();
            RefreshBoardGeometryFields();
            _scene.SelectedBoard = id;
            _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
            BoardInspectorCard.BringIntoView();
            SelectionLine.Text = board.Name + " · " + board.Definition.TotalHoleCount
                + " holes · drag to move · edit geometry in the board inspector";
        }

        private void RefreshBoardGeometryFields()
        {
            BreadboardInstance board;
            if (BoardNameBox == null || !TryGetActiveBreadboard(out board)) return;
            BreadboardDefinition d = board.Definition;
            BoardNameBox.Text = board.Name;
            BoardColumnsBox.Text = d.TerminalColumns.ToString(CultureInfo.InvariantCulture);
            BoardRowsBox.Text = d.RowsPerField.ToString(CultureInfo.InvariantCulture);
            BoardRailsBox.Text = d.RailCount.ToString(CultureInfo.InvariantCulture);
            BoardRailColumnsBox.Text = d.RailColumns.ToString(CultureInfo.InvariantCulture);
            BoardPitchBox.Text = Mm(d.PitchM);
            BoardWidthBox.Text = Mm(d.WidthM);
            BoardDepthBox.Text = Mm(d.DepthM);
            BoardHeightBox.Text = Mm(d.HeightM);
            BoardGeometryNote.Text = d.TotalHoleCount + " holes · " + d.TerminalColumns
                + " strips per bank · " + d.RowsPerField + " contacts per strip";
        }

        private static string Mm(double metres)
        {
            return (metres * 1000).ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static double ReadBoardNumber(string text, string label)
        {
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException(label + " must be a finite number (decimal point: .).");
            return value;
        }

        private static int ReadBoardCount(string text, string label)
        {
            int value;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                throw new ArgumentException(label + " must be a whole number.");
            return value;
        }

        private void OnApplyBoardGeometry(object sender, RoutedEventArgs e)
        { LabLogOperation();
            BreadboardInstance board;
            if (!TryGetActiveBreadboard(out board)) return;
            BreadboardDefinition old = board.Definition;
            string oldName = board.Name;
            try
            {
                // Construct first: invalid fields cannot mutate the document.
                BreadboardDefinition definition = BreadboardGeometry.CreateRegular(
                    "breadboard.custom." + board.Id.Value, BoardNameBox.Text,
                    ReadBoardCount(BoardColumnsBox.Text, "Columns"),
                    ReadBoardCount(BoardRowsBox.Text, "Rows per bank"),
                    ReadBoardCount(BoardRailsBox.Text, "Rails"),
                    ReadBoardCount(BoardRailColumnsBox.Text, "Rail holes"),
                    ReadBoardNumber(BoardPitchBox.Text, "Pitch") / 1000,
                    ReadBoardNumber(BoardWidthBox.Text, "Width") / 1000,
                    ReadBoardNumber(BoardDepthBox.Text, "Depth") / 1000,
                    ReadBoardNumber(BoardHeightBox.Text, "Height") / 1000);
                if (definition.RailCount > 0 && board.ElectricalProfile.RailSecondSegmentStartsAtColumn > definition.RailColumns)
                    throw new ArgumentException("The rail split exceeds the new rail length. Change the electrical profile first.");
                foreach (BreadboardInstance other in _breadboards.Boards)
                    if (other.Id != board.Id && BreadboardGeometry.Overlaps(
                        definition, board.Placement, other.Definition, other.Placement))
                        throw new ArgumentException("The resized board would overlap " + other.Name + ".");

                board.SetDefinition(definition);
                _breadboards.ValidateJumperLocations();
                _dcSupply.ValidateLocations(_breadboards,_breadboardSeats);
                _generator.ValidateLocations(_breadboards,_breadboardSeats,_dcSupply);
                _scope.ValidateLocations(_breadboards,_breadboardSeats,_dcSupply,_generator);
                foreach (GraphProblem problem in _breadboardSeats.Validate(
                    _graph, CreatePlacementMapSnapshot(), _breadboards,_values))
                    if (!string.Equals(problem.Severity, "warning", StringComparison.Ordinal))
                        throw new ArgumentException("This geometry would invalidate existing seated terminals. "
                            + "Disconnect them before changing the hole lattice.");
                board.Rename(BoardNameBox.Text);
                RebuildElements();
                _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
                RefreshBreadboardChoices(board.Id);
                RefreshBoardGeometryFields();
                StatusLine.Text = "Updated " + board.Name + ". Geometry, snapping and copper strips use the same definition.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                board.SetDefinition(old);
                board.Rename(oldName);
                RebuildElements();
                _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
                BoardGeometryNote.Text = "Not applied: " + ex.Message;
            }
        }
    }
}
