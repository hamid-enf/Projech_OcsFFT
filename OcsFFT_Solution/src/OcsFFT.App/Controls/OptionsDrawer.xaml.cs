// =====================================================================
// ENF OcsFFT — App / Controls / OptionsDrawer.xaml.cs
// ---------------------------------------------------------------------------
// Stage 7.0: an overlay options drawer — options open OVER the content
// (the PicoScope 7.2 pattern) so the chart never gets squeezed. Pure WPF,
// no chart dependencies: HostContent + DrawerContent + IsOpen + HeaderText
// + DrawerWidth. The R59b ordering applies: defaults are set in code, and
// the toggle carries only a Click handler (no XAML state events).
// =====================================================================

using System.Windows;
using System.Windows.Controls;

namespace Enf.OcsFFT.App.Controls
{
    public partial class OptionsDrawer : UserControl
    {
        public static readonly DependencyProperty HostContentProperty = DependencyProperty.Register(
            "HostContent", typeof(object), typeof(OptionsDrawer),
            new PropertyMetadata(null, OnHostContentChanged));

        public static readonly DependencyProperty DrawerContentProperty = DependencyProperty.Register(
            "DrawerContent", typeof(object), typeof(OptionsDrawer), new PropertyMetadata(null));

        public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(
            "IsOpen", typeof(bool), typeof(OptionsDrawer),
            new PropertyMetadata(false, OnIsOpenChanged));

        public static readonly DependencyProperty HeaderTextProperty = DependencyProperty.Register(
            "HeaderText", typeof(string), typeof(OptionsDrawer),
            new PropertyMetadata("OPTIONS", OnHeaderTextChanged));

        public static readonly DependencyProperty DrawerWidthProperty = DependencyProperty.Register(
            "DrawerWidth", typeof(double), typeof(OptionsDrawer),
            new PropertyMetadata(330.0, OnDrawerWidthChanged));

        public OptionsDrawer()
        {
            InitializeComponent();
            SyncOpenState();
        }

        /// <summary>The main content (the chart area) — always present.</summary>
        public object HostContent
        {
            get { return GetValue(HostContentProperty); }
            set { SetValue(HostContentProperty, value); }
        }

        /// <summary>The options shown in the overlay panel.</summary>
        public object DrawerContent
        {
            get { return GetValue(DrawerContentProperty); }
            set { SetValue(DrawerContentProperty, value); }
        }

        /// <summary>Whether the overlay panel is open (default closed).</summary>
        public bool IsOpen
        {
            get { return (bool)GetValue(IsOpenProperty); }
            set { SetValue(IsOpenProperty, value); }
        }

        /// <summary>The drawer's caption.</summary>
        public string HeaderText
        {
            get { return (string)GetValue(HeaderTextProperty); }
            set { SetValue(HeaderTextProperty, value); }
        }

        /// <summary>The overlay panel's width (px).</summary>
        public double DrawerWidth
        {
            get { return (double)GetValue(DrawerWidthProperty); }
            set { SetValue(DrawerWidthProperty, value); }
        }

        private static void OnHostContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            // Content presenters pick the new value up through their bindings;
            // nothing to push manually.
        }

        private static void OnIsOpenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((OptionsDrawer)d).SyncOpenState();
        }

        private static void OnHeaderTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var drawer = (OptionsDrawer)d;
            if (drawer.HeaderTextBlock != null)
            {
                drawer.HeaderTextBlock.Text = e.NewValue == null ? "OPTIONS" : (string)e.NewValue;
            }
        }

        private static void OnDrawerWidthChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var drawer = (OptionsDrawer)d;
            if (drawer.DrawerBorder != null)
            {
                drawer.DrawerBorder.Width = (double)e.NewValue;
            }
        }

        private void OnToggleClick(object sender, RoutedEventArgs e)
        {
            IsOpen = !IsOpen;
        }

        private void SyncOpenState()
        {
            // Guard: DP callbacks can fire during InitializeComponent before
            // the named parts exist (the R59b family of traps).
            if (DrawerBorder == null || DrawerToggle == null) return;
            DrawerBorder.Visibility = IsOpen ? Visibility.Visible : Visibility.Collapsed;
            DrawerToggle.IsChecked = IsOpen;
        }
    }
}
