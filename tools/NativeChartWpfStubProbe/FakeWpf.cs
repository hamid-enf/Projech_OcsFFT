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
        public byte R, G, B;
        public static Color FromRgb(byte r, byte g, byte b) { return new Color { R = r, G = g, B = b }; }
    }
    public class Brush { public void Freeze() { } }
    public class SolidColorBrush : Brush
    {
        public Color Color { get; private set; }
        public SolidColorBrush(Color color) { Color = color; }
    }
    public class DashStyle { }
    public static class DashStyles { public static readonly DashStyle Dash = new DashStyle(); }
    public class Pen
    {
        public Brush Brush { get; private set; }
        public DashStyle DashStyle { get; set; }
        public double Thickness { get; private set; }
        public Pen(Brush brush, double thickness) { Brush = brush; Thickness = thickness; }
        public void Freeze() { }
    }
    public class RectangleGeometry { public RectangleGeometry(Rect rect) { } }
    public class Typeface { public Typeface(string name) { } }
    public class FormattedText
    {
        public string Text { get; private set; }
        // A deterministic approximation only; real WPF measures actual glyphs.
        public double Width { get { return Text.Length * 5.6; } }
        public double Height { get { return 12.0; } }
        public FormattedText(string text, CultureInfo culture, FlowDirection direction,
            Typeface typeface, double size, Brush brush, double pixelsPerDip) { Text = text; }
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
        public void DrawText(FormattedText text, Point p)
        { Labels++; Texts.Add(text.Text); TextRecords.Add(new TextRecord { Text = text.Text, Point = p, Width = text.Width, Height = text.Height }); }
        public void PushClip(RectangleGeometry clip) { ClipDepth++; }
        public void Pop() { ClipDepth--; }
    }
}
