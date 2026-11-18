using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Enf.OcsFFT.App.Dialogs
{
    public sealed class PaletteItem
    {
        public string Title;
        public string Tag;
        public string ActionKey;
        public override string ToString() { return "[" + Tag + "] " + Title; }
    }

    public partial class CommandPaletteDialog : Window
    {
        private readonly List<PaletteItem> _allItems = new List<PaletteItem>();
        public string SelectedActionKey { get; private set; }

        public CommandPaletteDialog()
        {
            InitializeComponent();
            SeedCatalog();
            RefreshList("");
            Loaded += delegate { QueryBox.Focus(); };
        }

        private void SeedCatalog()
        {
            _allItems.Add(new PaletteItem { Tag = "DSP · K-12..PhD", Title = "DSP Lab (Circuits, SPICE, NE555, GUM, CISPR32, Control, IEEE 1241)", ActionKey = "dsp" });
            _allItems.Add(new PaletteItem { Tag = "RF · Diploma..6G", Title = "RF & Microwave Lab (Smith, TDR, PA/Mixer, LNA, 5G NR, RIS/ISAC)", ActionKey = "rf" });
            _allItems.Add(new PaletteItem { Tag = "Robotics · K-12..PhD", Title = "Robotics & Mechatronics Lab (6-DOF IK, BLDC-FOC, Stewart, ISO 15066)", ActionKey = "robotics" });
            _allItems.Add(new PaletteItem { Tag = "Bench", Title = "Oscilloscope — Live Analog CH1..CH4", ActionKey = "scope" });
            _allItems.Add(new PaletteItem { Tag = "Bench", Title = "FFT Spectrum Analyzer & EMC Masks", ActionKey = "fft" });
            _allItems.Add(new PaletteItem { Tag = "Bench", Title = "Signal Lab — Arbitrary & Modulated Generator", ActionKey = "siglab" });
            _allItems.Add(new PaletteItem { Tag = "Hub", Title = "Lab Expansion Hub (Power, Health, AI, Visual Pipeline)", ActionKey = "hub" });
        }

        private void RefreshList(string q)
        {
            ResultsList.Items.Clear();
            string query = (q ?? "").Trim();
            for (int i = 0; i < _allItems.Count; i++)
            {
                PaletteItem item = _allItems[i];
                if (query.Length == 0 || item.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    ResultsList.Items.Add(item);
            }
            if (ResultsList.Items.Count > 0) ResultsList.SelectedIndex = 0;
        }

        private void OnQueryChanged(object sender, TextChangedEventArgs e)
        {
            RefreshList(QueryBox.Text);
        }

        private void OnQueryKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Down && ResultsList.SelectedIndex + 1 < ResultsList.Items.Count)
                ResultsList.SelectedIndex++;
            else if (e.Key == Key.Up && ResultsList.SelectedIndex > 0)
                ResultsList.SelectedIndex--;
        }

        private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
        {
            AcceptSelection();
        }

        private void OnOpenClick(object sender, RoutedEventArgs e)
        {
            AcceptSelection();
        }

        private void AcceptSelection()
        {
            var item = ResultsList.SelectedItem as PaletteItem;
            if (item != null)
            {
                SelectedActionKey = item.ActionKey;
                DialogResult = true;
            }
        }
    }
}
