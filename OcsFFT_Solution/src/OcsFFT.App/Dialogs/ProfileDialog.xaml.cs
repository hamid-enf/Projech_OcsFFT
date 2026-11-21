// =====================================================================
// ENF OcsFFT — App / Dialogs / ProfileDialog.xaml.cs
// ---------------------------------------------------------------------------
// Profile manager: create / rename / duplicate / delete / activate.
// Ported from serial_console/ui/dialogs/profile_dialog.py.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Licensing;

namespace Enf.OcsFFT.App.Dialogs
{
    /// <summary>Row view-model for the list box (properties — WPF binds to properties, not fields).</summary>
    public sealed class ProfileRow
    {
        public Profile Profile { get; set; }
        public string Name { get; set; }
        public string SubTitle { get; set; }

        public override string ToString()
        {
            return Name ?? "";
        }
    }

    public partial class ProfileDialog : Window
    {
        private readonly ProfileManager _manager;

        public ProfileDialog(Window owner, ProfileManager manager)
        {
            InitializeComponent();
            Owner = owner;
            _manager = manager;
            Rebuild();
        }

        private void Rebuild()
        {
            ProfileList.Items.Clear();
            foreach (Profile profile in _manager.Profiles)
            {
                var row = new ProfileRow
                {
                    Profile = profile,
                    Name = (profile.Id == _manager.ActiveProfileId ? "● " : "") + profile.Name,
                    SubTitle = profile.Buttons.Count + " buttons · " + profile.History.Count + " history entries"
                };
                ProfileList.Items.Add(row);
                if (profile.Id == _manager.ActiveProfileId)
                {
                    ProfileList.SelectedItem = row;
                }
            }
        }

        private ProfileRow SelectedRow
        {
            get { return ProfileList.SelectedItem as ProfileRow; }
        }

        // ------------------------------------------------------------------
        private void OnNew(object sender, RoutedEventArgs e)
        {
            if (!LicenseManager.IsFeatureEnabled(FeatureId.SerialProfiles) &&
                _manager.Profiles.Count >= FreeLimits.Profiles)
            {
                MessageBox.Show(this,
                    "This edition holds up to " + FreeLimits.Profiles + " profiles. " +
                    "ENF Instrument Studio PRO removes the limit (development builds are unlocked).",
                    "ENF Instrument Studio edition", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dialog = new InputDialog("New profile", "Profile name:", "New Profile") { Owner = this };
            if (dialog.ShowDialog() == true)
            {
                string name = dialog.Value.Trim();
                if (name.Length == 0)
                {
                    MessageBox.Show(this, "Profile name cannot be empty.", "New profile",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                Profile profile = _manager.Add(name);
                SwitchViaOwner(profile.Id);
                Rebuild();
            }
        }

        private void OnRename(object sender, RoutedEventArgs e)
        {
            ProfileRow row = SelectedRow;
            if (row == null) return;

            var dialog = new InputDialog("Rename profile", "Profile name:", row.Profile.Name) { Owner = this };
            if (dialog.ShowDialog() == true)
            {
                string name = dialog.Value.Trim();
                if (name.Length == 0)
                {
                    MessageBox.Show(this, "Profile name cannot be empty.", "Rename",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (name.Length > Profile.MaxNameLength) name = name.Substring(0, Profile.MaxNameLength);
                row.Profile.Name = name;
                _manager.RaiseChanged();
                Rebuild();
            }
        }

        private void OnDuplicate(object sender, RoutedEventArgs e)
        {
            ProfileRow row = SelectedRow;
            if (row == null) return;

            if (!LicenseManager.IsFeatureEnabled(FeatureId.SerialProfiles) &&
                _manager.Profiles.Count >= FreeLimits.Profiles)
            {
                MessageBox.Show(this,
                    "This edition holds up to " + FreeLimits.Profiles + " profiles. " +
                    "ENF Instrument Studio PRO removes the limit (development builds are unlocked).",
                    "ENF Instrument Studio edition", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            Profile clone = row.Profile.Duplicate();
            _manager.Add(clone);
            Rebuild();
        }

        private void OnDelete(object sender, RoutedEventArgs e)
        {
            ProfileRow row = SelectedRow;
            if (row == null) return;
            if (_manager.Profiles.Count <= 1)
            {
                MessageBox.Show(this, "At least one profile must remain.", "Delete",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var result = MessageBox.Show(this,
                "Delete profile \"" + row.Profile.Name + "\" with all its command buttons?",
                "Delete", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;

            _manager.Remove(row.Profile.Id);
            Rebuild();
        }

        private void OnSetActive(object sender, RoutedEventArgs e)
        {
            ProfileRow row = SelectedRow;
            if (row == null) return;
            SwitchViaOwner(row.Profile.Id);
            Rebuild();
        }

        /// <summary>
        /// Activate a profile through the owner MainWindow so the previous
        /// profile's send history is persisted before the switch (falls back
        /// to a plain SetActive when opened without an owner window).
        /// </summary>
        private void SwitchViaOwner(string profileId)
        {
            var mainWindow = Owner as MainWindow;
            if (mainWindow != null)
            {
                mainWindow.SwitchProfile(profileId);
            }
            else
            {
                _manager.SetActive(profileId);
            }
        }

        private void OnListDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OnSetActive(sender, e);
        }

        private void OnClose(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
