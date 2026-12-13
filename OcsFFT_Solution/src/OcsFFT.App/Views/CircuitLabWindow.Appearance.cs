// =====================================================================
// ENF OcsFFT — App / Views / CircuitLabWindow.Appearance.cs
// ---------------------------------------------------------------------
// Persistent, non-electrical appearance controls for the virtual bench.
// This partial is intentionally isolated from circuit editing and solving.
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private AppConfig _appearanceConfig;
        private ConfigStore _appearanceStore;
        private bool _loadingWorkbenchAppearance;

        private void InitializeWorkbenchAppearance()
        {
            Enf.OcsFFT.App.App app = Application.Current as Enf.OcsFFT.App.App;
            _appearanceConfig = app == null || app.Config == null
                ? AppConfig.Defaults() : app.Config;
            _appearanceStore = app == null ? null : app.Store;

            if (_appearanceConfig.CircuitLabAppearance == null)
                _appearanceConfig.CircuitLabAppearance = new CircuitLabAppearanceSettings();

            CircuitLabAppearanceSettings settings = _appearanceConfig.CircuitLabAppearance;
            // Repair unknown/old ids to a valid built-in choice so the selector
            // never opens in an empty state after a hand-edited config.
            settings.SurfacePresetId = WorkbenchAppearanceCatalog.FindSurface(
                settings.SurfacePresetId).Id;
            settings.BackgroundPresetId = WorkbenchAppearanceCatalog.FindBackground(
                settings.BackgroundPresetId).Id;
            _loadingWorkbenchAppearance = true;
            try
            {
                WorkbenchSurfaceCombo.ItemsSource = WorkbenchAppearanceCatalog.Surfaces;
                WorkbenchSurfaceCombo.SelectedValuePath = "Id";
                WorkbenchSurfaceCombo.SelectedValue = settings.SurfacePresetId;

                WorkbenchBackgroundCombo.ItemsSource = WorkbenchAppearanceCatalog.Backgrounds;
                WorkbenchBackgroundCombo.SelectedValuePath = "Id";
                WorkbenchBackgroundCombo.SelectedValue = settings.BackgroundPresetId;

                DeskTopColorBox.Text = settings.CustomDeskTopHex ?? "";
                DeskEdgeColorBox.Text = settings.CustomDeskEdgeHex ?? "";
                DeskMatColorBox.Text = settings.CustomMatHex ?? "";
                DeskMatTrimColorBox.Text = settings.CustomMatTrimHex ?? "";
                BackdropTopColorBox.Text = settings.CustomBackgroundTopHex ?? "";
                BackdropBottomColorBox.Text = settings.CustomBackgroundBottomHex ?? "";
            }
            finally
            {
                _loadingWorkbenchAppearance = false;
            }

            InitializeStudioControls();
            ApplyWorkbenchAppearance();
        }

        private CircuitLabAppearanceSettings CurrentWorkbenchAppearanceSettings
        {
            get
            {
                if (_appearanceConfig == null)
                    _appearanceConfig = AppConfig.Defaults();
                if (_appearanceConfig.CircuitLabAppearance == null)
                    _appearanceConfig.CircuitLabAppearance = new CircuitLabAppearanceSettings();
                return _appearanceConfig.CircuitLabAppearance;
            }
        }

        private void OnToggleWorkbenchAppearance(object sender, RoutedEventArgs e)
        { LabLogOperation();
            bool open = WorkbenchAppearancePanel.Visibility != Visibility.Visible;
            if(open)
            {
                CancelSupplyAttachment(); CancelGeneratorAttachment(); CancelScopeAttachment();
                ScopePanel.Visibility=Visibility.Collapsed; SupplyEditorPanel.Visibility=Visibility.Collapsed; GeneratorEditorPanel.Visibility=Visibility.Collapsed;
            }
            WorkbenchAppearancePanel.Visibility = open
                ? Visibility.Visible : Visibility.Collapsed;
            WorkbenchAppearanceButton.Content = open ? "Close Studio" : "Studio";
            if(open) ShowWorkspaceDock("Studio / preferences",WorkbenchAppearancePanel);
            else OnHideWorkspaceDock(sender,e);
            WorkbenchAppearancePanel.BeginAnimation(UIElement.OpacityProperty,null);
            if(open&&CurrentWorkbenchAppearanceSettings.StudioMotion&&SystemParameters.ClientAreaAnimation)
                WorkbenchAppearancePanel.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(180)));
        }

        private void OnWorkbenchSurfaceSelectionChanged(object sender,
            SelectionChangedEventArgs e)
        {
            if (_loadingWorkbenchAppearance) return;
            WorkbenchSurfacePreset preset = WorkbenchSurfaceCombo.SelectedItem
                as WorkbenchSurfacePreset;
            if (preset == null) return;

            CircuitLabAppearanceSettings settings = CurrentWorkbenchAppearanceSettings;
            settings.SurfacePresetId = preset.Id;
            settings.UseCustomSurfacePalette = false;
            settings.CustomDeskTopHex = "";
            settings.CustomDeskEdgeHex = "";
            settings.CustomMatHex = "";
            settings.CustomMatTrimHex = "";
            DeskTopColorBox.Text = "";
            DeskEdgeColorBox.Text = "";
            DeskMatColorBox.Text = "";
            DeskMatTrimColorBox.Text = "";
            ApplyWorkbenchAppearance();
            PersistWorkbenchAppearance("Workbench finish changed.");
        }

        private void OnWorkbenchBackgroundSelectionChanged(object sender,
            SelectionChangedEventArgs e)
        {
            if (_loadingWorkbenchAppearance) return;
            WorkbenchBackgroundPreset preset = WorkbenchBackgroundCombo.SelectedItem
                as WorkbenchBackgroundPreset;
            if (preset == null) return;

            CircuitLabAppearanceSettings settings = CurrentWorkbenchAppearanceSettings;
            settings.BackgroundPresetId = preset.Id;
            settings.UseCustomBackground = false;
            settings.CustomBackgroundTopHex = "";
            settings.CustomBackgroundBottomHex = "";
            BackdropTopColorBox.Text = "";
            BackdropBottomColorBox.Text = "";
            ApplyWorkbenchAppearance();
            PersistWorkbenchAppearance("Viewport environment changed.");
        }

        private void OnApplyCustomDeskColors(object sender, RoutedEventArgs e)
        { LabLogOperation();
            Color ignored;
            string top;
            string edge;
            string mat;
            string trim;
            if (!TryReadOptionalColor(DeskTopColorBox, out top, out ignored)
                || !TryReadOptionalColor(DeskEdgeColorBox, out edge, out ignored)
                || !TryReadOptionalColor(DeskMatColorBox, out mat, out ignored)
                || !TryReadOptionalColor(DeskMatTrimColorBox, out trim, out ignored))
            {
                StatusLine.Text = "Invalid desk colour. Use #RRGGBB or #AARRGGBB.";
                return;
            }

            if (top.Length == 0 && edge.Length == 0
                && mat.Length == 0 && trim.Length == 0)
            {
                StatusLine.Text = "Enter at least one custom desk colour before applying.";
                return;
            }

            CircuitLabAppearanceSettings settings = CurrentWorkbenchAppearanceSettings;
            settings.CustomDeskTopHex = top;
            settings.CustomDeskEdgeHex = edge;
            settings.CustomMatHex = mat;
            settings.CustomMatTrimHex = trim;
            settings.UseCustomSurfacePalette = true;
            ApplyWorkbenchAppearance();
            PersistWorkbenchAppearance("Custom desk colours applied.");
        }

        private void OnResetCustomDeskColors(object sender, RoutedEventArgs e)
        { LabLogOperation();
            CircuitLabAppearanceSettings settings = CurrentWorkbenchAppearanceSettings;
            settings.CustomDeskTopHex = "";
            settings.CustomDeskEdgeHex = "";
            settings.CustomMatHex = "";
            settings.CustomMatTrimHex = "";
            settings.UseCustomSurfacePalette = false;

            DeskTopColorBox.Text = "";
            DeskEdgeColorBox.Text = "";
            DeskMatColorBox.Text = "";
            DeskMatTrimColorBox.Text = "";
            ApplyWorkbenchAppearance();
            PersistWorkbenchAppearance("Selected desk preset restored.");
        }

        private void OnApplyCustomWorkbenchBackground(object sender, RoutedEventArgs e)
        { LabLogOperation();
            string top;
            string bottom;
            Color ignored;
            if (!TryReadOptionalColor(BackdropTopColorBox, out top, out ignored)
                || !TryReadOptionalColor(BackdropBottomColorBox, out bottom, out ignored))
            {
                StatusLine.Text = "Invalid background colour. Use #RRGGBB or #AARRGGBB.";
                return;
            }
            if (top.Length == 0 && bottom.Length == 0)
            {
                StatusLine.Text = "Enter a top or bottom background colour before applying.";
                return;
            }

            CircuitLabAppearanceSettings settings = CurrentWorkbenchAppearanceSettings;
            settings.CustomBackgroundTopHex = top;
            settings.CustomBackgroundBottomHex = bottom;
            settings.UseCustomBackground = true;
            ApplyWorkbenchAppearance();
            PersistWorkbenchAppearance("Custom viewport background applied.");
        }

        private void OnResetCustomWorkbenchBackground(object sender, RoutedEventArgs e)
        { LabLogOperation();
            CircuitLabAppearanceSettings settings = CurrentWorkbenchAppearanceSettings;
            settings.CustomBackgroundTopHex = "";
            settings.CustomBackgroundBottomHex = "";
            settings.UseCustomBackground = false;

            BackdropTopColorBox.Text = "";
            BackdropBottomColorBox.Text = "";
            ApplyWorkbenchAppearance();
            PersistWorkbenchAppearance("Selected viewport environment restored.");
        }

        private void ApplyWorkbenchAppearance()
        {
            CircuitLabAppearanceSettings settings = CurrentWorkbenchAppearanceSettings;
            WorkbenchSurfacePreset surface = WorkbenchAppearanceCatalog.FindSurface(
                settings.SurfacePresetId);
            WorkbenchBackgroundPreset background = WorkbenchAppearanceCatalog.FindBackground(
                settings.BackgroundPresetId);

            Color? deskTop = null;
            Color? deskEdge = null;
            Color? mat = null;
            Color? matTrim = null;
            if (settings.UseCustomSurfacePalette)
            {
                deskTop = ParseStoredColor(settings.CustomDeskTopHex);
                deskEdge = ParseStoredColor(settings.CustomDeskEdgeHex);
                mat = ParseStoredColor(settings.CustomMatHex);
                matTrim = ParseStoredColor(settings.CustomMatTrimHex);
            }

            settings.RepairStudio();
            if (_scene != null)
            {
                _scene.ConfigureStudio(settings.StudioLightingId,settings.StudioExposure,settings.StudioAccent,settings.StudioDetails);
                _scene.ApplyWorkbenchSurface(surface.CreateAppearance(deskTop,deskEdge,mat,matTrim),surface.Id);
            }

            Color? backgroundTop = settings.UseCustomBackground
                ? ParseStoredColor(settings.CustomBackgroundTopHex) : null;
            Color? backgroundBottom = settings.UseCustomBackground
                ? ParseStoredColor(settings.CustomBackgroundBottomHex) : null;

            WorkbenchBackdrop.Background = background.CreateGradientBrush(
                backgroundTop, backgroundBottom);
            WorkbenchGridOverlay.Background = background.CreateGridBrush();
            ApplyStudioBackdrop(background);
        }

        private void PersistWorkbenchAppearance(string successMessage)
        {
            if (_appearanceStore != null && _appearanceConfig != null)
            {
                try
                {
                    _appearanceStore.Save(_appearanceConfig);
                    StatusLine.Text = successMessage;
                    return;
                }
                catch (Exception ex)
                {
                LabLogException(ex);
                    StatusLine.Text = successMessage
                        + " Applied for this session, but could not be saved: " + ex.Message;
                    return;
                }
            }

            StatusLine.Text = successMessage
                + " No application config store is available in this window instance.";
        }

        private static bool TryReadOptionalColor(TextBox box,
            out string normalized, out Color colour)
        {
            normalized = "";
            colour = Colors.Transparent;
            string value = box == null ? "" : (box.Text ?? "").Trim();
            if (value.Length == 0) return true;
            if (!TryParseWorkbenchColor(value, out colour)) return false;

            normalized = value.StartsWith("#", StringComparison.Ordinal)
                ? value.ToUpperInvariant() : value;
            return true;
        }

        private static Color? ParseStoredColor(string value)
        {
            Color colour;
            return TryParseWorkbenchColor(value, out colour)
                ? (Color?)colour : null;
        }

        private static bool TryParseWorkbenchColor(string value, out Color colour)
        {
            colour = Colors.Transparent;
            if (string.IsNullOrWhiteSpace(value)) return false;

            string hex = value.Trim();
            if (hex.Length != 7 && hex.Length != 9) return false;
            if (hex[0] != '#') return false;

            byte alpha = 255;
            byte red;
            byte green;
            byte blue;
            int offset = 1;

            if (hex.Length == 9)
            {
                if (!byte.TryParse(hex.Substring(offset, 2), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out alpha))
                    return false;
                offset += 2;
            }

            if (!byte.TryParse(hex.Substring(offset, 2), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out red)
                || !byte.TryParse(hex.Substring(offset + 2, 2), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out green)
                || !byte.TryParse(hex.Substring(offset + 4, 2), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out blue))
                return false;

            colour = Color.FromArgb(alpha, red, green, blue);
            return true;
        }
    }
}
