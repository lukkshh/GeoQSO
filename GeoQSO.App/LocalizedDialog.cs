using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Controls;
using Button = System.Windows.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;

namespace GeoQSO.App;

internal enum DialogKind { Delete, Discard, StationSetup, StartupError }
internal enum ExitChoice { Cancel, Save, Discard }

internal static class LocalizedDialog
{
    private static readonly HashSet<Window> ActiveOwners = [];
    private static bool ownerlessDialog;

    public static bool Show(DialogKind kind, Window? owner = null) =>
        ShowOwned(owner, false, parent => Create(kind, parent).ShowDialog() == true);

    public static ExitChoice ShowExit(Window owner) =>
        ShowOwned(owner, ExitChoice.Cancel, CreateAndShowExit);

    private static T ShowOwned<T>(Window? owner, T canceled, Func<Window?, T> show)
    {
        owner ??= Application.Current.MainWindow is { IsVisible: true } main ? main : null;
        if (owner is null ? ownerlessDialog : !ActiveOwners.Add(owner)) return canceled;
        if (owner is null) ownerlessDialog = true;
        var previousFocus = Keyboard.FocusedElement;
        try
        {
            return show(owner);
        }
        finally
        {
            if (owner is null) ownerlessDialog = false;
            else
            {
                ActiveOwners.Remove(owner);
                _ = owner.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                {
                    if (owner.IsActive && previousFocus is UIElement { IsVisible: true, IsEnabled: true } target &&
                        Window.GetWindow(target) == owner && Keyboard.FocusedElement is not UIElement { IsVisible: true })
                        target.Focus();
                });
            }
        }
    }

    internal static FluentWindow Create(DialogKind kind, Window? owner)
    {
        var (titleKey, messageKey, acceptKey, dismissKey, destructive) = kind switch
        {
            DialogKind.Delete => ("DialogDeleteTitle", "Confirm", "DialogDeleteAction", "Cancel", true),
            DialogKind.Discard => ("DialogDiscardTitle", "Discard", "DialogDiscardAction", "Cancel", true),
            DialogKind.StationSetup => ("MyStation", "StationSetup", "Yes", "No", false),
            _ => ("DialogErrorTitle", "StartupError", "Okay", "", false)
        };
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var accept = MakeButton(acceptKey);
        accept.IsDefault = !destructive;
        accept.IsCancel = dismissKey.Length == 0;
        buttons.Children.Add(accept);
        var initial = accept;
        if (dismissKey.Length > 0)
        {
            var dismiss = MakeButton(dismissKey);
            dismiss.IsCancel = true;
            dismiss.IsDefault = destructive;
            dismiss.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(dismiss);
            initial = dismiss;
        }
        if (destructive)
        {
            accept.FontWeight = FontWeights.SemiBold;
            accept.SetResourceReference(Control.BorderBrushProperty, "PrimaryTextBrush");
        }
        var dialog = CreateShell(titleKey, messageKey, owner, buttons, initial);
        accept.Click += (_, _) => dialog.DialogResult = true;
        if (initial != accept) initial.Click += (_, _) => dialog.DialogResult = false;
        return dialog;
    }

    private static ExitChoice CreateAndShowExit(Window? owner)
    {
        var actions = new StackPanel();
        var save = MakeButton("SaveAndExit");
        save.Name = "ExitSaveButton";
        save.FontWeight = FontWeights.SemiBold;
        save.SetResourceReference(Control.BackgroundProperty, "PrimaryActionBrush");
        save.SetResourceReference(Control.ForegroundProperty, "AccentForegroundBrush");
        var discard = MakeButton("ExitWithoutSaving");
        discard.Name = "ExitDiscardButton";
        var cancel = MakeButton("Cancel");
        cancel.Name = "ExitCancelButton";
        cancel.IsCancel = cancel.IsDefault = true;
        foreach (var button in new[] { save, discard, cancel })
        {
            button.Margin = new Thickness(0, 4, 0, 0);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            actions.Children.Add(button);
        }
        var dialog = CreateShell("UnsavedQso", "UnsavedQsoExit", owner, actions, cancel);
        var choice = ExitChoice.Cancel;
        save.Click += (_, _) => { choice = ExitChoice.Save; dialog.DialogResult = true; };
        discard.Click += (_, _) => { choice = ExitChoice.Discard; dialog.DialogResult = true; };
        cancel.Click += (_, _) => dialog.DialogResult = false;
        return dialog.ShowDialog() == true ? choice : ExitChoice.Cancel;
    }

    private static Button MakeButton(string key) => new()
    {
        Content = Localization.Text(key), Cursor = Cursors.Hand,
        MinWidth = 80, MinHeight = 32, Padding = new Thickness(10, 4, 10, 4),
        ContentTemplate = (DataTemplate)Application.Current.FindResource("DialogButtonText")
    };

    private static FluentWindow CreateShell(string titleKey, string messageKey, Window? owner, Panel buttons, Button initial)
    {
        var available = DesktopPlacement.DialogCapacity(owner);
        var maxWidth = Math.Min(420, available.Width);
        var layout = new DockPanel();
        var dialog = new FluentWindow
        {
            Title = Localization.Text(titleKey),
            Owner = owner, MinWidth = Math.Min(264, maxWidth), MinHeight = 0, MaxWidth = maxWidth,
            MaxHeight = available.Height, SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            ExtendsContentIntoTitleBar = true, Content = layout,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            FontFamily = new FontFamily("Segoe UI, Sylfaen"),
            Language = XmlLanguage.GetLanguage(Localization.Culture.IetfLanguageTag),
            UseLayoutRounding = true
        };
        dialog.SetResourceReference(Control.BackgroundProperty, "WindowBackgroundBrush");
        dialog.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");
        layout.SetResourceReference(Panel.BackgroundProperty, "WindowBackgroundBrush");
        KeyboardNavigation.SetTabNavigation(layout, KeyboardNavigationMode.Cycle);
        var title = new TitleBar { Title = dialog.Title, ShowMaximize = false, ShowMinimize = false };
        WindowChromeLabels.Attach(title);
        DockPanel.SetDock(title, Dock.Top);
        layout.Children.Add(title);

        buttons.Margin = new Thickness(16, 0, 16, 12);
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(buttons);
        var message = new TextBlock
        {
            Text = Localization.Text(messageKey), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 10, 16, 12)
        };
        message.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryTextBrush");
        layout.Children.Add(new System.Windows.Controls.ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = message
        });
        dialog.Loaded += (_, _) => initial.Focus();
        dialog.ContentRendered += (_, _) => DesktopPlacement.CenterDialog(dialog, owner);
        return dialog;
    }
}
