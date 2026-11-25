// =====================================================================
// ENF OcsFFT — App / Views / TerminalView.xaml.cs
// ---------------------------------------------------------------------------
// The receive pane. The TerminalBuffer (core) is the source of truth; this
// view renders increments into a RichTextBox with:
//
//   * paragraph-per-line, coloured runs per direction;
//   * a hard paragraph cap (older lines are trimmed from the widget, the
//     buffer keeps everything up to the byte budget);
//   * auto-scroll that pauses when the user scrolls up;
//   * full re-render from the buffer when the display mode or timestamps
//     toggle (bounded to the newest ~2 MB so a 50 MB session cannot hang
//     the UI on a toggle).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Microsoft.Win32;
// Type-name disambiguation (WPF has its own RenderOptions in System.Windows.Media):
using RenderOptions = Enf.OcsFFT.Core.RenderOptions;

namespace Enf.OcsFFT.App.Views
{
    public partial class TerminalView : UserControl
    {
        /// <summary>Hard cap on rendered paragraphs — the widget adapts, the capture never does.</summary>
        public const int MaxParagraphs = 4000;

        /// <summary>Full re-renders only touch the newest bytes below this cap.</summary>
        public const long RerenderByteBudget = 2L * 1024 * 1024;

        /// <summary>Raised whenever the user changes a terminal option in this view.</summary>
        public event Action OptionsChanged;

        private TerminalSettings _settings = new TerminalSettings();
        private TerminalRenderer _renderer;
        private readonly List<TerminalChunk> _pendingRender = new List<TerminalChunk>();
        private bool _renderQueued;
        private ScrollViewer _scrollViewer;
        private bool _suppressEvents;
        private TerminalBuffer _sourceBuffer;
        private Func<SerialService> _serviceAccessor;

        public TerminalView()
        {
            InitializeComponent();
            Output.Loaded += OnOutputLoaded;
            _renderer = CreateRenderer();
        }

        private void OnOutputLoaded(object sender, RoutedEventArgs e)
        {
            if (_scrollViewer == null)
            {
                _scrollViewer = FindScrollViewer(Output);
            }
        }

        private static ScrollViewer FindScrollViewer(DependencyObject root)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                var viewer = child as ScrollViewer;
                if (viewer != null) return viewer;
                viewer = FindScrollViewer(child);
                if (viewer != null) return viewer;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Public API (used by MainWindow)
        // ------------------------------------------------------------------
        public void Initialize(TerminalSettings settings)
        {
            _settings = settings ?? new TerminalSettings();
            ApplyOptions(_settings);
        }

        public void ApplyOptions(TerminalSettings settings, bool forceRerender = false)
        {
            bool changed = settings != null && (
                _settings.DisplayMode != settings.DisplayMode ||
                _settings.ShowTimestamp != settings.ShowTimestamp ||
                _settings.HexBytesPerLine != settings.HexBytesPerLine ||
                !string.Equals(_settings.Encoding, settings.Encoding, StringComparison.Ordinal));
            _settings = settings ?? _settings;

            _suppressEvents = true;
            ModeCombo.SelectedIndex = ModeIndexFor(_settings.DisplayMode);
            TimestampCheck.IsChecked = _settings.ShowTimestamp;
            AutoScrollCheck.IsChecked = _settings.AutoScroll;
            _suppressEvents = false;

            _renderer = CreateRenderer();
            if (changed || forceRerender)
            {
                FullRender();
            }
        }

        /// <summary>Push settings back into the config object (called on persist).</summary>
        public void WriteBack(TerminalSettings target)
        {
            if (target == null) return;
            target.DisplayMode = _settings.DisplayMode;
            target.ShowTimestamp = _settings.ShowTimestamp;
            target.AutoScroll = _settings.AutoScroll;
        }

        public void SetFont(string fontFamily, double fontSize)
        {
            string family = string.IsNullOrEmpty(fontFamily) ? "Consolas" : fontFamily;
            Output.FontFamily = new FontFamily(family);
            if (fontSize > 0) Output.FontSize = fontSize;
        }

        /// <summary>Register the capture buffer for full re-renders and exports.</summary>
        public void SetSourceBuffer(TerminalBuffer buffer)
        {
            _sourceBuffer = buffer;
        }

        /// <summary>Late-bound service accessor (avoids a ctor dependency cycle).</summary>
        public void SetServiceAccessor(Func<SerialService> accessor)
        {
            _serviceAccessor = accessor;
        }

        /// <summary>Append newly captured chunks (called once per frame tick).</summary>
        public void AppendChunks(IList<TerminalChunk> chunks)
        {
            if (chunks == null || chunks.Count == 0) return;
            lock (_pendingRender)
            {
                _pendingRender.AddRange(chunks);
            }
            if (!_renderQueued)
            {
                _renderQueued = true;
                // Classic overload (DispatcherPriority, Delegate) — available on
                // every WPF/.NET Framework version.
                Dispatcher.BeginInvoke(DispatcherPriority.Render, (Action)FlushPending);
            }
        }

        /// <summary>Local notice (info line) without touching the buffer.</summary>
        public void ShowNotice(string message)
        {
            var segments = new List<RenderSegment>
            {
                new RenderSegment(Direction.Info, message, false, true)
            };
            AppendParagraphs(segments);
        }

        /// <summary>Clear the display AND the capture (via the service).</summary>
        public void ClearTerminal(SerialService service)
        {
            if (service != null)
            {
                service.ClearTerminal();
            }
            Output.Document.Blocks.Clear();
            _renderer.Reset();
            UpdateBufferLabel(0);
        }

        public void UpdateBufferLabel(long bytes)
        {
            BufferLabel.Text = bytes <= 0 ? "" : Format.Bytes(bytes) + " captured";
        }

        // ------------------------------------------------------------------
        // Rendering
        // ------------------------------------------------------------------
        private TerminalRenderer CreateRenderer()
        {
            return new TerminalRenderer(new RenderOptions
            {
                DisplayMode = _settings.DisplayMode,
                ShowTimestamp = _settings.ShowTimestamp,
                Encoding = _settings.Encoding,
                HexBytesPerLine = _settings.HexBytesPerLine
            });
        }

        private void FlushPending()
        {
            _renderQueued = false;
            List<TerminalChunk> chunks;
            lock (_pendingRender)
            {
                if (_pendingRender.Count == 0) return;
                chunks = new List<TerminalChunk>(_pendingRender);
                _pendingRender.Clear();
            }

            bool wasAtBottom = IsAtBottom();
            var segments = new List<RenderSegment>(chunks.Count * 4);
            foreach (TerminalChunk chunk in chunks)
            {
                segments.AddRange(_renderer.RenderChunk(chunk));
            }
            AppendParagraphs(segments);
            TrimParagraphs();

            if (_settings.AutoScroll && wasAtBottom)
            {
                ScrollToEnd();
            }
        }

        private void FullRender()
        {
            long skipped = 0;
            List<TerminalChunk> chunks = _sourceBuffer != null
                ? _sourceBuffer.Tail(RerenderByteBudget, out skipped)
                : new List<TerminalChunk>();

            _renderer.Reset();
            Output.Document.Blocks.Clear();

            if (skipped > 0)
            {
                var notice = new List<RenderSegment>
                {
                    new RenderSegment(Direction.Info,
                        "… " + Format.Bytes(skipped) + " of older output is trimmed from this view (still captured and exported).",
                        false, true)
                };
                AppendParagraphs(notice);
            }

            AppendParagraphs(_renderer.RenderChunks(chunks));
            TrimParagraphs();
            ScrollToEnd();
        }

        private void AppendParagraphs(List<RenderSegment> segments)
        {
            if (segments == null || segments.Count == 0) return;

            FlowDocument document = Output.Document;
            Paragraph paragraph = document.Blocks.LastBlock as Paragraph;
            Brush timestampBrush = ResolveBrush("Brush.Timestamp");

            foreach (RenderSegment segment in segments)
            {
                // A closed (or missing) paragraph means: start a new line.
                if (paragraph == null ||
                    (paragraph.Tag is bool && (bool)paragraph.Tag))
                {
                    paragraph = new Paragraph { Margin = new Thickness(0) };
                    paragraph.Tag = false;
                    document.Blocks.Add(paragraph);
                }

                if (segment.IsTimestamp)
                {
                    var run = new Run(segment.Text)
                    {
                        Foreground = timestampBrush,
                        FontSize = Math.Max(8.0, Output.FontSize - 1)
                    };
                    paragraph.Inlines.Add(run);
                }
                else if (segment.Text.Length > 0)
                {
                    var run = new Run(segment.Text)
                    {
                        Foreground = ResolveBrush(BrushKeyFor(segment.Direction))
                    };
                    paragraph.Inlines.Add(run);
                }

                if (segment.EndLine)
                {
                    paragraph.Tag = true; // closed: next segment starts a new paragraph
                    paragraph = null;
                }
            }
        }

        private void TrimParagraphs()
        {
            BlockCollection blocks = Output.Document.Blocks;
            while (blocks.Count > MaxParagraphs)
            {
                Block first = blocks.FirstBlock;
                if (first == null) break;
                blocks.Remove(first);
            }
        }

        private Brush ResolveBrush(string key)
        {
            Brush brush = TryFindResource(key) as Brush;
            if (brush == null) brush = Brushes.Gray;
            return brush;
        }

        /// <summary>
        /// Theme resource key for a direction's colour. Resource keys are
        /// case-sensitive and Direction.Label() returns uppercase ("RX"),
        /// so the mapping must be explicit.
        /// </summary>
        private static string BrushKeyFor(Direction direction)
        {
            switch (direction)
            {
                case Direction.Tx: return "Brush.Tx";
                case Direction.Info: return "Brush.Info";
                case Direction.Error: return "Brush.Error";
                case Direction.Wire: return "Brush.Wire";   // R281: the scope's UDP link, its own unit
                default: return "Brush.Rx";
            }
        }

        private bool IsAtBottom()
        {
            if (_scrollViewer == null) return true;
            return _scrollViewer.VerticalOffset >= _scrollViewer.ScrollableHeight - 16;
        }

        private void ScrollToEnd()
        {
            if (_scrollViewer != null)
            {
                _scrollViewer.ScrollToEnd();
            }
            else
            {
                Output.ScrollToEnd();
            }
        }

        private static int ModeIndexFor(DisplayMode mode)
        {
            switch (mode)
            {
                case DisplayMode.Hex: return 1;
                case DisplayMode.Both: return 2;
                default: return 0;
            }
        }

        private static DisplayMode ModeForIndex(int index)
        {
            switch (index)
            {
                case 1: return DisplayMode.Hex;
                case 2: return DisplayMode.Both;
                default: return DisplayMode.Ascii;
            }
        }

        // ------------------------------------------------------------------
        // Toolbar handlers
        // ------------------------------------------------------------------
        private void OnModeComboChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEvents) return;
            _settings.DisplayMode = ModeForIndex(ModeCombo.SelectedIndex);
            _renderer = CreateRenderer();
            FullRender();
            FireOptionsChanged();
        }

        private void OnTimestampChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            _settings.ShowTimestamp = TimestampCheck.IsChecked == true;
            _renderer = CreateRenderer();
            FullRender();
            FireOptionsChanged();
        }

        private void OnAutoScrollChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            _settings.AutoScroll = AutoScrollCheck.IsChecked == true;
            if (_settings.AutoScroll) ScrollToEnd();
            FireOptionsChanged();
        }

        private void FireOptionsChanged()
        {
            Action handler = OptionsChanged;
            if (handler != null) handler();
        }

        // ------------------------------------------------------------------
        // Clipboard
        // ------------------------------------------------------------------
        private void OnCopy(object sender, RoutedEventArgs e)
        {
            if (!Output.Selection.IsEmpty)
            {
                Output.Copy();
            }
            else
            {
                CopyAllText();
            }
        }

        private void OnCopyAll(object sender, RoutedEventArgs e)
        {
            CopyAllText();
        }

        private void CopyAllText()
        {
            try
            {
                string text = new TextRange(Output.Document.ContentStart, Output.Document.ContentEnd).Text;
                Clipboard.SetText(text);
            }
            catch (Exception)
            {
                // Clipboard can be locked by another process.
            }
        }

        private void OnSelectAll(object sender, RoutedEventArgs e)
        {
            Output.SelectAll();
        }

        private void OnClear(object sender, RoutedEventArgs e)
        {
            ClearTerminal(_serviceAccessor != null ? _serviceAccessor() : null);
        }

        private void OnContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            // Placeholder: allows per-open adjustments later.
        }

        // ------------------------------------------------------------------
        // Saving — rendered from the buffer (the source of truth), not the widget
        // ------------------------------------------------------------------
        public void SaveSessionText(Window owner)
        {
            if (!ConfirmBuffer(owner)) return;
            var dialog = new SaveFileDialog
            {
                Title = "Save session as text",
                Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
                FileName = "session-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt"
            };
            if (dialog.ShowDialog(owner) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, RenderAllText(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                ShowSaveError(owner, ex);
            }
        }

        public void SaveSessionCsv(Window owner)
        {
            if (!ConfirmBuffer(owner)) return;
            var dialog = new SaveFileDialog
            {
                Title = "Save session as CSV",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                FileName = "session-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv"
            };
            if (dialog.ShowDialog(owner) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, RenderAllCsv(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                ShowSaveError(owner, ex);
            }
        }

        public void SaveSessionBinary(Window owner)
        {
            if (_sourceBuffer == null) return;
            var dialog = new SaveFileDialog
            {
                Title = "Save session as raw binary",
                Filter = "Binary files (*.bin)|*.bin|All files (*.*)|*.*",
                FileName = "session-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bin"
            };
            if (dialog.ShowDialog(owner) != true) return;
            try
            {
                File.WriteAllBytes(dialog.FileName, _sourceBuffer.ToRawBytes());
            }
            catch (Exception ex)
            {
                ShowSaveError(owner, ex);
            }
        }

        private bool ConfirmBuffer(Window owner)
        {
            if (_sourceBuffer != null && _sourceBuffer.ChunkCount == 0)
            {
                MessageBox.Show(owner, "The session is empty — nothing to save.", "Save",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }
            return true;
        }

        private static void ShowSaveError(Window owner, Exception ex)
        {
            MessageBox.Show(owner, "Saving failed: " + ex.Message, "Save",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private string RenderAllText()
        {
            if (_sourceBuffer == null) return "";
            var renderer = new TerminalRenderer(new RenderOptions
            {
                DisplayMode = _settings.DisplayMode,
                ShowTimestamp = _settings.ShowTimestamp,
                Encoding = _settings.Encoding,
                HexBytesPerLine = _settings.HexBytesPerLine
            });
            return TerminalRenderer.ToPlainText(renderer.RenderChunks(_sourceBuffer.Snapshot()));
        }

        private string RenderAllCsv()
        {
            if (_sourceBuffer == null) return "";
            var sb = new StringBuilder();
            sb.AppendLine("timestamp,direction,text,hex");

            foreach (TerminalChunk chunk in _sourceBuffer.Snapshot())
            {
                string stamp = chunk.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff",
                    CultureInfo.InvariantCulture);
                string direction = chunk.Direction.Label();
                string text;
                string hex;
                if (chunk.Data != null)
                {
                    text = CsvEscape(Codec.ToPrintableAscii(chunk.Data));
                    hex = Codec.FormatHex(chunk.Data);
                }
                else
                {
                    text = CsvEscape(chunk.Text ?? "");
                    hex = "";
                }
                sb.Append(stamp).Append(',').Append(direction).Append(',')
                  .Append(text).Append(',').Append(hex).Append('\n');
            }
            return sb.ToString();
        }

        private static string CsvEscape(string value)
        {
            if (value == null) return "";
            bool needQuotes = value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0;
            if (!needQuotes) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private void OnSaveMenu(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.ContextMenu != null)
            {
                button.ContextMenu.PlacementTarget = button;
                button.ContextMenu.IsOpen = true;
            }
        }

        private void OnSaveTxt(object sender, RoutedEventArgs e) { SaveSessionText(Window.GetWindow(this)); }
        private void OnSaveCsv(object sender, RoutedEventArgs e) { SaveSessionCsv(Window.GetWindow(this)); }
        private void OnSaveBin(object sender, RoutedEventArgs e) { SaveSessionBinary(Window.GetWindow(this)); }
    }
}
