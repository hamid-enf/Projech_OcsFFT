// =====================================================================
// ENF OcsFFT — Charting / Views / ZoomToolbar.xaml.cs
// ---------------------------------------------------------------------------
// R65: + / - / fit. R66: the full navigation set — jump-start / pan left
// / pan right / jump-end / zoom out / zoom in / fit, plus optional
// vertical pan for charts with a free Y axis. Thin by design: all logic
// lives in the chart facades (IZoomableChart / IVerticalPanChart) and
// Core (NavigationModel / ZoomMath).
// =====================================================================

using System.Windows;
using System.Windows.Controls;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class ZoomToolbar : UserControl
    {
        /// <summary>The chart this toolbar drives.</summary>
        public static readonly DependencyProperty TargetProperty = DependencyProperty.Register(
            "Target", typeof(IZoomableChart), typeof(ZoomToolbar),
            new PropertyMetadata(null, OnTargetChanged));

        /// <summary>Show the vertical (▲▼) buttons — only for charts with a free Y axis.</summary>
        public static readonly DependencyProperty VerticalPanEnabledProperty = DependencyProperty.Register(
            "VerticalPanEnabled", typeof(bool), typeof(ZoomToolbar),
            new PropertyMetadata(true, OnVerticalPanChanged));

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

        /// <summary>True to show the ▲▼ vertical-pan buttons (analog charts).</summary>
        public bool VerticalPanEnabled
        {
            get { return (bool)GetValue(VerticalPanEnabledProperty); }
            set { SetValue(VerticalPanEnabledProperty, value); }
        }

        private static void OnTargetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var toolbar = (ZoomToolbar)d;
            bool hasTarget = e.NewValue != null;
            toolbar.JumpStartButton.IsEnabled = hasTarget;
            toolbar.PanLeftButton.IsEnabled = hasTarget;
            toolbar.PanRightButton.IsEnabled = hasTarget;
            toolbar.JumpEndButton.IsEnabled = hasTarget;
            toolbar.ZoomInButton.IsEnabled = hasTarget;
            toolbar.ZoomOutButton.IsEnabled = hasTarget;
            toolbar.FitButton.IsEnabled = hasTarget;
            toolbar.UpdateVerticalButtons(hasTarget);
        }

        private static void OnVerticalPanChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var toolbar = (ZoomToolbar)d;
            toolbar.UpdateVerticalButtons(toolbar.Target != null);
        }

        private void UpdateVerticalButtons(bool hasTarget)
        {
            if (PanUpButton == null || PanDownButton == null) return;   // during InitializeComponent
            bool visible = hasTarget && VerticalPanEnabled && Target is IVerticalPanChart;
            PanUpButton.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            PanDownButton.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnJumpStart(object sender, RoutedEventArgs e)
        {
            if (Target != null) Target.JumpStart();
        }

        private void OnPanLeft(object sender, RoutedEventArgs e)
        {
            if (Target != null) Target.PanX(-0.25);
        }

        private void OnPanRight(object sender, RoutedEventArgs e)
        {
            if (Target != null) Target.PanX(0.25);
        }

        private void OnJumpEnd(object sender, RoutedEventArgs e)
        {
            if (Target != null) Target.JumpEnd();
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

        private void OnPanUp(object sender, RoutedEventArgs e)
        {
            var vertical = Target as IVerticalPanChart;
            if (vertical != null) vertical.PanY(0.25);
        }

        private void OnPanDown(object sender, RoutedEventArgs e)
        {
            var vertical = Target as IVerticalPanChart;
            if (vertical != null) vertical.PanY(-0.25);
        }
    }
}
