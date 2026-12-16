using System;
using System.Threading.Tasks;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private bool _libraryPlacementBusy;

        private void OnEditSelectedLibraryPart(object sender, RoutedEventArgs e)
        {
            if (_runtimeBusy || (_runtimeSession != null && !_runtimePaused)
                || (_projectPhysicalSession != null && !_runtimePaused))
            {
                StatusLine.Text = "Pause the circuit before editing component parameters.";
                return;
            }
            if (_physicalParts.TryGet(_lastPicked, out _))
            {
                OnEditProjectPhysical(sender, e);
                return;
            }
            var component = _graph.Component(_lastPicked);
            var template = component == null ? null : PartLibrary.Resolve(component, _values);
            if (template == null)
            {
                StatusLine.Text = "Select a placed component first.";
                return;
            }
            if (template.IsDiode)
                OnConfigureJunctionExtension(sender, e);
            else if (!template.IsSource)
                OnConfigureSelectedPassive(sender, e);
            else
                StatusLine.Text = "Use the supply or generator settings for bench sources.";
        }

        private async void OpenSimpleAnalogLibrary()
        {
            if (_libraryPlacementBusy)
            {
                StatusLine.Text = "A component placement is already being prepared.";
                return;
            }
            LabLogOperation();
            try
            {
                var browser = new AnalogLibraryWindow(_discreteSourceShelf) { Owner = this };
                if (browser.ShowDialog() != true)
                    return;
                if (browser.OpenAdvancedBrowser)
                {
                    OpenAdvancedLibrary();
                    return;
                }
                var entry = browser.SelectedEntry;
                if (entry == null)
                    return;
                if (!entry.IsPhysical)
                {
                    ConfigureAndPlaceTemplate(entry.Template, entry.Source, browser.EditBeforePlacement);
                    return;
                }
                ProjectPhysicalPart configured = entry.PhysicalPart;
                if (browser.EditBeforePlacement)
                {
                    var editor = new ProjectPhysicalPartWindow(configured) { Owner = this };
                    if (editor.ShowDialog() != true)
                        return;
                    configured = editor.Result;
                }
                _libraryPlacementBusy = true;
                StatusLine.Text = "Finding a free place for " + entry.Name + "…";
                var snapshot = SnapshotBenchDocument();
                string signature = snapshot.ToJson();
                var board = _activeBoardId;
                var retained = configured;
                var transaction = await Task.Run(() => AnalogLibraryPlacement.Prepare(
                    snapshot, entry, board, configured: retained));
                // User interaction may continue while domain geometry is fitted.
                // Never replace edits made after this placement request began.
                if (!string.Equals(SnapshotBenchDocument().ToJson(), signature, StringComparison.Ordinal))
                {
                    StatusLine.Text = "The circuit changed while placement was prepared. Nothing was overwritten; choose the component again.";
                    return;
                }
                AdoptPhysicalProjectAtomically(transaction.Project);
                // A retained construction that cannot be seated is safely
                // staged beside the board with its original named pins. The
                // document publisher restores the user's previous camera pose,
                // so explicitly refit this one fallback to keep it visible.
                // Seated parts remain in the current framing to avoid needless
                // camera jumps during ordinary library insertion.
                if (!transaction.Seated)
                    _scene.FitWorkbench(_breadboards, _placements);
                _lastPicked = transaction.Owner;
                _lastPin = default(PinId);
                ShowValue(transaction.Owner);
                RefreshGraphLine();
                RefreshNetChoices();
                SelectionLine.Text = transaction.Reference + " · " + entry.Name;
                StatusLine.Text = transaction.Notice;
                ResultBox.Text = transaction.Notice + "\n\n" + entry.ModelHint + "\n" + entry.Evidence;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is NotSupportedException)
            {
                LabLogException(ex);
                StatusLine.Text = "Component placement was not completed.";
                ResultBox.Text = "No partial component was published.\n\n" + ex.Message;
                MessageBox.Show(this, ex.Message, "Component placement", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            finally
            {
                _libraryPlacementBusy = false;
            }
        }
    }
}
