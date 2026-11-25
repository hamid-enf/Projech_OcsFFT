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

        /// <summary>R221 (ENF's standing law: no control elements on the
        /// chart — they fall on the signal and hide part of it): when true
        /// (the default) the button row collapses to a tiny corner handle;
        /// one click unfolds it. Set Collapsible="False" only for toolbars
        /// that live OUTSIDE the chart area (a dedicated layout row).</summary>
        public static readonly DependencyProperty CollapsibleProperty = DependencyProperty.Register(
            "Collapsible", typeof(bool), typeof(ZoomToolbar),
            new PropertyMetadata(true, OnCollapseOptionsChanged));

        /// <summary>R221: the start state when Collapsible is true —
        /// collapsed by default (the signal owns the chart; the controls
        /// come out on request).</summary>
        public static readonly DependencyProperty StartCollapsedProperty = DependencyProperty.Register(
            "StartCollapsed", typeof(bool), typeof(ZoomToolbar),
            new PropertyMetadata(true, OnCollapseOptionsChanged));

        private bool _expanded;
        private bool _collapseStateApplied;

        public ZoomToolbar()
        {
            InitializeComponent();
            Loaded += delegate { ApplyCollapseState(); };
        }

        /// <summary>True when the button row is folded out.</summary>
        public bool IsExpanded
        {
            get { return _expanded; }
        }

        public bool Collapsible
        {
            get { return (bool)GetValue(CollapsibleProperty); }
            set { SetValue(CollapsibleProperty, value); }
        }

        public bool StartCollapsed
        {
            get { return (bool)GetValue(StartCollapsedProperty); }
            set { SetValue(StartCollapsedProperty, value); }
        }

        private static void OnCollapseOptionsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ZoomToolbar)d).ApplyCollapseState();
        }

        /// <summary>The collapse law: with Collapsible off, the row is
        /// always visible and the handle is gone (a toolbar that lives
        /// outside the chart). Otherwise the row follows _expanded, and
        /// the first application honours StartCollapsed.</summary>
        private void ApplyCollapseState()
        {
            if (CollapseHandle == null || ButtonRow == null) return;   // during InitializeComponent
            if (Collapsible && !_collapseStateApplied)
            {
                _expanded = !StartCollapsed;
                _collapseStateApplied = true;
            }
            if (!Collapsible)
            {
                _expanded = true;
                ButtonRow.Visibility = Visibility.Visible;
                CollapseHandle.Visibility = Visibility.Collapsed;
                return;
            }
            ButtonRow.Visibility = _expanded ? Visibility.Visible : Visibility.Collapsed;
            CollapseHandle.Content = _expanded ? "×" : "≡";
            CollapseHandle.ToolTip = _expanded
                ? "Hide the chart controls — get them off the signal."
                : "Chart controls (zoom / pan / fit) — click to show.";
        }

        private void OnToggleCollapsed(object sender, RoutedEventArgs e)
        {
            _expanded = !_expanded;
            _collapseStateApplied = true;
            ApplyCollapseState();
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
