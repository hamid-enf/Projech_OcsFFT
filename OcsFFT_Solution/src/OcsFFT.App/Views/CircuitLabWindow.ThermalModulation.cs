using System;
using System.IO;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private ThermalModulationReport _lastThermalModulation;
        private async void OnThermalModulation(object sender, RoutedEventArgs e)
        { LabLogOperation();
            await RunDiodeThermal(true, e, modulation: true);
        }
        private void OnShowThermalModulation(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastThermalModulation == null)
            {
                ResultBox.Text = "Run a complete current thermal modulation analysis before opening the harmonic readback.";
                return;
            }
            try
            {
                _lastThermalModulation.Validate();
                new ThermalModulationWindow(this, _lastThermalModulation).Show();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Thermal modulation viewer refused inconsistent result: " + ex.Message;
            }
        }
        private void OnThermalModulationRequestChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_built)
                InvalidateRuntime("Thermal modulation request edited");
        }
        private void OnLoadThermalModulationRequest(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load explicit harmonic heat modulation request",
                Filter = "Thermal modulation request (*.txt)|*.txt|All files (*.*)|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                if (new FileInfo(dialog.FileName).Length > 131072)
                    throw new ArgumentException("Thermal modulation request file exceeds 128 KiB.");
                var request = ThermalModulationText.Parse(File.ReadAllText(dialog.FileName));
                ThermalModulationRequestBox.Text = ThermalModulationText.Format(request);
                InvalidateRuntime("Thermal harmonic request loaded");
                ResultBox.Text = "Loaded explicit heat phasors and use assumptions. Syntax only; dynamic owner membership, capacities, derivatives and decay are checked at analysis time.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Thermal modulation request load refused: " + ex.Message;
            }
        }
        private void OnSaveThermalModulationRequest(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            try
            {
                string normalized = ThermalModulationText.Format(ThermalModulationText.Parse(ThermalModulationRequestBox.Text));
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save harmonic heat modulation request; not full electrical AC",
                    Filter = "Thermal modulation request (*.txt)|*.txt",
                    DefaultExt = ".txt",
                    AddExtension = true,
                    FileName = "thermal-harmonic-request.txt"
                };
                if (dialog.ShowDialog(this) != true)
                    return;
                File.WriteAllText(dialog.FileName, normalized, new UTF8Encoding(false));
                ResultBox.Text = "Saved heat phasors and quasi-static assumptions only; no calibrated frequency range, heater DC offset or physical validity inferred.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Thermal modulation request save refused: " + ex.Message;
            }
        }
    }
}
