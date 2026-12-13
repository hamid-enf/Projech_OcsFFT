using System;
using System.IO;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private MixedNoiseMapReport _lastMixedNoiseMap;
        private async void OnMixedNoiseMap(object sender, RoutedEventArgs e)
        { LabLogOperation();
            await RunDiodeThermal(true, e, operatingMap: true, noiseMap: true);
        }
        private void OnShowMixedNoiseMap(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastMixedNoiseMap == null)
            {
                ResultBox.Text = "Run a complete current mixed thermal/noise map before opening the source/transfer readback.";
                return;
            }
            try
            {
                _lastMixedNoiseMap.Validate();
                new MixedNoiseMapWindow(this, _lastMixedNoiseMap).Show();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Mixed-noise viewer refused inconsistent retained result: " + ex.Message;
            }
        }
        private void OnMixedNoiseSettingsChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_built)
                InvalidateRuntime("Mixed-noise settings edited; pending/current result invalidated");
        }
        private void OnLoadMixedNoiseSettings(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load explicit mixed thermal/noise settings",
                Filter = "Noise settings (*.txt)|*.txt|All files (*.*)|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                if (new FileInfo(dialog.FileName).Length > 131072)
                    throw new ArgumentException("Noise settings file exceeds 128 KiB.");
                var settings = MixedNoiseMapText.Parse(File.ReadAllText(dialog.FileName));
                MixedNoiseSettingsBox.Text = MixedNoiseMapText.Format(settings);
                InvalidateRuntime("Mixed-noise settings loaded");
                ResultBox.Text = "Loaded explicit receiver/band limits. Operating-map request and thermal specifications are separate; no model calibration is inferred.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Mixed-noise settings load refused: " + ex.Message;
            }
        }
        private void OnSaveMixedNoiseSettings(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            try
            {
                string normalized = MixedNoiseMapText.Format(MixedNoiseMapText.Parse(MixedNoiseSettingsBox.Text));
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save mixed thermal/noise receiver and attributed RMS bounds",
                    Filter = "Noise settings (*.txt)|*.txt",
                    DefaultExt = ".txt",
                    AddExtension = true,
                    FileName = "mixed-noise-map-settings.txt"
                };
                if (dialog.ShowDialog(this) != true)
                    return;
                File.WriteAllText(dialog.FileName, normalized, new UTF8Encoding(false));
                ResultBox.Text = "Saved noise settings request only. This file is not a measured spectrum, accepted result or calibrated receiver specification.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Mixed-noise settings save refused: " + ex.Message;
            }
        }
    }
}
