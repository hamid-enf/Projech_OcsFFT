using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>
    /// Inspects already-realized text visuals on the owning UI thread. It never
    /// expands templates, scrolls containers, opens popups or changes selection.
    /// </summary>
    internal sealed class LibraryVisualReadability
    {
        private const int MaximumNodes = 4000;
        private const int MaximumTextLength = 180;
        public IReadOnlyList<LibraryVisualTextRow> Rows { get; }
        public int VisitedNodes { get; }
        public bool Truncated { get; }
        public string RootTitle { get; }

        private LibraryVisualReadability(List<LibraryVisualTextRow> rows, int visited, bool truncated, string title)
        {
            Rows = rows.AsReadOnly();
            VisitedNodes = visited;
            Truncated = truncated;
            RootTitle = title;
        }

        public static LibraryVisualReadability Capture(Window root)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            root.Dispatcher.VerifyAccess();
            var rows = new List<LibraryVisualTextRow>();
            var pending = new Stack<DependencyObject>();
            pending.Push(root);
            int visited = 0;
            while (pending.Count > 0 && visited < MaximumNodes)
            {
                DependencyObject current = pending.Pop();
                visited++;
                if (current is UIElement ui && (!ui.IsVisible || ui.Visibility != Visibility.Visible)) continue;
                string text = Text(current);
                if (!string.IsNullOrWhiteSpace(text)) rows.Add(Inspect(root, current, text));
                if (current is not Visual && current is not System.Windows.Media.Media3D.Visual3D) continue;
                int children = VisualTreeHelper.GetChildrenCount(current);
                for (int i = children - 1; i >= 0; i--) pending.Push(VisualTreeHelper.GetChild(current, i));
            }
            return new LibraryVisualReadability(rows, visited, pending.Count != 0, root.Title);
        }

        private static LibraryVisualTextRow Inspect(Window root, DependencyObject element, string text)
        {
            string name = element is FrameworkElement framework ? framework.Name : "";
            string path = element.GetType().Name + (string.IsNullOrWhiteSpace(name) ? "" : "#" + name);
            string display = text.Length <= MaximumTextLength ? text : text.Substring(0, MaximumTextLength) + " …";
            double fontSize = (double)element.GetValue(TextElement.FontSizeProperty);
            FontWeight weight = (FontWeight)element.GetValue(TextElement.FontWeightProperty);
            bool large = fontSize >= 24 || (fontSize >= 56.0 / 3.0 && weight.ToOpenTypeWeight() >= 700);
            double threshold = large ? 3 : 4.5;
            var chain = Ancestors(root, element);
            if (chain.Count == 0)
                return Unmeasured(path, display, fontSize, threshold, "Visual is outside the requested root.");
            foreach (DependencyObject ancestor in chain)
            {
                if (ancestor is UIElement item && (item.Opacity != 1 || item.OpacityMask != null || item.Effect != null))
                    return Unmeasured(path, display, fontSize, threshold, "Group opacity, mask or effect needs rendered review.");
            }
            if (!Solid(root.Background, out LibraryColor backdrop, out string error) || backdrop.A != 255)
                return Unmeasured(path, display, fontSize, threshold, "Root backdrop is not an explicit opaque solid brush: " + error);
            LibraryColor surface = backdrop;
            foreach (DependencyObject ancestor in chain)
            {
                if (ReferenceEquals(ancestor, root)) continue;
                Brush background = Background(ancestor);
                if (background == null) continue;
                if (!Solid(background, out LibraryColor layer, out error))
                    return Unmeasured(path, display, fontSize, threshold, "Unmeasured ancestor background: " + error);
                surface = layer.Over(surface);
            }
            Brush foreground = element.GetValue(TextElement.ForegroundProperty) as Brush;
            if (!Solid(foreground, out LibraryColor ink, out error))
                return Unmeasured(path, display, fontSize, threshold, "Unmeasured text foreground: " + error);
            var result = new LibraryContrastResult(path, "effective foreground", "ancestor-composited background", ink, surface, backdrop);
            return new LibraryVisualTextRow(path, display, fontSize, large ? "Large text threshold" : "Normal text threshold",
                threshold, result.Ratio, result.CompositedForeground.Hex, result.CompositedBackground.Hex,
                result.Ratio >= threshold ? "Threshold met" : "Below threshold", "Realized visual solid-brush arithmetic only.");
        }

        private static List<DependencyObject> Ancestors(Window root, DependencyObject element)
        {
            var chain = new List<DependencyObject>();
            DependencyObject current = element;
            while (current != null && chain.Count < 128)
            {
                chain.Add(current);
                if (ReferenceEquals(current, root))
                {
                    chain.Reverse();
                    return chain;
                }
                current = VisualTreeHelper.GetParent(current);
            }
            return new List<DependencyObject>();
        }

        private static Brush Background(DependencyObject item)
        {
            if (item is Control control) return control.Background;
            if (item is Border border) return border.Background;
            if (item is Panel panel) return panel.Background;
            if (item is TextBlock block) return block.Background;
            return null;
        }

        private static bool Solid(Brush brush, out LibraryColor color, out string error)
        {
            color = default;
            if (brush is not SolidColorBrush solid)
            {
                error = brush == null ? "missing brush" : brush.GetType().Name;
                return false;
            }
            if ((solid.Transform != null && !solid.Transform.Value.IsIdentity)
                || (solid.RelativeTransform != null && !solid.RelativeTransform.Value.IsIdentity))
            {
                error = "transformed brush";
                return false;
            }
            Color value = solid.Color;
            color = new LibraryColor((byte)Math.Round(value.A * solid.Opacity, MidpointRounding.AwayFromZero), value.R, value.G, value.B);
            error = "";
            return true;
        }

        private static string Text(DependencyObject element)
        {
            if (element is TextBlock block) return block.Text;
            if (element is TextBox box) return box.Text;
            if (element is AccessText access) return access.Text;
            return null;
        }

        private static LibraryVisualTextRow Unmeasured(string path, string text, double fontSize, double threshold, string reason)
        {
            return new LibraryVisualTextRow(path, text, fontSize, "Unmeasured", threshold, null, "unknown", "unknown", "Not measured", reason);
        }

        public string Describe()
        {
            var text = new StringBuilder();
            text.AppendLine("REALIZED LIBRARY TEXT READABILITY SNAPSHOT");
            text.Append("Root: ").AppendLine(RootTitle);
            text.Append("Visited visual nodes: ").AppendLine(VisitedNodes.ToString(CultureInfo.InvariantCulture));
            text.Append("Node bound reached: ").AppendLine(Truncated ? "yes; snapshot incomplete" : "no");
            text.AppendLine("Only realized visible TextBlock, TextBox and AccessText visuals are included. Virtualized/offscreen rows, separate popups and unopened tabs are not enumerated.");
            text.AppendLine("Visibility follows WPF IsVisible; clipping and occlusion are not measured as rendered pixels.");
            text.AppendLine("No controls were realized, scrolled or mutated. Source assertions displayed as text may appear in this report; review before sharing.");
            text.AppendLine("Background arithmetic follows ancestor backgrounds only. Sibling overlays, borders behind text, custom drawings and rendered pixels are not measured.");
            text.AppendLine("Brushes under group opacity/masks/effects are unmeasured. The report is not an accessibility certification.");
            foreach (var row in Rows)
            {
                text.AppendLine();
                text.Append(row.Visual).Append(" | ").Append(row.Status).Append(" | ").AppendLine(row.RatioText);
                text.AppendLine(row.Text);
                text.Append("Foreground/background: ").Append(row.Foreground).Append(" / ").AppendLine(row.Background);
                text.Append("Font DIP: ").Append(row.FontSize.ToString("G6", CultureInfo.InvariantCulture)).Append("; threshold: ").AppendLine(row.Threshold.ToString("F1", CultureInfo.InvariantCulture));
                text.AppendLine(row.Boundary);
            }
            return text.ToString();
        }
    }

    internal sealed class LibraryVisualTextRow
    {
        public string Visual { get; }
        public string Text { get; }
        public double FontSize { get; }
        public string TextClass { get; }
        public double Threshold { get; }
        public double? Ratio { get; }
        public string RatioText => Ratio.HasValue ? Ratio.Value.ToString("F2", CultureInfo.InvariantCulture) + ":1" : "not measured";
        public string Foreground { get; }
        public string Background { get; }
        public string Status { get; }
        public string Boundary { get; }

        public LibraryVisualTextRow(string visual, string text, double fontSize, string textClass,
            double threshold, double? ratio, string foreground, string background, string status, string boundary)
        {
            Visual = visual;
            Text = text;
            FontSize = fontSize;
            TextClass = textClass;
            Threshold = threshold;
            Ratio = ratio;
            Foreground = foreground;
            Background = background;
            Status = status;
            Boundary = boundary;
        }
    }
}
