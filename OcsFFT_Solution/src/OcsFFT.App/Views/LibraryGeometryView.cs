using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>
    /// A dimension diagram of the declared body bounding box, not a new renderer
    /// or a manufacturer land pattern. No terminal coordinates are invented.
    /// </summary>
    internal sealed class LibraryGeometryView : UserControl
    {
        private readonly Canvas _canvas = new Canvas { MinHeight = 250, ClipToBounds = true };
        private readonly TextBlock _caption = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) };
        private readonly TextBlock _dimensions = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) };
        private readonly CheckBox _side = new CheckBox { Content = "Side bounding box (length × height)", Margin = new Thickness(8) };
        private readonly CheckBox _squareScale = new CheckBox { Content = "Equal scale on both axes", IsChecked = true, Margin = new Thickness(8) };
        private SupportedLibraryRecord _record;

        public LibraryGeometryView()
        {
            var root = new DockPanel();
            var top = new StackPanel();
            top.Children.Add(_caption);
            top.Children.Add(_dimensions);
            var controls = new WrapPanel();
            controls.Children.Add(_side);
            controls.Children.Add(_squareScale);
            top.Children.Add(controls);
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);
            _canvas.SetResourceReference(Panel.BackgroundProperty, "Brush.Surface");
            var border = new Border { BorderThickness = new Thickness(1), Margin = new Thickness(8), Child = _canvas };
            border.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
            root.Children.Add(border);
            Content = root;
            _canvas.SizeChanged += (s, e) => Draw();
            _side.Checked += (s, e) => Draw();
            _side.Unchecked += (s, e) => Draw();
            _squareScale.Checked += (s, e) => Draw();
            _squareScale.Unchecked += (s, e) => Draw();
            AutomationProperties.SetName(_canvas, "Declared body bounding-box dimension diagram");
            Show(null);
        }

        public void Show(SupportedLibraryRecord record)
        {
            _record = record;
            _side.IsEnabled = record != null;
            _squareScale.IsEnabled = record != null;
            if (record == null)
            {
                _caption.Text = "Select a model to inspect its declared body dimensions.";
                _dimensions.Text = "No geometry or pin positions are inferred from an empty selection.";
            }
            else
            {
                var footprint = record.Footprint;
                _caption.Text = record.Name + " · " + record.Package + " · renderer " + footprint.Style
                    + ". Bounding-box diagram only, not the actual package shape, a seating solution or a toleranced manufacturer drawing.";
                _dimensions.Text = "Body L × W × H: " + Mm(footprint.BodyLengthM) + " × " + Mm(footprint.BodyWidthM)
                    + " × " + Mm(footprint.BodyHeightM) + " mm. Declared placement pitch: " + Mm(footprint.PinPitchM)
                    + " mm; lead diameter: " + Mm(footprint.LeadDiameterM) + " mm. "
                    + record.PinCount + " named terminals; no terminal positions drawn because a scalar pitch does not specify their full layout.";
            }
            Draw();
        }

        private void Draw()
        {
            _canvas.Children.Clear();
            if (_record == null) return;
            double width = _canvas.ActualWidth;
            double height = _canvas.ActualHeight;
            if (!double.IsFinite(width) || !double.IsFinite(height) || width < 220 || height < 200) return;
            double xMetres = _record.Footprint.BodyLengthM;
            bool side = _side.IsChecked == true;
            double yMetres = side ? _record.Footprint.BodyHeightM : _record.Footprint.BodyWidthM;
            if (!Positive(xMetres) || !Positive(yMetres))
            {
                Label("Invalid declared dimensions; no replacement geometry drawn.", 12, 12, width - 24, "Brush.Text");
                return;
            }
            const double left = 100;
            const double right = 40;
            const double top = 48;
            const double bottom = 76;
            double availableWidth = width - left - right;
            double availableHeight = height - top - bottom;
            double sx = availableWidth / xMetres;
            double sy = availableHeight / yMetres;
            if (_squareScale.IsChecked == true)
            {
                double scale = Math.Min(sx, sy);
                sx = scale;
                sy = scale;
            }
            double bodyWidth = xMetres * sx;
            double bodyHeight = yMetres * sy;
            if (!Positive(bodyWidth) || !Positive(bodyHeight)) return;
            double x = left + (availableWidth - bodyWidth) * 0.5;
            double y = top + (availableHeight - bodyHeight) * 0.5;
            var body = new Rectangle
            {
                Width = bodyWidth,
                Height = bodyHeight,
                StrokeThickness = 2,
                ToolTip = "Declared body bounding box. Leads, terminal positions and clearance are deliberately not inferred."
            };
            body.SetResourceReference(Shape.FillProperty, "Brush.AccentSoft");
            body.SetResourceReference(Shape.StrokeProperty, "Brush.Accent");
            Canvas.SetLeft(body, x);
            Canvas.SetTop(body, y);
            _canvas.Children.Add(body);
            HorizontalDimension(x, x + bodyWidth, y + bodyHeight + 24, "L = " + Mm(xMetres) + " mm");
            VerticalDimension(x - 24, y, y + bodyHeight, (side ? "H" : "W") + " = " + Mm(yMetres) + " mm");
            if (bodyWidth > 150 && bodyHeight > 55)
                Label(side ? "Side bounding box" : "Plan bounding box", x + 8, y + bodyHeight * 0.5 - 12, bodyWidth - 16, "Brush.Text");
            string scaleText = _squareScale.IsChecked == true
                ? "Equal-axis scale; diagram auto-fits the available panel, not physical screen millimetres."
                : "Axes independently fitted; shape proportions are distorted. Read dimension values, not apparent aspect ratio.";
            Label(scaleText, 12, 8, width - 24, "Brush.TextDim");
            AutomationProperties.SetHelpText(_canvas, "Length " + Mm(xMetres) + " millimetres; "
                + (side ? "height " : "width ") + Mm(yMetres) + " millimetres. " + scaleText);
        }

        private void HorizontalDimension(double start, double end, double y, string text)
        {
            Line(start, y, end, y, "Brush.TextDim");
            Line(start, y - 5, start, y + 5, "Brush.TextDim");
            Line(end, y - 5, end, y + 5, "Brush.TextDim");
            double labelWidth = Math.Min(240, Math.Max(160, end - start));
            Label(text, (start + end - labelWidth) * 0.5, y + 5, labelWidth, "Brush.Text");
        }

        private void VerticalDimension(double x, double start, double end, string text)
        {
            Line(x, start, x, end, "Brush.TextDim");
            Line(x - 5, start, x + 5, start, "Brush.TextDim");
            Line(x - 5, end, x + 5, end, "Brush.TextDim");
            // Keep the value upright for readability instead of rotating text.
            Label(text, 4, (start + end) * 0.5 - 18, Math.Max(70, x - 8), "Brush.Text");
        }

        private void Line(double x1, double y1, double x2, double y2, string brushKey)
        {
            var line = new Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                StrokeThickness = 1,
                IsHitTestVisible = false
            };
            line.SetResourceReference(Shape.StrokeProperty, brushKey);
            _canvas.Children.Add(line);
        }

        private void Label(string text, double x, double y, double width, string brushKey)
        {
            var label = new TextBlock
            {
                Text = text,
                Width = width,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                IsHitTestVisible = false
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            Canvas.SetLeft(label, Math.Max(0, x));
            Canvas.SetTop(label, Math.Max(0, y));
            _canvas.Children.Add(label);
        }

        private static string Mm(double metres)
        {
            return (metres * 1000).ToString("G9", CultureInfo.InvariantCulture);
        }

        private static bool Positive(double value)
        {
            return double.IsFinite(value) && value > 0;
        }
    }
}
