using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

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

    private static Window Create(DialogKind kind, Window? owner)
    {
        (string titleKey, string messageKey, string acceptKey, string? dismissKey) = kind switch
        {
            DialogKind.Delete => ("DialogDeleteTitle", "Confirm", "DialogDeleteAction", "Cancel"),
            DialogKind.Discard => ("DialogDiscardTitle", "Discard", "DialogDiscardAction", "Cancel"),
            DialogKind.StationSetup => ("MyStation", "StationSetup", "DialogSetUpStation", "DialogLater"),
            _ => ("DialogErrorTitle", "StartupError", "Okay", null)
        };
        var accept = MakeButton(acceptKey);
        var dismiss = dismissKey is null ? accept : MakeButton(dismissKey);
        Button[] actions = dismiss == accept ? [accept] : [dismiss, accept];
        var dialog = CreateShell(titleKey, messageKey, owner, dismiss, actions);
        accept.Click += (_, _) => dialog.DialogResult = true;
        if (dismiss != accept) dismiss.Click += (_, _) => dialog.DialogResult = false;
        return dialog;
    }

    private static ExitChoice CreateAndShowExit(Window? owner)
    {
        var save = MakeButton("SaveAndExit");
        save.Name = "ExitSaveButton";
        var discard = MakeButton("ExitWithoutSaving");
        discard.Name = "ExitDiscardButton";
        var cancel = MakeButton("Cancel");
        cancel.Name = "ExitCancelButton";

        var dialog = CreateShell("UnsavedQso", "UnsavedQsoExit", owner, cancel, cancel, discard, save);
        var choice = ExitChoice.Cancel;
        save.Click += (_, _) => { choice = ExitChoice.Save; dialog.DialogResult = true; };
        discard.Click += (_, _) => { choice = ExitChoice.Discard; dialog.DialogResult = true; };
        cancel.Click += (_, _) => dialog.DialogResult = false;
        return dialog.ShowDialog() == true ? choice : ExitChoice.Cancel;
    }

    private static Button MakeButton(string key) => new()
    {
        Content = Localization.Text(key), Cursor = Cursors.Hand,
        MinHeight = 32, Padding = new Thickness(12, 4, 12, 4),
        HorizontalContentAlignment = HorizontalAlignment.Center
    };

    private static Window CreateShell(string titleKey, string messageKey, Window? owner, Button initial, params Button[] actions)
    {
        var available = DesktopPlacement.DialogCapacity(owner);
        var layout = new DockPanel();
        var surface = new Border
        {
            BorderThickness = new Thickness(1), Padding = new Thickness(16, 8, 16, 14),
            Child = layout
        };
        surface.SetResourceReference(Border.BackgroundProperty, "WindowBackgroundBrush");
        surface.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        var dialog = new Window
        {
            Title = Localization.Text(titleKey), Owner = owner,
            // The shared Window style imposes shell-sized minimums.
            MinWidth = 0, MinHeight = 0,
            MaxWidth = Math.Min(480, available.Width), MaxHeight = available.Height,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            WindowStyle = WindowStyle.None, AllowsTransparency = false, Content = surface,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            FontFamily = new FontFamily("Segoe UI, Sylfaen"),
            Language = XmlLanguage.GetLanguage(Localization.Culture.IetfLanguageTag),
            UseLayoutRounding = true
        };
        dialog.SetResourceReference(Control.BackgroundProperty, "WindowBackgroundBrush");
        dialog.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");
        layout.Resources[typeof(Button)] = Application.Current.FindResource("DialogActionButton");
        KeyboardNavigation.SetTabNavigation(layout, KeyboardNavigationMode.Cycle);

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new TextBlock
        {
            Text = dialog.Title, FontSize = 16, FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0)
        };
        title.MouseLeftButtonDown += (_, args) =>
        {
            if (args.LeftButton == MouseButtonState.Pressed) dialog.DragMove();
        };
        header.Children.Add(title);
        var close = new Button
        {
            Content = "×", FontSize = 18, Width = 28, Height = 28, Padding = new Thickness(0),
            Focusable = false, ToolTip = Localization.Text("Close"), VerticalAlignment = VerticalAlignment.Top
        };
        AutomationProperties.SetName(close, Localization.Text("Close"));
        AutomationProperties.SetAutomationId(close, "TitleBarCloseButton");
        close.Click += (_, _) => dialog.DialogResult = false;
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);

        var body = new ScrollViewer
        {
            Margin = new Thickness(0, 8, 0, 12),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new TextBlock { Text = Localization.Text(messageKey), TextWrapping = TextWrapping.Wrap }
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var button in actions)
        {
            if (buttons.Children.Count != 0) button.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(button);
        }
        var footer = new ScrollViewer
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false, Content = buttons
        };
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);
        layout.Children.Add(body);

        initial.IsCancel = initial.IsDefault = true;
        dialog.Loaded += (_, _) => initial.Focus();
        dialog.ContentRendered += (_, _) => DesktopPlacement.CenterDialog(dialog, owner);
        return dialog;
    }
}
