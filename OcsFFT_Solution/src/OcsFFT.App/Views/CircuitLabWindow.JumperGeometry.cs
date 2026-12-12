using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private readonly JumperEditHistory _jumperEditHistory = new JumperEditHistory();
        private JumperEditChange _preparedJumperEdit;
        private JumperGeometryProfile _preparedJumperProfile;
        private int _jumperEditSceneVersion;
        private int _jumperEditEpoch;
        private void PrepareJumperInteraction()
        {
            CancelJumperBendDrag(true);
            CancelJumperRetarget();
            if (_wireToolMode)
                OnToggleWireTool(this, new RoutedEventArgs());
            else
                CancelWireToolPath();
            _wireBendEditMode = false;
            if (WireBendEditButton != null)
            {
                WireBendEditButton.Content = "Edit path bends";
                WireBendEditButton.Background = SystemColors.ControlBrush;
            }
            CancelSupplyAttachment();
            CancelGeneratorAttachment();
            CancelScopeAttachment();
            _workbenchGesture = WorkbenchGesture.None;
        }
        private JumperEditContext JumperContext()
        {
            return new JumperEditContext(_breadboards, _breadboardSeats,
                hole => _dcSupply.IsOccupied(hole) || _generator.IsOccupied(hole) || _scope.IsOccupied(hole));
        }
        private void InvalidateJumperGeometryPreparation()
        {
            _preparedJumperEdit = null;
            _preparedJumperProfile = null;
            if (JumperGeometryAcknowledgement != null)
                JumperGeometryAcknowledgement.IsChecked = false;
            if (JumperElectricalAcknowledgement != null)
                JumperElectricalAcknowledgement.IsChecked = false;
        }
        private void ResetJumperGeometryHistory()
        {
            InvalidateJumperGeometryPreparation();
            _jumperEditHistory.Clear();
            CancelJumperRetarget();
            CancelJumperBendDrag(false);
            _jumperHandleWire = null;
        }
        private void OnJumperGeometryTextChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded)
                return;
            InvalidateJumperGeometryPreparation();
            _scene.ClearCableGeometryPreview();
        }
        private BreadboardJumper SelectedGeometryJumper()
        {
            var wire = JumperEditValue.Find(_breadboards, _selectedJumperId);
            if (wire == null)
                throw new ArgumentException("Select an existing hole-to-hole jumper first; pin-to-pin authored routes use their separate editor.");
            return wire;
        }
        private void OnReadJumperGeometry(object sender, RoutedEventArgs e)
        {
            try
            {
                PrepareJumperInteraction();
                var wire = SelectedGeometryJumper();
                InvalidateJumperGeometryPreparation();
                _scene.ClearCableGeometryPreview();
                JumperGeometryRequestBox.Text = JumperGeometryText.Format(JumperGeometryText.FromWire(wire));
                var profile = JumperGeometryProfile.Create(_breadboards, wire);
                ShowJumperHandles(wire);
                ResultBox.Text = profile.ToText() + "\nEdit the explicit contact/bend rows, then prepare. No geometry has changed.";
                OnOpenWorkspaceDock(new Button { Tag = "analysis" }, e);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                ResultBox.Text = "Jumper readback refused: " + ex.Message;
            }
        }
        private void OnPrepareJumperGeometry(object sender, RoutedEventArgs e)
        {
            InvalidateJumperGeometryPreparation();
            try
            {
                PrepareJumperInteraction();
                var source = SelectedGeometryJumper();
                var draft = JumperGeometryText.Parse(JumperGeometryRequestBox.Text);
                if (draft.Id != source.Id)
                    throw new ArgumentException("Draft id must match the selected jumper. Import never selects or replaces an unrelated wire.");
                var context = JumperContext();
                var target = draft.Build(context);
                var change = new JumperEditChange(context, source, target, draft.Basis);
                var before = JumperGeometryProfile.Create(_breadboards, source);
                var after = JumperGeometryProfile.Create(_breadboards, target);
                int version = _scene.CableGeometryVersion;
                if (!_scene.ShowJumperEditPreview(after, version))
                    throw new InvalidOperationException("Scene changed during preparation.");
                ShowJumperHandles(target);
                _preparedJumperEdit = change;
                _preparedJumperProfile = after;
                _jumperEditSceneVersion = version;
                _jumperEditEpoch = _runtimeEpoch;
                OnOpenWorkspaceDock(new Button { Tag = "analysis" }, e);
                ResultBox.Text = "PREPARED ONLY / " + change.Reason + "\nBefore:\n" + before.ToText() + "\nCandidate:\n" + after.ToText() +
                    "\nChanges physical contacts: " + change.ChangesEndpoints + "; changes electrical model/contact graph: " + change.ChangesElectricalModel +
                    ".\nAmber overlay is a non-pickable presentation preview. NO clearance or DRC certificate. Acknowledge limitations before applying.\n" +
                    "A no-bend candidate is only a hypothetical lifted path here; after application the existing obstacle router determines its automatic displayed path.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                _scene.ClearCableGeometryPreview();
                ResultBox.Text = "Jumper candidate refused: " + ex.Message;
            }
        }
        private void FinishJumperGeometry(string id, string message)
        {
            InvalidateJumperGeometryPreparation();
            _scene.ClearCableGeometryPreview();
            RebuildElements();
            _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
            _selectedJumperId = id;
            ShowJumperSettings(id);
            var wire = JumperEditValue.Find(_breadboards, id);
            if (wire != null)
                JumperGeometryRequestBox.Text = JumperGeometryText.Format(JumperGeometryText.FromWire(wire));
            StatusLine.Text = message;
            JumperGeometryStatus.Text = "Undo " + _jumperEditHistory.UndoCount + "; redo " + _jumperEditHistory.RedoCount +
                ". Session history is not saved in the project. Reopen clears history; saved jumper bends/contacts persist normally.";
        }
        private void OnApplyJumperGeometry(object sender, RoutedEventArgs e)
        {
            bool committed = false;
            try
            {
                if (_preparedJumperEdit == null || _preparedJumperProfile == null)
                    throw new InvalidOperationException("Prepare an edited jumper candidate first.");
                if (_jumperEditSceneVersion != _scene.CableGeometryVersion || _jumperEditEpoch != _runtimeEpoch)
                    throw new InvalidOperationException("Scene/circuit changed; prepare the jumper candidate again.");
                if (SelectedGeometryJumper().Id != _preparedJumperEdit.Id)
                    throw new InvalidOperationException("Selected jumper changed; reprepare.");
                if (JumperGeometryAcknowledgement.IsChecked != true)
                    throw new InvalidOperationException("Acknowledge the geometry-only preview and missing clearance certification.");
                string id = _preparedJumperEdit.Id;
                _jumperEditHistory.Commit(_preparedJumperEdit, JumperContext(), JumperElectricalAcknowledgement.IsChecked == true);
                committed = true;
                FinishJumperGeometry(id, "Applied saved jumper geometry/contact edit; electrical runtime invalidated. Inspect clearance and rerun analysis.");
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                ResultBox.Text = (committed ? "Jumper model edit was applied; subsequent view/runtime refresh failed: " : "Jumper edit not applied: ") + ex.Message;
            }
        }
        private void OnUndoJumperGeometry(object sender, RoutedEventArgs e)
        {
            StepJumperGeometry(false);
        }
        private void OnRedoJumperGeometry(object sender, RoutedEventArgs e)
        {
            StepJumperGeometry(true);
        }
        private void StepJumperGeometry(bool redo)
        {
            bool committed = false;
            try
            {
                var change = redo ? _jumperEditHistory.NextRedo : _jumperEditHistory.NextUndo;
                if (change == null)
                    throw new InvalidOperationException("No matching jumper history entry.");
                if (SelectedGeometryJumper().Id != change.Id)
                    throw new InvalidOperationException("Select jumper " + change.Id + " before replaying its history.");
                if (JumperGeometryAcknowledgement.IsChecked != true)
                    throw new InvalidOperationException("Acknowledge that history replay also changes persistent geometry without clearance certification.");
                if (redo)
                    _jumperEditHistory.Redo(JumperContext(), JumperElectricalAcknowledgement.IsChecked == true);
                else
                    _jumperEditHistory.Undo(JumperContext(), JumperElectricalAcknowledgement.IsChecked == true);
                committed = true;
                FinishJumperGeometry(change.Id, redo ? "Jumper edit redone." : "Jumper edit undone.");
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                ResultBox.Text = (committed ? "Jumper history was replayed; subsequent view/runtime refresh failed: " :
                    "Jumper history replay refused without changing history: ") + ex.Message;
            }
        }
        private void OnClearJumperGeometryPreview(object sender, RoutedEventArgs e)
        {
            InvalidateJumperGeometryPreparation();
            _scene.ClearCableGeometryPreview();
            JumperGeometryStatus.Text = "Prepared candidate discarded. Saved jumper and electrical contacts unchanged.";
        }
        private void OnLoadJumperGeometry(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load saved-jumper geometry draft",
                Filter = "Text (*.txt)|*.txt|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                if (new FileInfo(dialog.FileName).Length > 262144)
                    throw new ArgumentException("Jumper draft file exceeds 256 KiB budget.");
                var draft = JumperGeometryText.Parse(File.ReadAllText(dialog.FileName, Encoding.UTF8));
                JumperGeometryRequestBox.Text = JumperGeometryText.Format(draft);
                JumperGeometryStatus.Text = "Draft loaded only. Select matching jumper and prepare; contacts and electrical values are unchanged.";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                ResultBox.Text = "Jumper draft import refused: " + ex.Message;
            }
        }
        private void OnSaveJumperGeometry(object sender, RoutedEventArgs e)
        {
            try
            {
                string text = JumperGeometryText.Format(JumperGeometryText.Parse(JumperGeometryRequestBox.Text));
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save jumper geometry draft, not project",
                    Filter = "Text (*.txt)|*.txt",
                    DefaultExt = ".txt",
                    AddExtension = true,
                    FileName = "jumper-geometry-draft.txt"
                };
                if (dialog.ShowDialog(this) == true)
                    File.WriteAllText(dialog.FileName, text, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                ResultBox.Text = "Jumper draft save refused: " + ex.Message;
            }
        }
        private void OnExportJumperGeometry(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_preparedJumperProfile == null || _jumperEditSceneVersion != _scene.CableGeometryVersion || _jumperEditEpoch != _runtimeEpoch)
                    throw new InvalidOperationException("Prepare a current jumper candidate before exporting its geometry.");
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Export candidate jumper centerline diagnostics, not manufacturing length",
                    Filter = "CSV (*.csv)|*.csv",
                    DefaultExt = ".csv",
                    AddExtension = true,
                    FileName = "jumper-candidate-geometry.csv"
                };
                if (dialog.ShowDialog(this) == true)
                    File.WriteAllText(dialog.FileName, _preparedJumperProfile.ToCsv(), Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is InvalidOperationException)
            {
                ResultBox.Text = "Jumper geometry export refused: " + ex.Message;
            }
        }
    }
}
