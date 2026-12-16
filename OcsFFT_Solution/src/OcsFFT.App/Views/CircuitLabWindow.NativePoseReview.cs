using System;
using System.Linq;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void ShowSelectedNativePoseReview()
        {
            try
            {
                if(_lastPicked.IsEmpty)
                {
                    SelectionLine.Text = "Select a native package before requesting its exact-pose review.";
                    return;
                }
                if(!_componentDragOwner.IsEmpty)
                    throw new ArgumentException("Finish or cancel the active drag before inspecting authoritative seating.");
                var source = SnapshotBenchDocument();
                if(source.PhysicalParts.TryGet(_lastPicked, out _))
                    throw new ArgumentException("Retained original-package seating uses its own carrier and lead review; native footprint substitution is disabled.");
                if(!source.Placements.TryGet(_lastPicked, out var pose))
                    throw new ArgumentException("Selected package has no authoritative saved pose.");
                var boards = source.BreadboardSeats.Seats.Where(s => s.Pin.Owner == _lastPicked)
                    .Select(s => s.Location.BoardId).Distinct().ToArray();
                if(boards.Length != 1)
                    throw new ArgumentException("Exact seated review requires actual contacts on one original board. A free package has no certified board seating.");
                var review = NativePoseReview.Inspect(source, _lastPicked, boards[0], pose);
                string report = review.Describe(16)
                    + "\n\nSpace/R: rotate around body centre. Ctrl+Space/R: rotate around the explicitly selected native terminal."
                    + "\nShift reverses the turn. A midpoint parity mismatch is refused, not repaired by an invisible translation."
                    + "\nSelected pot: Left/Right or A/D adjusts shaft; Shift is fine; Ctrl+arrows moves the package."
                    + "\nNo camera, physical contacts, values or history were changed by this inspection.";
                MessageBox.Show(this, report, "Exact native package seating", MessageBoxButton.OK, MessageBoxImage.Information);
                SelectionLine.Text = review.ReadyForPreparation
                    ? "Current native pose is exact under the existing planner. Inspection only; no document change."
                    : "Current native pose has explicit review findings. Inspection only; no document change.";
            }
            catch(Exception error) when(error is ArgumentException || error is InvalidOperationException)
            {
                SelectionLine.Text = "Native pose review unavailable: " + error.Message;
            }
        }
    }
}
