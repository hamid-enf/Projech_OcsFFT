// =====================================================================
// ENF OcsFFT — App / Controls / DetachableHost.xaml.cs
// ---------------------------------------------------------------------------
// Stage 7.0: tear a chart out into its own resizable window and dock it
// back. The docked/floating state machine is Core DetachModel (guarded
// transitions, never thrown); this file is the window choreography. A
// visual can only have ONE parent, so detaching removes the content from
// the slot before handing it to the floating window — and redocking takes
// it back the same way.
//
// R180 (the micro-closures): CROSS-SESSION PERSISTENCE. A host with a
// HostId remembers its layout in Core DockLayoutStore (layout.json, the
// AppPaths home): on load, a host that was floating re-floats at its
// saved bounds; every float/dock/move/resize writes the state back. The
// store is lenient by design — a corrupt layout never blocks startup.
// =====================================================================

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;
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
        private bool _restoring;

        /// <summary>R78: raised after the floating state changes (detach or redock).</summary>
        public event EventHandler FloatingChanged;

        /// <summary>R180: the stable identity for cross-session layout
        /// persistence (e.g. "fft/waveform"). An empty id (the default)
        /// disables persistence for this host.</summary>
        public string HostId { get; set; }

        public DetachableHost()
        {
            InitializeComponent();
            // WPF has no virtual OnLoaded to override (the WinForms habit
            // is a CS0115 here) - the house pattern is the event hook.
            Loaded += OnHostLoaded;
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

        private void OnHostLoaded(object sender, RoutedEventArgs e)
        {
            RestoreLayout();
        }

        /// <summary>R180: a host that was floating when the app closed
        /// re-floats at its saved bounds (once, at load).</summary>
        private void RestoreLayout()
        {
            if (_restoring || _state.IsFloating || string.IsNullOrEmpty(HostId)
                || HostContent == null)
            {
                return;
            }
            Dictionary<string, DockLayoutEntry> layout =
                DockLayoutStore.Load(AppPaths.LayoutFile());
            DockLayoutEntry entry;
            if (!layout.TryGetValue(HostId, out entry) || !entry.Floating)
            {
                return;
            }
            _restoring = true;
            try
            {
                OnDetach(null, null);
                if (_floating != null)
                {
                    // R181: a saved layout can reference a disconnected
                    // monitor - clamp into the CURRENT virtual screen
                    // before applying (Core ScreenMath, mirror-pinned).
                    ScreenRect clamped = ScreenMath.ClampToScreen(
                        new ScreenRect(entry.Left, entry.Top, entry.Width, entry.Height),
                        new ScreenRect(SystemParameters.VirtualScreenLeft,
                            SystemParameters.VirtualScreenTop,
                            SystemParameters.VirtualScreenWidth,
                            SystemParameters.VirtualScreenHeight),
                        280.0, 200.0);
                    // Manual: CenterOwner would override the saved bounds
                    _floating.WindowStartupLocation = WindowStartupLocation.Manual;
                    _floating.Left = clamped.Left;
                    _floating.Top = clamped.Top;
                    _floating.Width = clamped.Width;
                    _floating.Height = clamped.Height;
                    PersistLayout();
                }
            }
            finally
            {
                _restoring = false;
            }
        }

        /// <summary>R180: write this host's current layout (floating +
        /// bounds, or docked) to layout.json.</summary>
        private void PersistLayout()
        {
            if (string.IsNullOrEmpty(HostId)) return;
            try
            {
                string path = AppPaths.LayoutFile();
                Dictionary<string, DockLayoutEntry> layout = DockLayoutStore.Load(path);
                if (_floating != null && _state.IsFloating)
                {
                    layout[HostId] = new DockLayoutEntry
                    {
                        Floating = true,
                        Left = _floating.Left,
                        Top = _floating.Top,
                        Width = _floating.ActualWidth,
                        Height = _floating.ActualHeight
                    };
                }
                else
                {
                    layout[HostId] = new DockLayoutEntry { Floating = false };
                }
                DockLayoutStore.Save(path, layout);
            }
            catch
            {
                // a layout write must never take the UI down (a read-only
                // disk, a locked file - the layout is regenerable state)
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
            floating.LocationChanged += delegate { PersistLayout(); };
            floating.SizeChanged += delegate { PersistLayout(); };
            _floating = floating;
            _state.Detach();
            if (FloatingChanged != null) FloatingChanged(this, EventArgs.Empty);
            DetachButton.Visibility = Visibility.Collapsed;
            DetachedHint.Visibility = Visibility.Visible;
            floating.Show();
            PersistLayout();
        }

        /// <summary>R181: dock back programmatically. The persistence-mode
        /// rule uses it (the phosphor swap needs the main window, so a
        /// floating waveform comes home instead of blanking its window).
        /// Closing the floating window performs the dock - the same path
        /// as the user's close button.</summary>
        public void Redock()
        {
            if (!IsFloating) return;
            Window window = _floating;
            if (window != null)
            {
                window.Close();          // OnFloatingClosing performs the dock
                return;
            }
            OnFloatingClosing(this, new CancelEventArgs());
        }

        private void OnFloatingClosing(object sender, CancelEventArgs e)
        {
            _state.Dock();
            if (FloatingChanged != null) FloatingChanged(this, EventArgs.Empty);
            PersistLayout();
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
