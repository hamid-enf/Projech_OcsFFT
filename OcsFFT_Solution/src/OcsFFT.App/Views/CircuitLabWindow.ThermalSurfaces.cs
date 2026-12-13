using System;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnLoadThermalSurfaces(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load explicit added radiation / convection surface request",
                Filter = "Surface request text (*.txt)|*.txt|All files (*.*)|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                if (new System.IO.FileInfo(dialog.FileName).Length > 1024 * 1024)
                    throw new ArgumentException("Surface boundary request file exceeds 1 MiB.");
                var models = ThermalSurfaceText.Parse(System.IO.File.ReadAllText(dialog.FileName));
                string normalized = ThermalSurfaceText.Format(models);
                ThermalSurfaceBox.Text = normalized;
                ResultBox.Text = "Loaded " + models.Count + " explicit surface requests. Syntax only; configured owner membership is checked when mixed analysis runs. These are additional paths: do not double-count effective theta losses.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Surface request load refused: " + ex.Message;
            }
        }
        private void OnSaveThermalSurfaces(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            try
            {
                var models = ThermalSurfaceText.Parse(ThermalSurfaceBox.Text);
                string normalized = ThermalSurfaceText.Format(models);
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save explicit surface areas / emissivities / convection assumptions",
                    Filter = "Surface request text (*.txt)|*.txt",
                    DefaultExt = ".txt",
                    AddExtension = true,
                    FileName = "thermal-surface-boundaries.txt"
                };
                if (dialog.ShowDialog(this) != true)
                    return;
                System.IO.File.WriteAllText(dialog.FileName, normalized, new System.Text.UTF8Encoding(false));
                ResultBox.Text = "Saved request only; no measured area, emissivity, convection coefficient, owner membership or geometry-derived calibration is asserted.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Surface request save failed: " + ex.Message;
            }
        }
    }
}
