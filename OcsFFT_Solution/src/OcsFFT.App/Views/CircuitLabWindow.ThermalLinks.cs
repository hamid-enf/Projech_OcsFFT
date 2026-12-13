using System;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnLoadThermalLinks(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load explicit thermal conductance request (no geometry inference)",
                Filter = "Thermal link text (*.txt)|*.txt|All files (*.*)|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                if (new System.IO.FileInfo(dialog.FileName).Length > 1024 * 1024)
                    throw new ArgumentException("Thermal-link request file exceeds 1 MiB byte limit.");
                string text = System.IO.File.ReadAllText(dialog.FileName);
                var links = ThermalLinkText.Parse(text);
                string normalized = ThermalLinkText.Format(links);
                MixedThermalLinksBox.Text = normalized;
                ResultBox.Text = "Loaded " + links.Count + " explicit thermal links. Request syntax only: owner membership is validated against configured thermal nodes when mixed analysis runs. No circuit or scene changed.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Thermal-link request load refused: " + ex.Message;
            }
        }
        private void OnSaveThermalLinks(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            try
            {
                var links = ThermalLinkText.Parse(MixedThermalLinksBox.Text);
                string normalized = ThermalLinkText.Format(links);
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save explicit thermal conductance request / assumptions",
                    Filter = "Thermal link text (*.txt)|*.txt",
                    DefaultExt = ".txt",
                    AddExtension = true,
                    FileName = "thermal-conductance-links.txt"
                };
                if (dialog.ShowDialog(this) != true)
                    return;
                System.IO.File.WriteAllText(dialog.FileName, normalized, new System.Text.UTF8Encoding(false));
                ResultBox.Text = "Saved explicit request only; this file does not establish measured conductance, owner membership, calibration or scene contact.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Thermal-link request save refused: " + ex.Message;
            }
        }
    }
}
