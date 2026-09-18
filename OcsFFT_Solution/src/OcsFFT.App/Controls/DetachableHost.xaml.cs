// =====================================================================
// ENF OcsFFT — App / Controls / DetachableHost.xaml.cs
// ---------------------------------------------------------------------------
// Stage 7.0: tear a chart out into its own resizable window and dock it
// back. The docked/floating state machine is Core DetachModel (guarded
// transitions, never thrown); this file is the window choreography. A
// visual can only have ONE parent, so detaching removes the content from
// the slot before handing it to the floating window — and redocking takes
// it back the same way.
// =====================================================================

using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Ui;

namespace Enf.OcsFFT.App.Controls
{
    public partial class DetachableHost : UserControl
    {
        public static readonly DependencyProperty HostContentProperty = DependencyProperty.Register(
            "HostContent", typeof(object), typeof(DetachableHost),
            new PropertyMetadata(null, OnHostContentChanged));

        public static readonly DependencyProperty WindowTitleProperty = DependencyProperty.Register(
            "WindowTitle", typeof(string), typeof(DetachableHost), new PropertyMetadata("Chart"));

        private readonly DetachModel _state = new DetachModel();
        private Window _floating;

        /// <summary>R78: raised after the floating state changes (detach or redock).</summary>
        public event EventHandler FloatingChanged;

        public DetachableHost()
        {
            InitializeComponent();
        }

        /// <summary>The hosted content (the chart) — docked or floating.</summary>
        public object HostContent
        {
            get { return GetValue(HostContentProperty); }
            set { SetValue(HostContentProperty, value); }
        }

        /// <summary>Title of the floating window.</summary>
        public string WindowTitle
        {
            get { return (string)GetValue(WindowTitleProperty); }
            set { SetValue(WindowTitleProperty, value); }
        }

        /// <summary>True while the content lives in its own window.</summary>
        public bool IsFloating
        {
            get { return _state.IsFloating; }
        }

        private static void OnHostContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var host = (DetachableHost)d;
            if (host._state.IsFloating) return;   // the floating window keeps the old content
            if (host.HostSlot != null)
            {
                host.HostSlot.Content = e.NewValue;
            }
        }

        private void OnDetach(object sender, RoutedEventArgs e)
        {
            if (_state.IsFloating || HostContent == null) return;
            var owner = Window.GetWindow(this);

            HostSlot.Content = null;              // one parent at a time
            var floating = new Window
            {
                Title = string.IsNullOrEmpty(WindowTitle) ? "Chart" : WindowTitle,
                Owner = owner,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = Math.Max(560, ActualWidth),
                Height = Math.Max(400, ActualHeight),
                Content = HostContent,
                Style = TryFindResource("WindowStyle") as Style
            };
            floating.Closing += OnFloatingClosing;
            _floating = floating;
            _state.Detach();
            if (FloatingChanged != null) FloatingChanged(this, EventArgs.Empty);
            DetachButton.Visibility = Visibility.Collapsed;
            DetachedHint.Visibility = Visibility.Visible;
            floating.Show();
        }

        private void OnFloatingClosing(object sender, CancelEventArgs e)
        {
            _state.Dock();
            if (FloatingChanged != null) FloatingChanged(this, EventArgs.Empty);
            if (_floating != null)
            {
                _floating.Content = null;         // release before re-parenting
                _floating = null;
            }
            // The owner may itself be closing (owned windows close with it):
            // only re-dock into a live tree.
            if (IsLoaded && HostSlot != null)
            {
                HostSlot.Content = HostContent;
                DetachButton.Visibility = Visibility.Visible;
                DetachedHint.Visibility = Visibility.Collapsed;
            }
        }
    }
}
