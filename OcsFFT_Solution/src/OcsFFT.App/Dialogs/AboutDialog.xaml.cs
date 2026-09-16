using System.Reflection;
using System.Windows;
using Enf.OcsFFT.Licensing;

namespace Enf.OcsFFT.App.Dialogs
{
    public partial class AboutDialog : Window
    {
        public AboutDialog()
        {
            InitializeComponent();

            string version = "0.1.0";
            try
            {
                version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
            }
            catch
            {
            }
            VersionText.Text = version + " (Phase 1 — Serial Console)";

            LicenseInfo info = LicenseManager.Current;
            EditionText.Text = EditionFeatures.DisplayName(LicenseManager.CurrentEdition) +
                               (LicenseManager.DevUnlockAll ? " — development unlock active" : "") +
                               (string.IsNullOrEmpty(info.Customer) ? "" : " · " + info.Customer);
        }

        private void OnClose(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
