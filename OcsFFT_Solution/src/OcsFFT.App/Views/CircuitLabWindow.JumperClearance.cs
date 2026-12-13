using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private CancellationTokenSource _jumperClearanceCancellation;
        private long _jumperClearanceGeneration;
        private bool _jumperClearanceBusy;
        private JumperClearancePreparation _jumperClearancePreparation;
        private JumperCheckedEdit _checkedJumperEdit;
        private void CancelJumperClearanceCheck()
        {
            _jumperClearanceCancellation?.Cancel();
            _jumperClearanceGeneration++;
            _checkedJumperEdit = null;
            _checkedJumperBatch = null;
        }
        private void OnCancelJumperClearance(object sender, RoutedEventArgs e)
        { LabLogOperation();
            CancelJumperClearanceCheck();
            JumperGeometryStatus.Text = "Pending clearance cancelled/invalidated. No geometry or history changed. Prepare/check again before applying.";
        }
        private void OnJumperClearanceSettingsChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded)
                return;
            CancelJumperClearanceCheck();
            JumperGeometryAcknowledgement.IsChecked = false;
        }
        private JumperClearanceOptions ReadJumperClearanceOptions()
        {
            double margin = RuntimeNumber(JumperClearanceMarginBox.Text) / 1000;
            int budget;
            if (!int.TryParse(JumperClearanceBudgetBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out budget))
                throw new ArgumentException("Jumper clearance comparison budget must be an integer.");
            // Must match the actual rendered insulation radius; changing the
            // diagnostic radius alone must never quietly pass a thicker wire.
            return new JumperClearanceOptions(.00055, margin, budget);
        }
        private CancellationToken BeginJumperClearanceWorker()
        {
            _jumperClearanceCancellation?.Cancel();
            _jumperClearanceCancellation?.Dispose();
            _jumperClearanceCancellation = new CancellationTokenSource();
            _jumperClearanceGeneration++;
            _jumperClearanceBusy = true;
            return _jumperClearanceCancellation.Token;
        }
        private bool JumperClearanceCurrent(long generation, int version, int epoch, CancellationToken cancellation)
        {
            return !_cableGeometryClosed && !cancellation.IsCancellationRequested && generation == _jumperClearanceGeneration &&
                version == _scene.CableGeometryVersion && epoch == _runtimeEpoch;
        }
        private async void OnCheckJumperClearance(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_jumperClearanceBusy)
                return;
            long generation = -1;
            int version = _scene.CableGeometryVersion, epoch = _runtimeEpoch;
            try
            {
                if (_preparedJumperEdit == null || _jumperClearancePreparation == null || _preparedJumperProfile == null ||
                    _jumperEditSceneVersion != version || _jumperEditEpoch != epoch || SelectedGeometryJumper().Id != _preparedJumperEdit.Id)
                    throw new InvalidOperationException("Prepare a current selected-jumper candidate before checking.");
                var scene = _scene.CableGeometrySnapshot?.JumperSnapshot();
                if (scene == null)
                    throw new InvalidOperationException("No current captured geometry available.");
                var options = ReadJumperClearanceOptions();
                var preparation = _jumperClearancePreparation;
                var cancellation = BeginJumperClearanceWorker();
                generation = _jumperClearanceGeneration;
                _checkedJumperEdit = null;
                JumperGeometryAcknowledgement.IsChecked = false;
                ResultBox.Text = "Checking typed-identity jumper candidate against captured bodies, its own path and every peer. Incomplete checks refuse; original model remains unchanged…";
                var result = await Task.Run(() => preparation.Check(scene, options, cancellation), cancellation);
                if (!JumperClearanceCurrent(generation, version, epoch, cancellation) || !ReferenceEquals(preparation, _jumperClearancePreparation))
                    return;
                _checkedJumperEdit = result;
                ResultBox.Text = _preparedJumperProfile.ToText() + "\n" + result.Clearance.ToText();
                _scene.ShowJumperClearanceWitnesses(result.Clearance, version);
                JumperGeometryStatus.Text = result.Clearance.Passed ?
                    "Supplied body/peer checks passed, not physical certification. Review and acknowledge, then Apply explicitly." :
                    "Clearance refused/incomplete. Inspect red witnesses/report; applying is blocked. No override supplied.";
            }
            catch (OperationCanceledException)
            {
                if (generation == _jumperClearanceGeneration)
                    ResultBox.Text = "Jumper clearance cancelled; no partial pass published.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                if (version == _scene.CableGeometryVersion && epoch == _runtimeEpoch &&
                    (generation < 0 || generation == _jumperClearanceGeneration))
                    ResultBox.Text = "Jumper clearance refused: " + ex.Message;
            }
            finally
            {
                _jumperClearanceBusy = false;
            }
        }
        private async Task ReplayCheckedJumperHistory(bool redo)
        {
            if (_jumperClearanceBusy)
                return;
            bool committed = false;
            long generation = -1;
            int version = _scene.CableGeometryVersion, epoch = _runtimeEpoch;
            try
            {
                var change = redo ? _jumperEditHistory.NextRedo : _jumperEditHistory.NextUndo;
                if (change == null || SelectedGeometryJumper().Id != change.Id)
                    throw new InvalidOperationException("Select the jumper identified by the next history entry.");
                if (JumperGeometryAcknowledgement.IsChecked != true)
                    throw new InvalidOperationException("Acknowledge supplied-check limitations before history replay.");
                bool electrical = JumperElectricalAcknowledgement.IsChecked == true;
                if (change.ChangesElectricalModel && !electrical)
                    throw new InvalidOperationException("History replay changes physical contacts/model; explicit electrical acknowledgement required.");
                var scene = _scene.CableGeometrySnapshot?.JumperSnapshot();
                if (scene == null)
                    throw new InvalidOperationException("No captured geometry for mandatory history clearance revalidation.");
                var preparation = new JumperReplayPreparation(_jumperEditHistory, JumperContext(), redo, version);
                var options = ReadJumperClearanceOptions();
                InvalidateJumperGeometryPreparation();
                var cancellation = BeginJumperClearanceWorker();
                generation = _jumperClearanceGeneration;
                ResultBox.Text = "Rechecking the requested historical path against CURRENT peers/bodies before any history mutation…";
                var result = await Task.Run(() => preparation.Check(scene, options, cancellation), cancellation);
                if (!JumperClearanceCurrent(generation, version, epoch, cancellation) || _selectedJumperId != result.Id)
                    return;
                ResultBox.Text = result.Clearance.ToText();
                _scene.ShowJumperClearanceWitnesses(result.Clearance, version);
                result.Replay(_jumperEditHistory, JumperContext(), version, electrical);
                committed = true;
                FinishJumperGeometry(result.Id, redo ? "Checked jumper history redone." : "Checked jumper history undone.");
            }
            catch (OperationCanceledException)
            {
                if (generation == _jumperClearanceGeneration)
                    ResultBox.Text = "Jumper history clearance cancelled; history unchanged.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                if (committed || version == _scene.CableGeometryVersion && epoch == _runtimeEpoch &&
                    (generation < 0 || generation == _jumperClearanceGeneration))
                    ResultBox.Text = (committed ? "History model replay succeeded; subsequent view refresh failed: " :
                        "History replay refused without mutation: ") + ex.Message;
            }
            finally
            {
                _jumperClearanceBusy = false;
            }
        }
        private void OnFreezeCapturedJumperPolyline(object sender, RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                PrepareJumperInteraction();
                var wire = SelectedGeometryJumper();
                var scene = _scene.CableGeometrySnapshot?.JumperSnapshot();
                if (scene == null)
                    throw new InvalidOperationException("No current captured centerline available.");
                var capture = scene.CapturePolyline(_breadboards, wire);
                if (JumperEditValue.Same(wire, capture.Candidate))
                    throw new InvalidOperationException("Selected jumper is already this exact saved polyline; nothing to freeze.");
                JumperGeometryRequestBox.Text = JumperGeometryText.Format(JumperGeometryText.FromWire(capture.Candidate));
                OnPrepareJumperGeometry(this, e);
                ResultBox.Text = capture.ToText() + "\n" + ResultBox.Text;
                JumperGeometryStatus.Text = _preparedJumperEdit == null ?
                    "Captured polyline preparation refused; inspect report. No source model changed." :
                    "Captured polyline staged without smoothing or added lift. Run the mandatory clearance check, review, then Apply. No model changed yet.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Exact captured polyline refused: " + ex.Message;
            }
        }
        private void OnCopyCapturedJumperAnchors(object sender, RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                PrepareJumperInteraction();
                var wire = SelectedGeometryJumper();
                var snapshot = _scene.CableGeometrySnapshot?.JumperSnapshot();
                if (snapshot == null)
                    throw new InvalidOperationException("No typed captured jumper path available.");
                var anchors = snapshot.CapturedBends(_breadboards, wire);
                if (anchors.Count == 0)
                    throw new InvalidOperationException("Captured path has no intermediate anchors. Add explicit bends manually.");
                var candidate = JumperEditValue.WithPathMode(JumperEditValue.WithBends(wire, anchors), false);
                JumperGeometryRequestBox.Text = JumperGeometryText.Format(JumperGeometryText.FromWire(candidate));
                OnPrepareJumperGeometry(this, e);
                JumperGeometryStatus.Text = "Captured centerline copied as EDITABLE anchors only. Legacy lifts/rounding change the resulting path; this is NOT an exact freeze. Run the mandatory check before Apply.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Captured jumper anchor copy refused: " + ex.Message;
            }
        }
    }
}
