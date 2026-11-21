// =====================================================================
// ENF OcsFFT — App / Views / CommandPanel.xaml.cs
// ---------------------------------------------------------------------------
// The headline feature: a grid of saved command buttons. Ported from
// serial_console/ui/widgets/command_panel.py + command_button.py.
//
//   * one click sends (text or HEX, own or inherited line ending);
//   * Ctrl+Click or right-click → edit / duplicate / delete / move;
//   * any button can auto-repeat on a timer (min 20 ms);
//   * the free edition caps the button count and concurrent auto-repeats —
//     the gates live here, the policy lives in OcsFFT.Licensing.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Licensing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CommandPanel : UserControl
    {
        /// <summary>The user asked to transmit this button's payload.</summary>
        public event Action<CommandButton> CommandSendRequested;

        /// <summary>Edit an existing button.</summary>
        public event Action<CommandButton> CommandEditRequested;

        /// <summary>Add a new button.</summary>
        public event Action CommandAddRequested;

        /// <summary>Delete a button (owner confirms).</summary>
        public event Action<CommandButton> CommandDeleteRequested;

        /// <summary>Move a button up (-1) or down (+1).</summary>
        public event Action<CommandButton, int> CommandMoved;

        /// <summary>A licensing gate blocked something — show why.</summary>
        public event Action<string> LicensingNotice;

        private Profile _profile;
        private AppConfig _config;
        private bool _editMode;
        private bool _suppressColumnsEvent;

        private readonly Dictionary<string, DispatcherTimer> _autoTimers =
            new Dictionary<string, DispatcherTimer>();

        public CommandPanel()
        {
            InitializeComponent();
            for (int i = 1; i <= 8; i++)
            {
                ColumnsCombo.Items.Add(i.ToString());
            }
            _suppressColumnsEvent = true;
            ColumnsCombo.SelectedIndex = 1; // 2 columns
            _suppressColumnsEvent = false;
        }

        // ------------------------------------------------------------------
        // Public API
        // ------------------------------------------------------------------
        public void Initialize(AppConfig config)
        {
            _config = config;
            ApplySettings(config);
        }

        public void ApplySettings(AppConfig config)
        {
            _config = config;
            if (config == null) return;
            _suppressColumnsEvent = true;
            int columns = config.Appearance.CommandButtonColumns - 1;
            if (columns >= 0 && columns < ColumnsCombo.Items.Count)
            {
                ColumnsCombo.SelectedIndex = columns;
            }
            _suppressColumnsEvent = false;
            ButtonGrid.Columns = config.Appearance.CommandButtonColumns;
        }

        public void SetProfile(Profile profile)
        {
            _profile = profile;
            StopAllAutoSend();
            RefreshButtons();
        }

        public int ButtonCount
        {
            get { return _profile == null ? 0 : _profile.Buttons.Count; }
        }

        public void RefreshButtons()
        {
            ButtonGrid.Children.Clear();

            if (_profile == null) return;

            foreach (CommandButton button in _profile.Buttons)
            {
                ButtonGrid.Children.Add(CreateButtonControl(button));
            }
            PruneAutoTimers();
        }

        public void AddButton(CommandButton button)
        {
            if (_profile == null || button == null) return;
            _profile.Buttons.Add(button);
            RefreshButtons();
        }

        public void RemoveButton(CommandButton button)
        {
            if (_profile == null || button == null) return;
            StopAutoSend(button);
            int index = _profile.IndexOf(button.Id);
            if (index >= 0)
            {
                _profile.Buttons.RemoveAt(index);
            }
            RefreshButtons();
        }

        public void MoveButton(CommandButton button, int delta)
        {
            if (_profile == null || button == null) return;
            int index = _profile.IndexOf(button.Id);
            int target = index + delta;
            if (index < 0 || target < 0 || target >= _profile.Buttons.Count) return;
            var list = _profile.Buttons;
            CommandButton moved = list[index];
            list.RemoveAt(index);
            list.Insert(target, moved);
            RefreshButtons();
        }

        public void StopAllAutoSend()
        {
            foreach (KeyValuePair<string, DispatcherTimer> pair in _autoTimers)
            {
                pair.Value.Stop();
            }
            _autoTimers.Clear();
            RefreshButtonStates();
        }

        // ------------------------------------------------------------------
        // Button control factory
        // ------------------------------------------------------------------
        private Button CreateButtonControl(CommandButton model)
        {
            var button = new Button
            {
                Tag = model,
                Margin = new Thickness(2),
                Padding = new Thickness(6, 6, 6, 6),
                MinHeight = 46,
                Content = BuildButtonContent(model)
            };

            if (!string.IsNullOrEmpty(model.Color))
            {
                var brush = TryParseBrush(model.Color);
                if (brush != null)
                {
                    button.Background = brush;
                    button.Foreground = ReadableOn(brush);
                }
            }

            button.ToolTip = BuildToolTip(model);
            AttachContextMenu(button, model);
            button.Click += OnButtonClick;
            UpdateButtonVisualState(button, model);
            return button;
        }

        private static object BuildButtonContent(CommandButton model)
        {
            var stack = new StackPanel();
            var name = new TextBlock
            {
                Text = model.Name,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            stack.Children.Add(name);

            string command = model.Command ?? "";
            if (command.Length > 0)
            {
                var preview = new TextBlock
                {
                    Text = (model.HexMode ? "HEX " : "") + (command.Length > 34 ? command.Substring(0, 34) + "…" : command),
                    FontSize = 10,
                    Opacity = 0.75,
                    FontFamily = new FontFamily("Consolas"),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                stack.Children.Add(preview);
            }
            return stack;
        }

        private static string BuildToolTip(CommandButton model)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(model.Name);
            if (model.HexMode) sb.Append("  [HEX]");
            if (!model.Enabled) sb.Append("  [disabled]");
            if (model.AutoSend.Enabled) sb.Append("  [auto ").Append(model.AutoSend.IntervalMs).Append(" ms]");
            sb.Append('\n').Append(model.Command ?? "");
            if (!string.IsNullOrEmpty(model.Description))
            {
                sb.Append('\n').Append(model.Description);
            }
            return sb.ToString();
        }

        private void AttachContextMenu(Button control, CommandButton model)
        {
            var menu = new ContextMenu();

            var sendItem = new MenuItem { Header = "Send now", Tag = model };
            sendItem.Click += (s, e) => FireSend(model);
            menu.Items.Add(sendItem);

            var editItem = new MenuItem { Header = "Edit…", Tag = model, InputGestureText = "Ctrl+Click" };
            editItem.Click += (s, e) => FireEdit(model);
            menu.Items.Add(editItem);

            var duplicateItem = new MenuItem { Header = "Duplicate", Tag = model };
            duplicateItem.Click += (s, e) =>
            {
                var copy = model.Duplicate(string.Empty);
                copy.Name = model.Name + " copy";
                int index = _profile.IndexOf(model.Id);
                if (index >= 0) _profile.Buttons.Insert(index + 1, copy);
                else _profile.Buttons.Add(copy);
                RefreshButtons();
            };
            menu.Items.Add(duplicateItem);

            var deleteItem = new MenuItem { Header = "Delete", Tag = model };
            deleteItem.Click += (s, e) => FireDelete(model);
            menu.Items.Add(deleteItem);

            menu.Items.Add(new Separator());

            var upItem = new MenuItem { Header = "Move up", Tag = model };
            upItem.Click += (s, e) => FireMove(model, -1);
            menu.Items.Add(upItem);

            var downItem = new MenuItem { Header = "Move down", Tag = model };
            downItem.Click += (s, e) => FireMove(model, +1);
            menu.Items.Add(downItem);

            menu.Items.Add(new Separator());

            var autoItem = new MenuItem
            {
                Header = "Auto-repeat (" + model.AutoSend.IntervalMs + " ms)",
                IsCheckable = true,
                IsChecked = model.AutoSend.Enabled,
                Tag = model
            };
            autoItem.Click += (s, e) => ToggleAutoRepeat(model);
            menu.Items.Add(autoItem);

            control.ContextMenu = menu;
        }

        private void UpdateButtonVisualState(Button control, CommandButton model)
        {
            bool repeating = IsRepeating(model);
            Border border = control.Template?.FindName("Bd", control) as Border;
            if (border != null)
            {
                border.BorderBrush = repeating
                    ? (Brush)FindResource("Brush.Warning")
                    : (Brush)FindResource("Brush.BorderStrong");
                border.BorderThickness = new Thickness(repeating ? 2 : 1);
            }
            control.Opacity = model.Enabled ? 1.0 : 0.45;
            control.IsEnabled = true; // stays clickable → right-click menu works when disabled
        }

        private void RefreshButtonStates()
        {
            foreach (UIElement child in ButtonGrid.Children)
            {
                var button = child as Button;
                if (button == null) continue;
                var model = button.Tag as CommandButton;
                if (model != null) UpdateButtonVisualState(button, model);
            }
        }

        // ------------------------------------------------------------------
        // Events
        // ------------------------------------------------------------------
        private void OnButtonClick(object sender, RoutedEventArgs e)
        {
            var control = (Button)sender;
            var model = control.Tag as CommandButton;
            if (model == null) return;

            if (_editMode || (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                FireEdit(model);
                return;
            }
            FireSend(model);
        }

        private void OnAddClick(object sender, RoutedEventArgs e)
        {
            if (!CanAddButtons())
            {
                return;
            }
            Action handler = CommandAddRequested;
            if (handler != null) handler();
        }

        private bool CanAddButtons()
        {
            int count = ButtonCount;
            if (LicenseManager.IsFeatureEnabled(FeatureId.SerialUnlimitedButtons) ||
                count < FreeLimits.CommandButtons)
            {
                return true;
            }
            LicensingNotice("This edition holds up to " + FreeLimits.CommandButtons +
                " command buttons. ENF Instrument Studio PRO removes the limit (development builds are unlocked — " +
                "see Tools → Settings → Licensing).");
            return false;
        }

        private void OnEditToggleClick(object sender, RoutedEventArgs e)
        {
            _editMode = !_editMode;
            EditToggle.Content = _editMode ? "Done" : "Edit";
            FooterHint.Text = _editMode
                ? "Edit mode is ON — click any button to edit it."
                : "Click = send · Ctrl+Click = edit · right-click = menu";
        }

        private void OnStopAllClick(object sender, RoutedEventArgs e)
        {
            StopAllAutoSend();
        }

        private void OnColumnsChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressColumnsEvent) return;
            int columns = ColumnsCombo.SelectedIndex + 1;
            ButtonGrid.Columns = columns;
            if (_config != null)
            {
                _config.Appearance.CommandButtonColumns = columns;
            }
        }

        // ------------------------------------------------------------------
        // Auto-repeat
        // ------------------------------------------------------------------
        private bool IsRepeating(CommandButton model)
        {
            return model != null && _autoTimers.ContainsKey(model.Id);
        }

        private void ToggleAutoRepeat(CommandButton model)
        {
            if (IsRepeating(model))
            {
                StopAutoSend(model);
                return;
            }

            int running = _autoTimers.Count;
            if (!LicenseManager.IsFeatureEnabled(FeatureId.SerialAutoRepeat) &&
                running >= FreeLimits.ConcurrentAutoRepeat)
            {
                LicensingNotice("This edition runs one auto-repeat at a time. ENF Instrument Studio PRO runs any number " +
                    "of concurrent auto-repeats (development builds are unlocked).");
                return;
            }

            var timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(Math.Max(AutoSendLimits.MinIntervalMs, model.AutoSend.IntervalMs))
            };
            timer.Tick += (s, e) => FireSend(model);
            _autoTimers[model.Id] = timer;
            timer.Start();
            RefreshButtonStates();
        }

        private void StopAutoSend(CommandButton model)
        {
            DispatcherTimer timer;
            if (model != null && _autoTimers.TryGetValue(model.Id, out timer))
            {
                timer.Stop();
                _autoTimers.Remove(model.Id);
            }
            RefreshButtonStates();
        }

        private void PruneAutoTimers()
        {
            if (_profile == null) return;
            var stale = new List<string>();
            foreach (KeyValuePair<string, DispatcherTimer> pair in _autoTimers)
            {
                if (_profile.Find(pair.Key) == null) stale.Add(pair.Key);
            }
            foreach (string id in stale)
            {
                _autoTimers[id].Stop();
                _autoTimers.Remove(id);
            }
        }

        // ------------------------------------------------------------------
        // Fire helpers
        // ------------------------------------------------------------------
        private void FireSend(CommandButton model)
        {
            if (!model.Enabled)
            {
                ShowNotice("Button \"" + model.Name + "\" is disabled.");
                return;
            }
            if (model.IsBlank()) return;
            Action<CommandButton> handler = CommandSendRequested;
            if (handler != null) handler(model);
            FlashButton(model);
        }

        private void FireEdit(CommandButton model)
        {
            Action<CommandButton> handler = CommandEditRequested;
            if (handler != null) handler(model);
        }

        private void FireDelete(CommandButton model)
        {
            Action<CommandButton> handler = CommandDeleteRequested;
            if (handler != null) handler(model);
        }

        private void FireMove(CommandButton model, int delta)
        {
            Action<CommandButton, int> handler = CommandMoved;
            if (handler != null) handler(model, delta);
        }

        private void FlashButton(CommandButton model)
        {
            if (_config == null || !_config.Commands.FlashOnSend) return;

            foreach (UIElement child in ButtonGrid.Children)
            {
                var control = child as Button;
                if (control == null) continue;
                var candidate = control.Tag as CommandButton;
                if (candidate == null || candidate.Id != model.Id) continue;

                Brush original = control.Background;
                control.Background = (Brush)FindResource("Brush.Accent");
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
                timer.Tick += (s, e) =>
                {
                    timer.Stop();
                    control.Background = original;
                    // Rebuild content in case the model was edited meanwhile.
                    control.Content = BuildButtonContent(model);
                };
                timer.Start();
                break;
            }
        }

        private void ShowNotice(string message)
        {
            Action<string> handler = LicensingNotice;
            if (handler != null) handler(message);
        }

        // ------------------------------------------------------------------
        // Colour helpers
        // ------------------------------------------------------------------
        private static Brush TryParseBrush(string hex)
        {
            try
            {
                if (string.IsNullOrEmpty(hex)) return null;
                var converter = new BrushConverter();
                return converter.ConvertFromString(hex) as Brush;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Brush ReadableOn(Brush brush)
        {
            var solid = brush as SolidColorBrush;
            if (solid == null) return Brushes.White;
            var color = solid.Color;
            // Perceived luminance (standard weights).
            double luminance = 0.299 * color.R + 0.587 * color.G + 0.114 * color.B;
            return luminance > 150 ? Brushes.Black : Brushes.White;
        }
    }
}
