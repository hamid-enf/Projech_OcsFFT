using System;
using System.Windows.Input;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private bool TryAdjustSelectedPotentiometer(KeyEventArgs e)
        {
            int direction = e.Key == Key.Left || e.Key == Key.A ? -1
                : e.Key == Key.Right || e.Key == Key.D ? 1 : 0;
            if(direction == 0 || _lastPicked.IsEmpty) return false;
            // Ctrl remains placement nudge; Alt/system shortcuts remain owned
            // by WPF. Shift chooses a finer shaft increment, not faster pan.
            if((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0)
                return false;
            bool manual = _physicalParts.TryGet(_lastPicked, out var retained)
                ? retained.Construction().Analog?.Potentiometer != null
                : _values.TryGet(_lastPicked, out var value) && value.Potentiometer != null;
            if(!manual) return false;
            StopWorkbenchNavigation();
            e.Handled = true;
            try
            {
                RequirePhysicalPublicationIdle();
                var original = SnapshotBenchDocument();
                WorkbenchPotentiometerEdit.TryPosition(original, _lastPicked, out double previous);
                bool fine = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                double next = WorkbenchPotentiometerEdit.Destination(previous, direction, fine);
                if(next == previous)
                {
                    StatusLine.Text = "Potentiometer is at its mechanical end stop.";
                    return true;
                }
                var candidate = WorkbenchPotentiometerEdit.Prepare(original, _lastPicked, direction, fine);
                AdoptPhysicalProjectAtomically(candidate, original);
                StatusLine.Text = "Potentiometer shaft: " + next.ToString("P1",
                    System.Globalization.CultureInfo.InvariantCulture)
                    + ". Left/Right or A/D adjusts; Shift is fine; Ctrl moves. Next Play uses the changed network.";
            }
            catch(Exception error) when(error is ArgumentException || error is InvalidOperationException)
            {
                StatusLine.Text = "Potentiometer adjustment refused; pause playback if running. " + error.Message;
            }
            return true;
        }
    }
}
