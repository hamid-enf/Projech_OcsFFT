using System;
using System.Globalization;
using System.Windows;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App.Dialogs
{
    public partial class SettingsDialog
    {
        private void InitializeElectricalGraphicsPreferences()
        {
            var settings=_config.CircuitLabAppearance??new CircuitLabAppearanceSettings();
            LabElectricalGraphicsCheck.IsChecked=settings.ElectricalVisualsEnabled;
            LabElectricalMotionCheck.IsChecked=settings.ElectricalMotionEnabled;
            LabElectricalCurrentCheck.IsChecked=settings.ElectricalCurrentVisible;
            LabElectricalVoltageCheck.IsChecked=settings.ElectricalVoltageVisible;
            LabElectricalVoltageBox.Text=settings.ElectricalVoltageReference.ToString("G9",CultureInfo.InvariantCulture);
            LabElectricalCurrentBox.Text=settings.ElectricalCurrentReference.ToString("G9",CultureInfo.InvariantCulture);
            LabElectricalSettingsHint.Text="Application-wide Circuit Laboratory preference, not a field saved into a circuit. Off removes overlay geometry; stationary mode retains signs without moving arrows. Neither changes solver step, source frequency or electrical loading.";
        }
        private bool ValidateElectricalGraphicsPreferences()
        {
            double voltage,current;
            bool voltageValid=double.TryParse(LabElectricalVoltageBox.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out voltage)
                &&double.IsFinite(voltage)&&voltage>=1e-9&&voltage<=1e9;
            bool currentValid=double.TryParse(LabElectricalCurrentBox.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out current)
                &&double.IsFinite(current)&&current>=1e-12&&current<=1e6;
            if(voltageValid&&currentValid) return true;
            LabGraphicsTab.IsSelected=true;
            MessageBox.Show(this,"Electrical visual references require finite decimal-point numbers: voltage 1e-9..1e9 V and current 1e-12..1e6 A. These are visual scale references, NOT component ratings or solver tolerances. No settings were applied.",
                "Electrical graphics settings",MessageBoxButton.OK,MessageBoxImage.Warning);
            if(!voltageValid)
            {
                LabElectricalVoltageBox.Focus();
                LabElectricalVoltageBox.SelectAll();
            }
            else
            {
                LabElectricalCurrentBox.Focus();
                LabElectricalCurrentBox.SelectAll();
            }
            return false;
        }
        private void ApplyElectricalGraphicsPreferences()
        {
            // Called only after all electrical fields validate, before any
            // notification reaches open lab windows. Cancel never calls this.
            var settings=_config.CircuitLabAppearance;
            if(settings==null)
            {
                settings=new CircuitLabAppearanceSettings();
                _config.CircuitLabAppearance=settings;
            }
            settings.ElectricalVisualsEnabled=LabElectricalGraphicsCheck.IsChecked==true;
            settings.ElectricalMotionEnabled=LabElectricalMotionCheck.IsChecked==true;
            settings.ElectricalCurrentVisible=LabElectricalCurrentCheck.IsChecked==true;
            settings.ElectricalVoltageVisible=LabElectricalVoltageCheck.IsChecked==true;
            settings.ElectricalVoltageReference=double.Parse(LabElectricalVoltageBox.Text,NumberStyles.Float,CultureInfo.InvariantCulture);
            settings.ElectricalCurrentReference=double.Parse(LabElectricalCurrentBox.Text,NumberStyles.Float,CultureInfo.InvariantCulture);
        }
    }
}
