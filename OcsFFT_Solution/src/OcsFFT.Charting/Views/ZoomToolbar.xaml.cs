// =====================================================================
// ENF OcsFFT — Charting / Views / ZoomToolbar.xaml.cs
// ---------------------------------------------------------------------------
// Stage 7.0: the + / - / fit toolbar. Thin by design — all logic lives in
// the chart facades (IZoomableChart) and Core (ZoomMath).
// =====================================================================

using System.Windows;
using System.Windows.Controls;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class ZoomToolbar : UserControl
    {
        /// <summary>The chart this toolbar drives (never null-checked by callers).</summary>
        public static readonly DependencyProperty TargetProperty = DependencyProperty.Register(
            "Target", typeof(IZoomableChart), typeof(ZoomToolbar),
            new PropertyMetadata(null, OnTargetChanged));

        public ZoomToolbar()
        {
            InitializeComponent();
        }

        /// <summary>The zoomable chart this toolbar drives.</summary>
        public IZoomableChart Target
        {
            get { return (IZoomableChart)GetValue(TargetProperty); }
            set { SetValue(TargetProperty, value); }
        }

        private static void OnTargetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var toolbar = (ZoomToolbar)d;
            bool hasTarget = e.NewValue != null;
            toolbar.ZoomInButton.IsEnabled = hasTarget;
            toolbar.ZoomOutButton.IsEnabled = hasTarget;
            toolbar.FitButton.IsEnabled = hasTarget;
        }

        private void OnZoomIn(object sender, RoutedEventArgs e)
        {
            if (Target != null) Target.ZoomIn();
        }

        private void OnZoomOut(object sender, RoutedEventArgs e)
        {
            if (Target != null) Target.ZoomOut();
        }

        private void OnFit(object sender, RoutedEventArgs e)
        {
            if (Target != null) Target.ZoomExtents();
        }
    }
}
