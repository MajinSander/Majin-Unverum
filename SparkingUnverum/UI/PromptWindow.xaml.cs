using System;
using System.Windows;
using System.Windows.Input;

namespace SparkingUnverum.UI
{
    // Asks for a name, the check returns an error text or null when the name is fine
    public partial class PromptWindow : Window
    {
        private readonly Func<string, string> check;
        private readonly bool allowEmpty;
        public string Result { get; private set; }

        // label and hint replace "Name" and add a line under the box, allowEmpty lets the check decide what empty means
        public PromptWindow(string title, string text, Func<string, string> check, string label = null, string hint = null, bool allowEmpty = false)
        {
            InitializeComponent();
            WindowHelper.CenterOnMain(this);
            Title = title;
            this.check = check;
            this.allowEmpty = allowEmpty;
            if (label != null)
                LabelText.Text = label;
            if (hint != null)
            {
                HintText.Text = hint;
                HintText.Visibility = Visibility.Visible;
            }
            NameBox.Text = text ?? string.Empty;
            NameBox.SelectAll();
        }

        private void Confirm()
        {
            var text = NameBox.Text.Trim();
            var error = string.IsNullOrWhiteSpace(text) && !allowEmpty ? Loc.T("Edit.Empty") : check?.Invoke(text);
            if (error != null)
            {
                ErrorText.Text = error;
                ErrorText.Visibility = Visibility.Visible;
                return;
            }
            Result = text;
            DialogResult = true;
        }

        private void NameBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Return)
                Confirm();
        }
        private void Confirm_Click(object sender, RoutedEventArgs e) => Confirm();
        private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
