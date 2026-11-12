// Minimal synthetic WPF stand-ins for exercising the actual lab's event
// wiring on a non-Windows runtime. Not a WPF rendering/layout implementation.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Media;

namespace System.Windows
{
    public sealed class SizeChangedInfo { }
    public struct Point
    {
        public double X, Y;
        public Point(double x, double y) { X = x; Y = y; }
    }
    public struct Rect
    {
        private bool _empty;
        public double X, Y, Width, Height;
        public Rect(double x, double y, double width, double height)
        { X = x; Y = y; Width = width; Height = height; _empty = false; }
        public static Rect Empty { get { return new Rect { _empty = true }; } }
        public bool IsEmpty { get { return _empty; } }
        public double Left { get { return X; } }
        public double Right { get { return X + Width; } }
        public double Top { get { return Y; } }
        public double Bottom { get { return Y + Height; } }
        public bool Contains(Point p) { return !_empty && p.X >= Left && p.X <= Right && p.Y >= Top && p.Y <= Bottom; }
        // R675: real WPF's Rect defines value equality. Without it, comparing
        // two rectangles in a test is a compile error -- and this sandbox has
        // no compiler to tell anyone.
        public bool Equals(Rect other)
        {
            if (_empty || other._empty) return _empty && other._empty;
            return X == other.X && Y == other.Y
                && Width == other.Width && Height == other.Height;
        }
        public override bool Equals(object obj) { return obj is Rect && Equals((Rect)obj); }
        public override int GetHashCode()
        { return _empty ? 0 : X.GetHashCode() ^ Y.GetHashCode() ^ Width.GetHashCode() ^ Height.GetHashCode(); }
        public static bool operator ==(Rect a, Rect b) { return a.Equals(b); }
        public static bool operator !=(Rect a, Rect b) { return !a.Equals(b); }
    }
    public struct Thickness
    {
        public Thickness(double all) { }
        public Thickness(double l, double t, double r, double b) { }
    }
    public enum FlowDirection { LeftToRight }
    public enum WindowStartupLocation { CenterOwner }
    public enum GridUnitType { Star }
    public struct GridLength
    {
        public GridLength(double value, GridUnitType unit) { }
        public static GridLength Auto { get { return new GridLength(); } }
    }
    public struct FontWeight { }
    public static class FontWeights { public static FontWeight SemiBold { get { return new FontWeight(); } } }
    public enum TextWrapping { WrapWithOverflow, NoWrap, Wrap }
    public enum Visibility { Visible, Hidden, Collapsed }
    public enum VerticalAlignment { Center }
    public class RoutedEventArgs : EventArgs { }
    public enum MessageBoxButton { OK }
    public enum MessageBoxImage { Information, Warning, Error }
    public enum MessageBoxResult { OK }
    public static class MessageBox
    {
        public static string LastMessage { get; private set; }
        public static string LastTitle { get; private set; }
        public static MessageBoxResult Show(Window owner, string text, string title, MessageBoxButton button, MessageBoxImage image)
        { LastMessage = text; LastTitle = title; return MessageBoxResult.OK; }
    }
    public delegate void RoutedEventHandler(object sender, RoutedEventArgs e);
    public class UIElement
    {
        public bool Focusable { get; set; }
        public bool IsEnabled { get; set; }
        public Visibility Visibility { get; set; }
        public bool ClipToBounds { get; set; }
        public bool SnapsToDevicePixels { get; set; }
        public Cursor Cursor { get; set; }
        public object ToolTip { get; set; }
        public bool IsMouseCaptured { get; private set; }
        public bool CanCaptureMouse { get; set; }
        // Synthetic callback at the routed lost-capture notification point.
        public Action FakeLostCaptureCallback { get; set; }
        public UIElement() { CanCaptureMouse = true; IsEnabled = true; }
        public bool CaptureMouse() { if (!CanCaptureMouse) return false; IsMouseCaptured = true; return true; }
        public void ReleaseMouseCapture() { IsMouseCaptured = false; OnLostMouseCapture(new MouseEventArgs()); }
        public void InvalidateVisual() { }
        protected virtual void OnRender(DrawingContext dc) { }
        protected virtual void OnMouseWheel(MouseWheelEventArgs e) { }
        protected virtual void OnMouseLeftButtonDown(MouseButtonEventArgs e) { }
        protected virtual void OnMouseLeftButtonUp(MouseButtonEventArgs e) { }
        protected virtual void OnMouseRightButtonDown(MouseButtonEventArgs e) { }
        protected virtual void OnMouseRightButtonUp(MouseButtonEventArgs e) { }
        protected virtual void OnMouseMove(MouseEventArgs e) { }
        protected virtual void OnMouseLeave(MouseEventArgs e) { }
        protected virtual void OnRenderSizeChanged(SizeChangedInfo e) { }
        protected virtual void OnLostMouseCapture(MouseEventArgs e)
        { if (FakeLostCaptureCallback != null) FakeLostCaptureCallback(); }
        public void FakeRender(DrawingContext dc) { OnRender(dc); }
        public void FakeWheel(MouseWheelEventArgs e) { OnMouseWheel(e); }
        public void FakeDown(MouseButtonEventArgs e) { OnMouseLeftButtonDown(e); }
        public void FakeUp(MouseButtonEventArgs e) { OnMouseLeftButtonUp(e); }
        public void FakeRightDown(MouseButtonEventArgs e) { OnMouseRightButtonDown(e); }
        public void FakeRightUp(MouseButtonEventArgs e) { OnMouseRightButtonUp(e); }
        public void FakeMove(MouseEventArgs e) { OnMouseMove(e); }
        public void FakeLeave() { OnMouseLeave(new MouseEventArgs()); }
        public void FakeLostCapture() { IsMouseCaptured = false; OnLostMouseCapture(new MouseEventArgs()); }
    }
    public class FrameworkElement : UIElement
    {
        public double Width { get; set; }
        public double Height { get; set; }
        public double MinWidth { get; set; }
        public double MinHeight { get; set; }
        public double ActualWidth { get; set; }
        public double ActualHeight { get; set; }
        public Thickness Margin { get; set; }
        public VerticalAlignment VerticalAlignment { get; set; }
        public event EventHandler SizeChanged;
        public bool BroughtIntoView { get; private set; }
        public void BringIntoView() { BroughtIntoView = true; }
        public FrameworkElement() { ActualWidth = 900; ActualHeight = 480; }
        public void FakeResize(double width, double height)
        {
            ActualWidth = width; ActualHeight = height; OnRenderSizeChanged(new SizeChangedInfo());
            if (SizeChanged != null) SizeChanged(this, EventArgs.Empty);
        }
    }
    public class Window : FrameworkElement
    {
        public string Title { get; set; }
        public WindowStartupLocation WindowStartupLocation { get; set; }
        public Brush Background { get; set; }
        public Brush Foreground { get; set; }
        public object Icon { get; set; }
        public object Content { get; set; }
        public event EventHandler Closed;
        public static Window LastShown { get; private set; }
        public Window Owner { get; set; }
        public bool IsShown { get; private set; }
        public static bool RejectNextShow { get; set; }
        public void Show()
        {
            if (RejectNextShow) { RejectNextShow = false; throw new InvalidOperationException("Fake show refusal."); }
            LastShown = this; IsShown = true;
        }
        public void FakeClose() { IsShown = false; if (Closed != null) Closed(this, EventArgs.Empty); }
    }
    public class Application
    {
        public static Application Current { get; set; }
        public Window MainWindow { get; set; }
    }
}
namespace System.Windows.Controls
{
    public enum ScrollBarVisibility { Disabled, Auto }
    public class ScrollViewer : FrameworkElement
    {
        public object Content { get; set; }
        public ScrollBarVisibility VerticalScrollBarVisibility { get; set; }
        public ScrollBarVisibility HorizontalScrollBarVisibility { get; set; }
        public bool ScrolledToEnd { get; private set; }
        public void ScrollToEnd() { ScrolledToEnd = true; }
    }
    public class RowDefinition { public GridLength Height { get; set; } }
    public class Grid : FrameworkElement
    {
        public readonly List<RowDefinition> RowDefinitions = new List<RowDefinition>();
        public readonly List<UIElement> Children = new List<UIElement>();
        public static void SetRow(UIElement element, int row) { }
    }
    public class StackPanel : FrameworkElement
    { public readonly List<UIElement> Children = new List<UIElement>(); }
    public class WrapPanel : FrameworkElement
    { public readonly List<UIElement> Children = new List<UIElement>(); }
    public class TextBlock : FrameworkElement
    {
        public string Text { get; set; }
        public double FontSize { get; set; }
        public FontWeight FontWeight { get; set; }
        public Brush Foreground { get; set; }
        public TextWrapping TextWrapping { get; set; }
    }
    public class TextBox : FrameworkElement { public string Text { get; set; } }
    public class ComboBox : FrameworkElement { public int SelectedIndex { get; set; } }
    public class CheckBox : FrameworkElement { public bool? IsChecked { get; set; } }
    public class Button : FrameworkElement
    {
        public object Content { get; set; }
        public Brush Foreground { get; set; }
        public Thickness Padding { get; set; }
        public event RoutedEventHandler Click;
        public void FakeClick() { if (IsEnabled && Click != null) Click(this, new RoutedEventArgs()); }
    }
}
namespace System.Windows.Threading
{
    // Test event delivery/lifecycle only; no dispatcher, timing or WPF layout.
    public sealed class DispatcherTimer
    {
        public static DispatcherTimer LastCreated;
        public TimeSpan Interval { get; set; }
        public bool IsEnabled { get; private set; }
        public event EventHandler Tick;
        public DispatcherTimer() { LastCreated = this; }
        public void Start() { IsEnabled = true; }
        public void Stop() { IsEnabled = false; }
        public void FakeTick() { if (IsEnabled && Tick != null) Tick(this, EventArgs.Empty); }
        public void FakeDeliverQueued() { if (Tick != null) Tick(this, EventArgs.Empty); }
    }
}
namespace System.Windows.Input
{
    public class Cursor { }
    public static class Cursors { public static readonly Cursor Cross = new Cursor(); }
    public enum MouseButtonState { Released, Pressed }
    public class MouseEventArgs : EventArgs
    {
        public Point Position { get; set; }
        public MouseButtonState LeftButton { get; set; }
        public MouseButtonState RightButton { get; set; }
        public bool Handled { get; set; }
        public Point GetPosition(UIElement element) { return Position; }
    }
    public class MouseButtonEventArgs : MouseEventArgs { public int ClickCount { get; set; } }
    public class MouseWheelEventArgs : MouseEventArgs { public int Delta { get; set; } }
}
namespace System.Windows.Media
{
    public struct Color
    {
        // R677: ALPHA. Real WPF's Color has an A channel and a
        // FromArgb(a,r,g,b); the stub had neither, so a translucent fill
        // -- the END-OF-DATA zone is one -- could not even be expressed,
        // let alone asserted. The fake is an API CONTRACT: when it is
        // narrower than WPF, product code gets written to the fake and
        // breaks on the real thing. FromRgb keeps WPF's own behaviour of
        // producing a fully opaque colour.
        public byte A, R, G, B;
        public static Color FromRgb(byte r, byte g, byte b)
        { return new Color { A = 0xFF, R = r, G = g, B = b }; }
        public static Color FromArgb(byte a, byte r, byte g, byte b)
        { return new Color { A = a, R = r, G = g, B = b }; }
    }
    public class Brush { public void Freeze() { } }
    public class SolidColorBrush : Brush
    {
        public Color Color { get; private set; }
        public SolidColorBrush(Color color) { Color = color; }
    }
    public class DashStyle
    {
        // R675: real WPF's DashStyle takes a dash array and an offset and can
        // be frozen. The frame's separator pen builds one, so the fake has to
        // offer the same shape or the probe stops compiling for a reason that
        // has nothing to do with the code under test.
        public readonly List<double> Dashes = new List<double>();
        public double Offset;
        public DashStyle() { }
        public DashStyle(IEnumerable<double> dashes, double offset)
        {
            if (dashes != null) Dashes.AddRange(dashes);
            Offset = offset;
        }
        public void Freeze() { }
    }
    public static class DashStyles { public static readonly DashStyle Dash = new DashStyle(); }
    public enum PenLineCap { Flat, Square, Round, Triangle }
    public class Pen
    {
        public Brush Brush { get; private set; }
        public DashStyle DashStyle { get; set; }
        public PenLineCap DashCap { get; set; }
        public double Thickness { get; private set; }
        public Pen(Brush brush, double thickness) { Brush = brush; Thickness = thickness; }
        public void Freeze() { }
    }
    public class RectangleGeometry { public RectangleGeometry(Rect rect) { } }

    // R674: the fake context grew a StreamGeometry so the batched stroke
    // path is testable AT ALL. The important decision is below in
    // DrawGeometry: a batched frame is decomposed back into exactly the
    // same LineRecord list a legacy frame produces.
    //
    // Every existing assertion counts what the surface DREW (CyanLines,
    // AmberLines, Lines[i].Start/End). Had the fake recorded "one
    // geometry" instead, ~200 of those assertions would have gone quiet
    // the moment batching was switched on — they would have stopped
    // describing the picture and started describing the submission
    // mechanism. A test that changes its mind when you change how a
    // thing is submitted was never testing what was drawn.
    public sealed class StreamGeometryContext : IDisposable
    {
        private readonly StreamGeometry _owner;
        private Point _current;
        private bool _hasFigure;
        internal StreamGeometryContext(StreamGeometry owner) { _owner = owner; }
        public void BeginFigure(Point start, bool isFilled, bool isClosed)
        { _current = start; _hasFigure = true; }
        public void LineTo(Point point, bool isStroked, bool isSmoothJoin)
        {
            if (!_hasFigure) throw new InvalidOperationException("LineTo before BeginFigure.");
            if (isStroked) _owner.Figures.Add(new LineRecord { Start = _current, End = point });
            _current = point;
        }
        public void Close() { _hasFigure = false; }
        void IDisposable.Dispose() { Close(); }
    }

    public sealed class StreamGeometry
    {
        public readonly List<LineRecord> Figures = new List<LineRecord>();
        public bool Frozen;
        public StreamGeometryContext Open() { return new StreamGeometryContext(this); }
        public void Freeze() { Frozen = true; }
    }
    public class Typeface { public Typeface(string name) { } }
    public enum TextTrimming { None, CharacterEllipsis, WordEllipsis }
    public class FormattedText
    {
        public string Text { get; private set; }
        private double _size = 10.0;
        // R675: the chrome constrains its header text so a long title is
        // ellipsised inside its band instead of running across the plot.
        // The fake honours MaxTextWidth in Width so a test can actually
        // observe the clamp; it is still a deterministic approximation,
        // not a glyph measurement.
        public double MaxTextWidth { get; set; }
        public int MaxLineCount { get; set; }
        public TextTrimming Trimming { get; set; }
        public void SetFontSize(double size) { _size = size; }
        public double Width
        {
            get
            {
                double natural = Text.Length * 0.56 * _size;
                return MaxTextWidth > 0.0 && natural > MaxTextWidth ? MaxTextWidth : natural;
            }
        }
        public double Height { get { return _size * 1.2; } }
        public FormattedText(string text, CultureInfo culture, FlowDirection direction,
            Typeface typeface, double size, Brush brush, double pixelsPerDip)
        { Text = text; _size = size; }
    }
    public sealed class LineRecord
    {
        public Color Color;
        public Point Start, End;
        public double Thickness;
        public bool Dashed;
    }
    public sealed class RectangleRecord { public Color Color; public Rect Rect; public bool HasPen; public int Sequence; }
    public sealed class EllipseRecord { public Color Color; public Point Center; public double RadiusX, RadiusY; public bool HasPen, HasFill; public int Sequence; }
    public sealed class TextRecord { public string Text; public Point Point; public double Width, Height; }
    public struct DpiScale { public double PixelsPerDip { get { return 1.0; } } }
    public static class VisualTreeHelper { public static DpiScale GetDpi(object visual) { return new DpiScale(); } }
    public class DrawingContext
    {
        public int CyanLines, AmberLines, PointerLines, Labels, Rectangles, ClipDepth;
        private int _shapeSequence;
        public readonly List<LineRecord> Lines = new List<LineRecord>();
        public readonly List<string> Texts = new List<string>();
        public readonly List<TextRecord> TextRecords = new List<TextRecord>();
        public readonly List<RectangleRecord> RectangleRecords = new List<RectangleRecord>();
        public readonly List<EllipseRecord> EllipseRecords = new List<EllipseRecord>();
        public bool NonFinitePoint;
        public void DrawRectangle(Brush brush, Pen pen, Rect rect)
        {
            Rectangles++;
            var solid = brush as SolidColorBrush;
            if (solid != null) RectangleRecords.Add(new RectangleRecord { Color = solid.Color, Rect = rect, HasPen = pen != null, Sequence = ++_shapeSequence });
            if (double.IsNaN(rect.X) || double.IsInfinity(rect.X) || double.IsNaN(rect.Y) || double.IsInfinity(rect.Y)
                || double.IsNaN(rect.Width) || double.IsInfinity(rect.Width) || double.IsNaN(rect.Height) || double.IsInfinity(rect.Height)
                || rect.Width < 0 || rect.Height < 0) NonFinitePoint = true;
        }
        public void DrawLine(Pen pen, Point a, Point b)
        {
            if (double.IsNaN(a.X) || double.IsInfinity(a.X) || double.IsNaN(a.Y) || double.IsInfinity(a.Y)
                || double.IsNaN(b.X) || double.IsInfinity(b.X) || double.IsNaN(b.Y) || double.IsInfinity(b.Y)) NonFinitePoint = true;
            var solid = pen.Brush as SolidColorBrush;
            if (solid != null) Lines.Add(new LineRecord { Color = solid.Color, Start = a, End = b, Thickness = pen.Thickness, Dashed = pen.DashStyle != null });
            if (solid != null && solid.Color.R == 0x57 && solid.Color.G == 0xD5) CyanLines++;
            if (solid != null && solid.Color.R == 0xEC && solid.Color.G == 0xB0) AmberLines++;
            if (solid != null && solid.Color.R == 0x99 && solid.Color.G == 0xA9) PointerLines++;
        }
        public void DrawEllipse(Brush brush, Pen pen, Point center, double radiusX, double radiusY)
        {
            var solid = brush as SolidColorBrush;
            if (solid == null && pen != null) solid = pen.Brush as SolidColorBrush;
            if (solid != null) EllipseRecords.Add(new EllipseRecord { Color = solid.Color, Center = center, RadiusX = radiusX, RadiusY = radiusY,
                HasPen = pen != null, HasFill = brush != null, Sequence = ++_shapeSequence });
            if (double.IsNaN(center.X) || double.IsInfinity(center.X) || double.IsNaN(center.Y) || double.IsInfinity(center.Y)
                || double.IsNaN(radiusX) || double.IsInfinity(radiusX) || radiusX < 0
                || double.IsNaN(radiusY) || double.IsInfinity(radiusY) || radiusY < 0) NonFinitePoint = true;
        }
        // R674: one batched submission is replayed into the SAME
        // per-segment records a legacy frame leaves behind, so a test
        // asserting "402 cyan lines from x0,y0 to x1,y1" passes
        // identically whichever path drew them. Geometries is the only
        // place the two paths are allowed to read differently, and it is
        // what the equivalence test uses to prove batching happened at
        // all — otherwise "identical output" could be satisfied by a
        // batched path that quietly never batched.
        public int Geometries;
        public bool UnfrozenGeometry;
        public void DrawGeometry(Brush brush, Pen pen, StreamGeometry geometry)
        {
            Geometries++;
            if (!geometry.Frozen) UnfrozenGeometry = true;
            var solid = pen == null ? null : pen.Brush as SolidColorBrush;
            for (int i = 0; i < geometry.Figures.Count; i++)
            {
                LineRecord f = geometry.Figures[i];
                if (double.IsNaN(f.Start.X) || double.IsInfinity(f.Start.X) || double.IsNaN(f.Start.Y) || double.IsInfinity(f.Start.Y)
                    || double.IsNaN(f.End.X) || double.IsInfinity(f.End.X) || double.IsNaN(f.End.Y) || double.IsInfinity(f.End.Y)) NonFinitePoint = true;
                if (solid == null) continue;
                Lines.Add(new LineRecord { Color = solid.Color, Start = f.Start, End = f.End,
                    Thickness = pen.Thickness, Dashed = pen.DashStyle != null });
                if (solid.Color.R == 0x57 && solid.Color.G == 0xD5) CyanLines++;
                if (solid.Color.R == 0xEC && solid.Color.G == 0xB0) AmberLines++;
                if (solid.Color.R == 0x99 && solid.Color.G == 0xA9) PointerLines++;
            }
        }
        public void DrawText(FormattedText text, Point p)
        { Labels++; Texts.Add(text.Text); TextRecords.Add(new TextRecord { Text = text.Text, Point = p, Width = text.Width, Height = text.Height }); }
        public void PushClip(RectangleGeometry clip) { ClipDepth++; }
        public void Pop() { ClipDepth--; }
    }
}
