using System;
using System.Windows;

namespace ClipBox
{
    public partial class AppDialog : Window
    {
        private AppDialog(Window owner, string title, string message, string acceptText, bool showCancel, bool warning)
        {
            InitializeComponent();
            if (owner != null && !owner.IsVisible) owner = null;
            Owner = owner;
            Topmost = owner != null && owner.Topmost;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            DialogTitle.Text = title ?? "ClipBox";
            DialogMessage.Text = message ?? string.Empty;
            AcceptButton.Content = acceptText ?? "OK";
            CancelButton.Visibility = showCancel ? Visibility.Visible : Visibility.Collapsed;
            DialogIcon.Text = warning ? "\uE7BA" : "\uE946";
            DialogIcon.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty,
                warning ? "DialogIconWarning" : "DialogIconInfo");
            Native.RoundCorners(this);
        }

        public static bool ShowConfirm(Window owner, string title, string message, string acceptText)
        {
            var dialog = new AppDialog(owner, title, message, acceptText, true, true);
            return dialog.ShowDialog() == true;
        }

        public static void ShowError(Window owner, string title, string message)
        {
            var dialog = new AppDialog(owner, title, message, "Close", false, false);
            dialog.ShowDialog();
        }

        private void Accept_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
