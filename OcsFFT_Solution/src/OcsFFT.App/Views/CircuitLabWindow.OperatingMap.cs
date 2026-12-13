using System;
using System.IO;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private ElectrothermalMapReport _lastOperatingMap;
        private async void OnElectrothermalOperatingMap(object sender, RoutedEventArgs e)
        { LabLogOperation();
            await RunDiodeThermal(true, e, operatingMap: true);
        }
        private void OnShowElectrothermalOperatingMap(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastOperatingMap == null)
            {
                ResultBox.Text = "Run a current complete mixed electrothermal operating map before opening the sampled grid.";
                return;
            }
            try
            {
                _lastOperatingMap.Validate();
                new ElectrothermalMapWindow(this, _lastOperatingMap).Show();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Operating-map viewer refused inconsistent result: " + ex.Message;
            }
        }
        private void OnLoadOperatingMapRequest(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load explicit electrothermal operating-map request",
                Filter = "Operating map request (*.txt)|*.txt|All files (*.*)|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                if (new FileInfo(dialog.FileName).Length > 262144)
                    throw new ArgumentException("Map request file exceeds 256 KiB.");
                var request = ElectrothermalMapText.Parse(File.ReadAllText(dialog.FileName));
                OperatingMapRequestBox.Text = ElectrothermalMapText.Format(request);
                InvalidateRuntime("Operating-map request loaded; previous result invalidated");
                ResultBox.Text = "Loaded " + request.ScenarioCount + " requested scenarios. Syntax only; owners, model validity and work budget are checked against the circuit when run.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Operating-map request load refused: " + ex.Message;
            }
        }
        private void OnSaveOperatingMapRequest(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            try
            {
                var request = ElectrothermalMapText.Parse(OperatingMapRequestBox.Text);
                string normalized = ElectrothermalMapText.Format(request);
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save electrothermal operating-map request and attributed limits",
                    Filter = "Operating map request (*.txt)|*.txt",
                    DefaultExt = ".txt",
                    AddExtension = true,
                    FileName = "electrothermal-operating-map-request.txt"
                };
                if (dialog.ShowDialog(this) != true)
                    return;
                File.WriteAllText(dialog.FileName, normalized, new UTF8Encoding(false));
                ResultBox.Text = "Saved request, not a calibrated model or accepted operating envelope. Thermal specifications/links/surfaces remain in their separate explicit inputs.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Operating-map request save refused: " + ex.Message;
            }
        }
        private void OnOperatingMapRequestChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (!_built)
                return;
            InvalidateRuntime("Operating-map request edited");
        }
    }
}
