// =====================================================================
// ENF OcsFFT — App / Dialogs / CommandEditorDialog.xaml.cs
// ---------------------------------------------------------------------------
// Create/edit a command button. Ported from
// serial_console/ui/dialogs/command_editor.py.
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core;
// Type-name disambiguation (WPF has its own ValidationError in System.Windows.Controls):
using ValidationError = Enf.OcsFFT.Core.ValidationError;

namespace Enf.OcsFFT.App.Dialogs
{
    public partial class CommandEditorDialog : Window
    {
        private static readonly string[] ColorChoices = new[]
        {
            "", "#FF3F8CFF", "#FF5FBF87", "#FFF0B458", "#FFE06C6C",
            "#FF9B7BD8", "#FF4EC9D4", "#FF8A90A0", "#FFD2695B"
        };

        private readonly CommandButton _button;
        private bool _suppress;

        /// <summary>True when OK was pressed and the model was updated.</summary>
        public bool Accepted { get; private set; }

        public CommandEditorDialog(CommandButton button)
        {
            InitializeComponent();
            _button = button;

            _suppress = true;
            NameBox.Text = button.Name ?? "";
            CommandBox.Text = button.Command ?? "";
            DescriptionBox.Text = button.Description ?? "";
            HexCheck.IsChecked = button.HexMode;
            EnabledCheck.IsChecked = button.Enabled;
            AutoSendCheck.IsChecked = button.AutoSend.Enabled;
            IntervalBox.Text = button.AutoSend.IntervalMs.ToString(CultureInfo.InvariantCulture);

            EndingCombo.Items.Add("Inherit (global)");
            EndingCombo.Items.Add(LineEnding.None.Label());
            EndingCombo.Items.Add(LineEnding.Lf.Label());
            EndingCombo.Items.Add(LineEnding.Cr.Label());
            EndingCombo.Items.Add(LineEnding.CrLf.Label());
            EndingCombo.SelectedIndex = IndexForEnding(button.LineEndingOverride);

            foreach (string color in ColorChoices)
            {
                ColorCombo.Items.Add(string.IsNullOrEmpty(color) ? "None" : color);
            }
            ColorCombo.SelectedIndex = Array.IndexOf(ColorChoices, button.Color ?? "");
            if (ColorCombo.SelectedIndex < 0) ColorCombo.SelectedIndex = 0;
            _suppress = false;
        }

        private static int IndexForEnding(LineEnding? ending)
        {
            if (!ending.HasValue) return 0;
            switch (ending.Value)
            {
                case LineEnding.Lf: return 2;
                case LineEnding.Cr: return 3;
                case LineEnding.CrLf: return 4;
                default: return 1;
            }
        }

        private static LineEnding? EndingForIndex(int index)
        {
            switch (index)
            {
                case 1: return LineEnding.None;
                case 2: return LineEnding.Lf;
                case 3: return LineEnding.Cr;
                case 4: return LineEnding.CrLf;
                default: return null;
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            if (_suppress) return;

            // Validate into a scratch copy so a failure leaves the model intact.
            var scratch = new CommandButton
            {
                Name = NameBox.Text.Trim(),
                Command = CommandBox.Text,
                LineEndingOverride = EndingForIndex(EndingCombo.SelectedIndex),
                HexMode = HexCheck.IsChecked == true,
                Enabled = EnabledCheck.IsChecked == true,
                Description = DescriptionBox.Text,
                Color = ColorCombo.SelectedIndex > 0 ? ColorChoices[ColorCombo.SelectedIndex] : null,
                AutoSend = new AutoSendSpec
                {
                    Enabled = AutoSendCheck.IsChecked == true,
                    IntervalMs = ParseInterval()
                }
            };

            try
            {
                scratch.Validate();
            }
            catch (ValidationError ex)
            {
                ErrorText.Text = ex.Message;
                return;
            }

            _button.Name = scratch.Name;
            _button.Command = scratch.Command;
            _button.LineEndingOverride = scratch.LineEndingOverride;
            _button.HexMode = scratch.HexMode;
            _button.Enabled = scratch.Enabled;
            _button.Description = scratch.Description;
            _button.Color = scratch.Color;
            _button.AutoSend = scratch.AutoSend;

            Accepted = true;
            DialogResult = true;
            Close();
        }

        private int ParseInterval()
        {
            int ms;
            if (!int.TryParse((IntervalBox.Text ?? "").Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out ms))
            {
                ms = 1000;
            }
            return ms;
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
