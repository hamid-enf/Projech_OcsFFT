using System.Windows;

namespace Enf.OcsFFT.App.Dialogs
{
    /// <summary>Tiny labelled text prompt used for renames.</summary>
    public partial class InputDialog : Window
    {
        public InputDialog(string title, string prompt, string initial = "")
        {
            InitializeComponent();
            Title = string.IsNullOrEmpty(title) ? "Input" : title;
            PromptText.Text = prompt ?? "";
            ValueBox.Text = initial ?? "";
            Loaded += (s, e) => { ValueBox.Focus(); ValueBox.SelectAll(); };
        }

        public string Value
        {
            get { return ValueBox.Text; }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
