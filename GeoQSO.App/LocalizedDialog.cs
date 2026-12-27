using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Wpf.Ui.Controls;

namespace GeoQSO.App;

internal static class LocalizedDialog
{
    public static bool Show(string messageKey, Window? owner = null, bool confirm = false)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var layout = new DockPanel();
        var dialog = new FluentWindow
        {
            Title = "GeoQSO", MinWidth = 240, MinHeight = 0,
            MaxWidth = Math.Clamp((owner?.ActualWidth > 0 ? owner.ActualWidth : SystemParameters.WorkArea.Width) - 36, 240, 380),
            MaxHeight = Math.Max(180, (owner?.ActualHeight > 0 ? owner.ActualHeight : SystemParameters.WorkArea.Height) - 36),
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            ExtendsContentIntoTitleBar = true, Content = layout,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            FontFamily = new FontFamily("Segoe UI, Sylfaen")
        };
        dialog.SetResourceReference(Control.BackgroundProperty, "WindowBackgroundBrush");
        dialog.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");
        if (owner is not null) dialog.Owner = owner;
        var title = new TitleBar { Title = "GeoQSO", ShowMaximize = false, ShowMinimize = false };
        DockPanel.SetDock(title, Dock.Top);
        layout.Children.Add(title);
        var content = new StackPanel { Margin = new Thickness(16, 10, 16, 12) };
        var message = new System.Windows.Controls.TextBlock
        {
            Text = Localization.Text(messageKey), TextWrapping = TextWrapping.Wrap
        };
        message.SetResourceReference(TextElement.ForegroundProperty, "PrimaryTextBrush");
        content.Children.Add(message);
        buttons.Margin = new Thickness(16, 0, 16, 12);
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(buttons);
        layout.Children.Add(new System.Windows.Controls.ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = content
        });
        var accept = new System.Windows.Controls.Button { Content = Localization.Text(confirm ? "Yes" : "Okay"), Cursor = System.Windows.Input.Cursors.Hand, MinWidth = 76 };
        accept.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(accept);
        if (confirm)
        {
            var decline = new System.Windows.Controls.Button
            {
                Content = Localization.Text("No"), IsCancel = true, Cursor = System.Windows.Input.Cursors.Hand, MinWidth = 76, Margin = new Thickness(8, 0, 0, 0)
            };
            buttons.Children.Add(decline);
            dialog.Loaded += (_, _) => decline.Focus();
        }
        return dialog.ShowDialog() == true;
    }
}
