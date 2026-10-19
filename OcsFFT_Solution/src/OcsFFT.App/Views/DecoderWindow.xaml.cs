using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>R117 (his bench verdict: «هر دیکودری پنجره خودش رو داشته
    /// باشه» — every decoder its own window): the per-instance window the
    /// crowded measurement/decode dock never had. ONE window exists per
    /// decoder instance (the LogicAnalyzerWindow keys them by the
    /// instance object); the X button HIDES it — the decoder stays in
    /// the stack and keeps decoding (the D-3 always-on law) — and only
    /// removing the instance (or closing the analyzer) closes it for
    /// real (CloseForReal), so a hidden orphan can never hold the app
    /// open. The host feeds it (Refresh); it asks back through events
    /// (EditRequested / RedecodeRequested / RowActivated).</summary>
    public partial class DecoderWindow : Window
    {
        private bool _closeForReal;

        /// <summary>Edit settings in the analyzer (select + open editor).</summary>
        public event Action EditRequested;
        /// <summary>Re-run the decode stack.</summary>
        public event Action RedecodeRequested;
        /// <summary>A row was picked (its index into the rows last fed).</summary>
        public event Action<int> RowActivated;

        public DecoderWindow()
        {
            InitializeComponent();
            Closing += OnClosing;
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (_closeForReal) return;
            e.Cancel = true;   // X hides — the decoder keeps decoding
            Hide();
        }

        /// <summary>Really close (the instance was removed, or the
        /// analyzer is closing) — bypasses the hide-on-X law.</summary>
        public void CloseForReal()
        {
            _closeForReal = true;
            Close();
        }

        /// <summary>Feed the window its decoder's current face: the
        /// header (name + color chip), the pin summary, the status +
        /// measurements line, and its own decode rows.</summary>
        public void Refresh(string title, string header, string pinsLine,
            string statusLine, IEnumerable<LogicAnalyzerWindow.DecodeRowItem> rows, Color chip)
        {
            Title = title;
            HeaderText.Text = header;
            PinsText.Text = pinsLine ?? "";
            StatusText.Text = statusLine ?? "";
            var brush = new SolidColorBrush(chip);
            brush.Freeze();
            ChipDot.Fill = brush;
            RowList.Items.Clear();
            int count = 0;
            if (rows != null)
            {
                foreach (LogicAnalyzerWindow.DecodeRowItem row in rows)
                {
                    RowList.Items.Add(row);
                    count++;
                }
            }
            CountText.Text = count.ToString("N0",
                System.Globalization.CultureInfo.InvariantCulture) + " rows";
        }

        private void OnEdit(object sender, RoutedEventArgs e)
        {
            Action handler = EditRequested;
            if (handler != null) handler();
        }

        private void OnRedecode(object sender, RoutedEventArgs e)
        {
            Action handler = RedecodeRequested;
            if (handler != null) handler();
        }

        private void OnHide(object sender, RoutedEventArgs e)
        {
            Hide();
        }

        private void OnRowSelected(object sender, SelectionChangedEventArgs e)
        {
            int index = RowList.SelectedIndex;
            if (index < 0) return;
            Action<int> handler = RowActivated;
            if (handler != null) handler(index);
        }
    }
}
