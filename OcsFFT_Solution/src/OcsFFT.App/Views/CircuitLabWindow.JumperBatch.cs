using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private readonly JumperBatchHistory _jumperBatchHistory = new JumperBatchHistory();
        private JumperBatchChange _preparedJumperBatch;
        private JumperBatchClearancePreparation _jumperBatchPreparation;
        private JumperCheckedBatch _checkedJumperBatch;
        private int _jumperBatchVersion;
        private int _jumperBatchEpoch;
        private void InvalidateJumperBatchPreparation()
        {
            CancelJumperClearanceCheck();
            _preparedJumperBatch = null;
            _jumperBatchPreparation = null;
            _checkedJumperBatch = null;
            if (JumperBatchAcknowledgement != null)
                JumperBatchAcknowledgement.IsChecked = false;
            if (JumperBatchElectricalAcknowledgement != null)
                JumperBatchElectricalAcknowledgement.IsChecked = false;
        }
        private void OnJumperBatchTextChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded)
                return;
            InvalidateJumperBatchPreparation();
            _scene.ClearCableGeometryPreview();
        }
        private void OnReadJumperBatch(object sender, RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                PrepareJumperInteraction();
                var ids = new List<string>();
                foreach (string raw in JumperBatchIdsBox.Text.Replace("\r", "").Split('\n'))
                    if (raw.Trim().Length > 0)
                        ids.Add(raw.Trim());
                if (ids.Count == 0)
                    throw new ArgumentException("Enter one existing jumper id per selection line; no implicit all-circuit selection.");
                JumperBatchRequestBox.Text = JumperBatchText.Format(JumperBatchText.FromWorkspace(_breadboards, ids));
                JumperBatchStatus.Text = "Selected identities copied to a draft only. Edit final contacts/anchors, then prepare and check. No jumper changed.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Batch readback refused: " + ex.Message;
            }
        }
        private void OnCaptureJumperBatchPolylines(object sender, RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                PrepareJumperInteraction();
                var scene = _scene.CableGeometrySnapshot?.JumperSnapshot();
                if (scene == null)
                    throw new InvalidOperationException("No current typed geometry capture available.");
                var drafts = new List<JumperGeometryDraft>();
                var ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                var summary = new StringBuilder("CAPTURED MULTI-JUMPER POLYLINE DRAFTS / saved model unchanged\n");
                foreach (string raw in JumperBatchIdsBox.Text.Replace("\r", "").Split('\n'))
                {
                    string id = raw.Trim();
                    if (id.Length == 0)
                        continue;
                    if (!ids.Add(id) || ids.Count > 64)
                        throw new ArgumentException("Choose 1..64 distinct existing jumper identities.");
                    var wire = JumperEditValue.Find(_breadboards, id);
                    if (wire == null)
                        throw new ArgumentException("Selected captured jumper no longer exists: " + id);
                    var capture = scene.CapturePolyline(_breadboards, wire);
                    drafts.Add(JumperGeometryText.FromWire(capture.Candidate));
                    summary.AppendLine(capture.ToText());
                }
                var batch = new JumperBatchDraft("Captured direct polylines; no simplification or electrical parameter inference", drafts);
                JumperBatchRequestBox.Text = JumperBatchText.Format(batch);
                InvalidateJumperBatchPreparation();
                ResultBox.Text = summary.ToString();
                JumperBatchStatus.Text = "All selected captured polylines copied into a draft. No partial model replacement. Prepare and check the whole batch before Apply.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Batch polyline capture refused without model mutation: " + ex.Message;
            }
        }
        private void OnPrepareJumperBatch(object sender, RoutedEventArgs e)
        { LabLogOperation();
            InvalidateJumperBatchPreparation();
            try
            {
                PrepareJumperInteraction();
                InvalidateJumperGeometryPreparation();
                var draft = JumperBatchText.Parse(JumperBatchRequestBox.Text);
                var context = JumperContext();
                var change = draft.Prepare(context);
                int version = _scene.CableGeometryVersion;
                var preparation = new JumperBatchClearancePreparation(context, change, version);
                var profiles = new List<JumperGeometryProfile>();
                foreach (var wire in change.After)
                    profiles.Add(JumperGeometryProfile.Create(_breadboards, wire));
                if (!_scene.ShowJumperBatchPreview(profiles.AsReadOnly(), version))
                    throw new InvalidOperationException("Scene changed while staging the batch preview.");
                _preparedJumperBatch = change;
                _jumperBatchPreparation = preparation;
                _jumperBatchVersion = version;
                _jumperBatchEpoch = _runtimeEpoch;
                OnOpenWorkspaceDock(new Button { Tag = "analysis" }, e);
                ResultBox.Text = "PREPARED ATOMIC JUMPER BATCH / " + change.Reason + "\nJumpers " + change.Count +
                    "; changed endpoint assignments " + change.ContactChanges + "; electrical changes " + change.ChangesElectricalModel +
                    ".\nFinal hole assignment validated as a whole, so intended endpoint swaps do not suffer transient occupancy conflicts.\n" +
                    "Amber overlays are proposals only. Run the mandatory whole-batch body/self/peer gate, including candidate-to-candidate pairs, before applying.\n" +
                    "No source geometry/contacts/model/history has changed. Automatic destination routes are not accepted by this gate.";
                JumperBatchStatus.Text = "Batch prepared, not checked. Apply remains blocked until a current passing report and acknowledgements.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                _scene.ClearCableGeometryPreview();
                ResultBox.Text = "Batch preparation refused without mutation: " + ex.Message;
            }
        }
        private async void OnCheckJumperBatch(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_jumperClearanceBusy)
                return;
            int version = _scene.CableGeometryVersion, epoch = _runtimeEpoch;
            long generation = -1;
            try
            {
                if (_jumperBatchPreparation == null || _preparedJumperBatch == null ||
                    version != _jumperBatchVersion || epoch != _jumperBatchEpoch)
                    throw new InvalidOperationException("Prepare a current batch first.");
                var scene = _scene.CableGeometrySnapshot?.JumperSnapshot();
                if (scene == null)
                    throw new InvalidOperationException("No complete scene geometry snapshot available.");
                var options = ReadJumperClearanceOptions();
                var preparation = _jumperBatchPreparation;
                var cancellation = BeginJumperClearanceWorker();
                generation = _jumperClearanceGeneration;
                _checkedJumperBatch = null;
                JumperBatchAcknowledgement.IsChecked = false;
                ResultBox.Text = "Checking batch candidates against all unchanged captured peers and every candidate pair. Replaced originals excluded only by unique typed jumper identity…";
                var checkedBatch = await Task.Run(() => preparation.Check(scene, options, cancellation), cancellation);
                if (!JumperClearanceCurrent(generation, version, epoch, cancellation) || !ReferenceEquals(preparation, _jumperBatchPreparation))
                    return;
                _checkedJumperBatch = checkedBatch;
                ResultBox.Text = checkedBatch.Clearance.ToText();
                _scene.ShowJumperClearanceWitnesses(checkedBatch.Clearance, version);
                JumperBatchStatus.Text = checkedBatch.Clearance.Passed ?
                    "Supplied whole-batch checks passed, not physical certification. Acknowledge and Apply explicitly." :
                    "Batch check refused/incomplete. No partial route is applied and no clearance override exists.";
            }
            catch (OperationCanceledException)
            {
                if (generation == _jumperClearanceGeneration)
                    ResultBox.Text = "Batch clearance cancelled; no partial pass published.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                if (version == _scene.CableGeometryVersion && epoch == _runtimeEpoch && (generation < 0 || generation == _jumperClearanceGeneration))
                    ResultBox.Text = "Batch clearance refused: " + ex.Message;
            }
            finally { _jumperClearanceBusy = false; }
        }
        private void FinishJumperBatch(string message)
        {
            InvalidateJumperBatchPreparation();
            InvalidateJumperGeometryPreparation();
            _scene.ClearCableGeometryPreview();
            RebuildElements();
            _scene.Rebuild(_graph, _placements, _breadboardSeats, _breadboards, _wireRoutes);
            _jumperHandleWire = null;
            JumperBatchStatus.Text = message + " Session batch undo " + _jumperBatchHistory.UndoCount + "; redo " + _jumperBatchHistory.RedoCount +
                ". Electrical runtime invalidated. Single and batch histories share the model but refuse stale intervening state.";
        }
        private void OnApplyJumperBatch(object sender, RoutedEventArgs e)
        { LabLogOperation();
            bool committed = false;
            try
            {
                if (_checkedJumperBatch == null || _preparedJumperBatch == null ||
                    _jumperBatchVersion != _scene.CableGeometryVersion || _jumperBatchEpoch != _runtimeEpoch)
                    throw new InvalidOperationException("A passing current-scene batch report is mandatory before Apply.");
                if (JumperBatchAcknowledgement.IsChecked != true)
                    throw new InvalidOperationException("Acknowledge supplied-geometry-check limitations for the entire batch.");
                _checkedJumperBatch.Commit(_jumperBatchHistory, JumperContext(), _scene.CableGeometryVersion,
                    JumperBatchElectricalAcknowledgement.IsChecked == true);
                committed = true;
                FinishJumperBatch("Checked batch applied atomically.");
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = (committed ? "Batch model was applied; subsequent view/runtime refresh failed: " : "Batch refused without mutation: ") + ex.Message;
            }
        }
        private async void OnUndoJumperBatch(object sender, RoutedEventArgs e)
        { LabLogOperation();
            await ReplayJumperBatch(false);
        }
        private async void OnRedoJumperBatch(object sender, RoutedEventArgs e)
        { LabLogOperation();
            await ReplayJumperBatch(true);
        }
        private async Task ReplayJumperBatch(bool redo)
        {
            if (_jumperClearanceBusy)
                return;
            bool committed = false;
            long generation = -1;
            int version = _scene.CableGeometryVersion, epoch = _runtimeEpoch;
            try
            {
                var change = redo ? _jumperBatchHistory.NextRedo : _jumperBatchHistory.NextUndo;
                if (change == null)
                    throw new InvalidOperationException("No batch history in the requested direction.");
                if (JumperBatchAcknowledgement.IsChecked != true)
                    throw new InvalidOperationException("Acknowledge supplied-check limitations before batch history replay.");
                bool electrical = JumperBatchElectricalAcknowledgement.IsChecked == true;
                if (change.ChangesElectricalModel && !electrical)
                    throw new InvalidOperationException("Batch history changes contacts/model; electrical acknowledgement required.");
                var scene = _scene.CableGeometrySnapshot?.JumperSnapshot();
                if (scene == null)
                    throw new InvalidOperationException("No current scene for mandatory history revalidation.");
                var preparation = new JumperBatchReplayPreparation(_jumperBatchHistory, JumperContext(), redo, version);
                var options = ReadJumperClearanceOptions();
                InvalidateJumperBatchPreparation();
                InvalidateJumperGeometryPreparation();
                var cancellation = BeginJumperClearanceWorker();
                generation = _jumperClearanceGeneration;
                var result = await Task.Run(() => preparation.Check(scene, options, cancellation), cancellation);
                if (!JumperClearanceCurrent(generation, version, epoch, cancellation))
                    return;
                ResultBox.Text = result.Clearance.ToText();
                _scene.ShowJumperClearanceWitnesses(result.Clearance, version);
                result.Replay(_jumperBatchHistory, JumperContext(), version, electrical);
                committed = true;
                FinishJumperBatch(redo ? "Checked batch redone." : "Checked batch undone.");
            }
            catch (OperationCanceledException)
            {
                if (generation == _jumperClearanceGeneration)
                    ResultBox.Text = "Batch history clearance cancelled; model/history unchanged.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                if (committed || version == _scene.CableGeometryVersion && epoch == _runtimeEpoch && (generation < 0 || generation == _jumperClearanceGeneration))
                    ResultBox.Text = (committed ? "Batch history replay succeeded; subsequent refresh failed: " : "Batch history refused without mutation: ") + ex.Message;
            }
            finally { _jumperClearanceBusy = false; }
        }
        private void OnLoadJumperBatch(object sender, RoutedEventArgs e)
        { LabLogOperation();
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Load atomic jumper batch draft", Filter = "Text (*.txt)|*.txt|All files (*.*)|*.*" };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                if (new FileInfo(dialog.FileName).Length > 2097152)
                    throw new ArgumentException("Batch draft file exceeds 2 MiB budget.");
                JumperBatchRequestBox.Text = JumperBatchText.Format(JumperBatchText.Parse(File.ReadAllText(dialog.FileName, Encoding.UTF8)));
                JumperBatchStatus.Text = "Draft loaded only, no model changes. Prepare/check before applying.";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                LabLogException(ex);
                ResultBox.Text = "Batch import refused: " + ex.Message;
            }
        }
        private void OnSaveJumperBatch(object sender, RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                string text = JumperBatchText.Format(JumperBatchText.Parse(JumperBatchRequestBox.Text));
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save atomic jumper draft, not project", Filter = "Text (*.txt)|*.txt", DefaultExt = ".txt", AddExtension = true,
                    FileName = "jumper-batch-draft.txt"
                };
                if (dialog.ShowDialog(this) == true)
                {
                    // Atomic temp+replace, the same standard as project save:
                    // an interrupted write must not truncate an existing draft.
                    string full = Path.GetFullPath(dialog.FileName);
                    string dir = Path.GetDirectoryName(full);
                    if (string.IsNullOrEmpty(dir)) dir = Environment.CurrentDirectory;
                    string temporary = Path.Combine(dir, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
                    try
                    {
                        File.WriteAllText(temporary, text, Encoding.UTF8);
                        File.Move(temporary, full, true);
                    }
                    finally
                    {
                        try { if (File.Exists(temporary)) File.Delete(temporary); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                LabLogException(ex);
                ResultBox.Text = "Batch save refused: " + ex.Message;
            }
        }
        private void OnExportJumperBatchClearance(object sender, RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                if (_checkedJumperBatch == null || _jumperBatchVersion != _scene.CableGeometryVersion || _jumperBatchEpoch != _runtimeEpoch)
                    throw new InvalidOperationException("Check a current batch before exporting its supplied-clearance ledger.");
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Export candidate batch clearance, not manufacturing certification", Filter = "CSV (*.csv)|*.csv", DefaultExt = ".csv",
                    AddExtension = true, FileName = "jumper-batch-clearance.csv"
                };
                if (dialog.ShowDialog(this) == true)
                {
                    // Atomic temp+replace, matching every other export in this
                    // window: a failed write leaves any previous CSV intact.
                    string full = Path.GetFullPath(dialog.FileName);
                    string dir = Path.GetDirectoryName(full);
                    if (string.IsNullOrEmpty(dir)) dir = Environment.CurrentDirectory;
                    string temporary = Path.Combine(dir, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
                    try
                    {
                        File.WriteAllText(temporary, _checkedJumperBatch.Clearance.ToCsv(), Encoding.UTF8);
                        File.Move(temporary, full, true);
                    }
                    finally
                    {
                        try { if (File.Exists(temporary)) File.Delete(temporary); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Batch clearance export refused: " + ex.Message;
            }
        }
    }
}
