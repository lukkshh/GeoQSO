using System.ComponentModel;
using System.Windows.Controls.Primitives;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using GeoQSO.Core;
using Wpf.Ui.Controls;

namespace GeoQSO.App;

public partial class MainWindow : Window
{
    private readonly WorldMapView worldMap;
    private readonly LogbookViewModel viewModel;
    private System.Windows.Controls.ContentControl? mapHost;
    private System.Windows.Controls.ContentControl? editorHost;
    private WindowState stateBeforeFullMap;
    private bool compactDashboard;
    private bool synchronizingSelection;
    private bool showCompactMap;
    private bool closingSaved;
    private bool savingDesktop;
    private UIElement? sidebarPreviousFocus;
    public MainWindow(LogbookViewModel model)
    {
        InitializeComponent();
        foreach (var picker in new[] { DashboardFrom, DashboardTo, LogFrom, LogTo, WorldMapFrom, WorldMapTo })
            WindowChromeLabels.Attach(picker, () => model.StatusKey = "InvalidFilterDate");
        viewModel = model;
        worldMap = new WorldMapView(model);
        editorHost = EditorStandaloneHost;
        DataContext = model;
        ApplySplit();
        RestoreColumns(DashboardGrid);
        RestoreColumns(LogbookGrid);
        RestoreColumns(HistoryGrid);
        SourceInitialized += (_, _) => DesktopPlacement.Restore(this, model.Desktop);
        SizeChanged += (_, _) =>
        {
            UpdateMaximizedInset();
            AdaptDashboard();
        };
        StateChanged += (_, _) => UpdateMaximizedInset();
        LocationChanged += (_, _) => UpdateMaximizedInset();
        DpiChanged += (_, _) => UpdateMaximizedInset();
        SharedEditor.SizeChanged += (_, args) =>
            EditorFields.Columns = args.NewSize.Width >= 675 ? 3 : args.NewSize.Width >= 390 ? 2 : 1;
        SettingsContent.SizeChanged += (_, args) =>
        {
            foreach (var grid in SettingsContent.Children.OfType<UniformGrid>())
            {
                var limit = Equals(grid.Tag, "ResponsiveSettingsPair") ? 2 : 3;
                grid.Columns = Math.Min(limit, args.NewSize.Width >= 710 ? 3 : args.NewSize.Width >= 480 ? 2 : 1);
            }
        };
        model.PropertyChanged += ChangeDashboardLayout;
        model.FocusMapSearch += FocusWorldMapSearch;
        model.ReadDirectorySecret = () => DirectorySecret.Password;
        model.ClearDirectorySecret = DirectorySecret.Clear;
        Language = XmlLanguage.GetLanguage(Localization.Culture.IetfLanguageTag);
        model.ConfirmDiscard = () => LocalizedDialog.Show(DialogKind.Discard, this);
        model.ConfirmDelete = () => LocalizedDialog.Show(DialogKind.Delete, this);
        model.FocusCallsign += () => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            if (model.Page == 0 && compactDashboard && showCompactMap)
            {
                showCompactMap = false;
                ApplyDashboardPane();
            }
            FieldCallsign.Focus();
        }));
        model.FocusSearch += () => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var field = model.Page == 2 ? LogSearch : DashboardSearch;
            field.Focus();
            field.SelectAll();
        }));
        Closing += SaveBeforeClosing;
        PreviewKeyDown += (_, args) =>
        {
            if (CanHandleEscape(args) && (model.IsMeasuring || model.Selected is not null || args.IsRepeat))
            {
                args.Handled = true;
                if (model.IsMeasuring) model.StopMeasuring();
                else model.ClearMapSelectionCommand.Execute(null);
                return;
            }
            if (args.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control || !model.FindCommand.CanExecute(null))
                return;
            args.Handled = true;
            model.FindCommand.Execute(null);
        };
        KeyDown += (_, args) =>
        {
            if (!CanHandleEscape(args) || !model.CancelCommand.CanExecute(null)) return;
            args.Handled = true;
            model.CancelCommand.Execute(null);
        };
        model.HasInputErrors = () => HasErrors(EditorPanel);
        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        clock.Tick += (_, _) => model.Tick();
        Loaded += async (_, _) =>
        {
            Navigation.SetCurrentValue(System.Windows.Controls.TabControl.SelectedIndexProperty, Math.Max(0, model.Page));
            clock.Start();
            AdaptDashboard();
            await SyncLayoutAsync();
            if (model.ShowStationSetup)
                await model.DismissSetupAsync(LocalizedDialog.Show(DialogKind.StationSetup, this));
        };
        Closed += (_, _) =>
        {
            model.PropertyChanged -= ChangeDashboardLayout;
            model.FocusMapSearch -= FocusWorldMapSearch;
            worldMap.Dispose();
            clock.Stop();
        };
    }

    private void FocusWorldMapSearch() => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
        new Action(() => { WorldMapSearch.Focus(); WorldMapSearch.SelectAll(); }));

    private void SaveMapLayout(object sender, DragCompletedEventArgs e)
    {
        var upper = DashboardMapRow.ActualHeight;
        var lower = DashboardLogRow.ActualHeight;
        if (upper + lower <= 0) return;
        var widths = DashboardEditorColumn.ActualWidth + DashboardMapColumn.ActualWidth;
        var editor = !compactDashboard && widths > 0 ? DashboardEditorColumn.ActualWidth / widths : viewModel.Desktop.EditorShare;
        viewModel.RememberSplit(editor, upper / (upper + lower));
    }

    private void ApplySplit()
    {
        var editor = Math.Clamp(viewModel.Desktop.EditorShare, .22, .75);
        var height = Math.Clamp(viewModel.Desktop.UpperShare, .35, .8);
        DashboardEditorColumn.Width = new GridLength(editor, GridUnitType.Star);
        DashboardMapColumn.Width = new GridLength(1 - editor, GridUnitType.Star);
        DashboardMapRow.Height = new GridLength(height, GridUnitType.Star);
        DashboardLogRow.Height = new GridLength(1 - height, GridUnitType.Star);
    }

    private void AdaptDashboard()
    {
        viewModel.SetNarrowSidebar(ActualWidth < 820);
        var narrow = ActualWidth - viewModel.SidebarWidth.Value < 650;
        var shortWindow = ActualHeight < 510;
        DashboardHeading.Visibility = shortWindow ? Visibility.Collapsed : Visibility.Visible;
        DashboardClocks.Visibility = shortWindow ? Visibility.Collapsed : Visibility.Visible;
        if (!shortWindow || CompactFilters.Visibility != Visibility.Visible)
            DashboardFilterFields.Visibility = shortWindow ? Visibility.Collapsed : Visibility.Visible;
        CompactFilters.Visibility = shortWindow ? Visibility.Visible : Visibility.Collapsed;
        if (compactDashboard == narrow) return;
        compactDashboard = narrow;
        ApplyDashboardPane();
    }

    private void UpdateMaximizedInset()
    {
        // WindowChrome clips the native maximized frame to the work area. Keep content and
        // the bottom of the caption aligned inside the clipped frame.
        var inset = WindowState == WindowState.Maximized ? DesktopPlacement.MaximizedInset(this) : default;
        WindowContent.Margin = inset;
        WindowChrome.GetWindowChrome(this).CaptionHeight = 44 + inset.Top;
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void ToggleMaximized(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
            SystemCommands.RestoreWindow(this);
        else
            SystemCommands.MaximizeWindow(this);
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    private void ShowWindowMenu(object sender, RoutedEventArgs e)
    {
        var screen = WindowIcon.PointToScreen(new Point(0, WindowIcon.ActualHeight));
        var dpi = VisualTreeHelper.GetDpi(WindowIcon);
        SystemCommands.ShowSystemMenu(this, new Point(screen.X / dpi.DpiScaleX, screen.Y / dpi.DpiScaleY));
    }

    private void RememberSidebarFocus(object sender, MouseButtonEventArgs e) =>
        sidebarPreviousFocus = Keyboard.FocusedElement as UIElement;

    private void RestoreSidebarFocus(object sender, RoutedEventArgs e)
    {
        var previous = sidebarPreviousFocus;
        sidebarPreviousFocus = null;
        if (previous is not null)
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (previous.IsVisible && previous.IsEnabled) previous.Focus();
            }));
    }

    private void ToggleCompactFilters(object sender, RoutedEventArgs e) => DashboardFilterFields.Visibility =
        DashboardFilterFields.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

    private void ToggleCompactPane(object sender, RoutedEventArgs e)
    {
        showCompactMap = !showCompactMap;
        ApplyDashboardPane();
    }

    private void ApplyDashboardPane()
    {
        if (compactDashboard && !showCompactMap && mapHost == DashboardMapHost)
        {
            DashboardMapHost.Content = null;
            mapHost = null;
            _ = worldMap.SetVisibleAsync(false);
        }
        DashboardVerticalSplitter.Visibility = compactDashboard ? Visibility.Collapsed : Visibility.Visible;
        CompactPaneToggle.Visibility = compactDashboard ? Visibility.Visible : Visibility.Collapsed;
        CompactPaneToggle.SetResourceReference(System.Windows.Controls.Button.ContentProperty,
            showCompactMap ? "EditorPane" : "WorldMap");
        var fullPane = compactDashboard && showCompactMap;
        DashboardTools.Visibility = fullPane ? Visibility.Collapsed : Visibility.Visible;
        DashboardResults.Visibility = fullPane ? Visibility.Collapsed : Visibility.Visible;
        DashboardHorizontalSplitter.Visibility = fullPane ? Visibility.Collapsed : Visibility.Visible;
        DashboardSplitRow.Height = new GridLength(fullPane ? 0 : 5);
        DashboardLogRow.MinHeight = fullPane ? 0 : 55;
        if (fullPane)
        {
            DashboardMapRow.Height = new GridLength(1, GridUnitType.Star);
            DashboardLogRow.Height = new GridLength(0);
        }
        else
        {
            DashboardMapRow.Height = new GridLength(viewModel.Desktop.UpperShare, GridUnitType.Star);
            DashboardLogRow.Height = new GridLength(1 - viewModel.Desktop.UpperShare, GridUnitType.Star);
        }
        DashboardSplitColumn.Width = new GridLength(compactDashboard ? 0 : 5);
        DashboardEditorColumn.MinWidth = compactDashboard ? 0 : 300;
        DashboardMapColumn.MinWidth = compactDashboard ? 0 : 275;
        DashboardEditorHost.Visibility = compactDashboard && showCompactMap ? Visibility.Collapsed : Visibility.Visible;
        DashboardMapHost.Visibility = compactDashboard && !showCompactMap ? Visibility.Collapsed : Visibility.Visible;
        if (compactDashboard)
        {
            DashboardEditorColumn.Width = new GridLength(showCompactMap ? 0 : 1, GridUnitType.Star);
            DashboardMapColumn.Width = new GridLength(showCompactMap ? 1 : 0, GridUnitType.Star);
        }
        else ApplySplit();
        if (IsLoaded && viewModel.Page == 0 && (!compactDashboard || showCompactMap))
            _ = SyncLayoutAsync();
    }

    private void RestoreColumns(System.Windows.Controls.DataGrid grid)
    {
        if (!viewModel.Desktop.Columns.TryGetValue(grid.Name, out var saved)) return;
        foreach (var entry in saved.OrderBy(c => c.Order))
        {
            var column = grid.Columns.FirstOrDefault(c => c.SortMemberPath == entry.Field);
            if (column is null) continue;
            column.DisplayIndex = Math.Clamp(entry.Order, 0, grid.Columns.Count - 1);
            if (double.IsFinite(entry.Width) && entry.Width >= column.MinWidth)
                column.Width = new DataGridLength(Math.Min(entry.Width, 800));
        }
    }

    private async void SaveBeforeClosing(object? sender, CancelEventArgs args)
    {
        if (closingSaved) return;
        args.Cancel = true;
        if (savingDesktop || viewModel.Busy) return;
        savingDesktop = true;
        try
        {
            if (Keyboard.FocusedElement is System.Windows.Controls.TextBox field && EditorPanel.IsAncestorOf(field))
                field.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
            if (viewModel.HasPendingExit)
            {
                var choice = LocalizedDialog.ShowExit(this);
                if (choice == ExitChoice.Cancel) return;
                if (choice == ExitChoice.Save && !await viewModel.SaveForExitAsync())
                {
                    if (viewModel.FullMap) viewModel.ToggleFullMapCommand.Execute(null);
                    if (viewModel.Page is not (0 or 1)) viewModel.Page = 1;
                    return;
                }
            }
            await FinishClosingAsync();
        }
        finally { savingDesktop = false; }
    }

    private async Task FinishClosingAsync()
    {
        var columns = new[] { DashboardGrid, LogbookGrid, HistoryGrid }.ToDictionary(grid => grid.Name,
            grid => grid.Columns.Where(column => !string.IsNullOrEmpty(column.SortMemberPath))
                .Select(column => new GeoQSO.Core.DeskColumn(column.SortMemberPath, column.DisplayIndex,
                    column.Width.IsAbsolute ? column.Width.Value : 0)).ToArray());
        worldMap.FlushViewport();
        await viewModel.SaveDesktopAsync(DesktopPlacement.Read(this),
            WindowState == WindowState.Maximized && (!viewModel.FullMap || stateBeforeFullMap == WindowState.Maximized), columns);
        GeoTheme.DetachWindow();
        closingSaved = true;
        _ = Dispatcher.BeginInvoke(new Action(Close));
    }

    private async void ChangeDashboardLayout(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LogbookViewModel.Selected))
            SynchronizeSelection();
        if (e.PropertyName is nameof(LogbookViewModel.Rows) or nameof(LogbookViewModel.DashboardRows) or nameof(LogbookViewModel.Page))
            _ = Dispatcher.BeginInvoke(DispatcherPriority.DataBind, new Action(SynchronizeSelection));
        if (e.PropertyName == nameof(LogbookViewModel.FullMap))
        {
            if (viewModel.FullMap)
            {
                stateBeforeFullMap = WindowState;
                WindowState = WindowState.Maximized;
            }
            else WindowState = stateBeforeFullMap;
        }
        if (e.PropertyName == nameof(LogbookViewModel.SidebarWidth) && IsLoaded)
            _ = Dispatcher.BeginInvoke(new Action(AdaptDashboard));
        if (e.PropertyName == nameof(LogbookViewModel.Page) && IsLoaded)
            await SyncLayoutAsync();
    }

    private async Task SyncLayoutAsync()
    {
        if (viewModel.Page is 0 or 1)
        {
            var nextEditor = viewModel.Page == 0 ? DashboardEditorHost : EditorStandaloneHost;
            if (editorHost != nextEditor)
            {
                if (editorHost is not null) editorHost.Content = null;
                editorHost = nextEditor;
                editorHost.Content = SharedEditor;
            }
            EditorFields.Columns = viewModel.Page == 0 ? 2 : 3;
        }

        var nextMap = viewModel.Page == 0 && (!compactDashboard || showCompactMap)
            ? DashboardMapHost : viewModel.Page == 4 ? WorldMapHost : null;
        if (nextMap is not null && mapHost != nextMap)
        {
            if (mapHost is not null) mapHost.Content = null;
            mapHost = nextMap;
            mapHost.Content = worldMap;
        }
        await worldMap.SetVisibleAsync(nextMap is not null);
    }

    private async void SortRows(object sender, DataGridSortingEventArgs e)
    {
        if (sender is not System.Windows.Controls.DataGrid grid ||
            DataContext is not LogbookViewModel model ||
            grid == DashboardGrid && !model.HasFilters || string.IsNullOrEmpty(e.Column.SortMemberPath))
            return;

        e.Handled = true;
        var ascending = e.Column.SortDirection != ListSortDirection.Ascending;
        e.Column.SortDirection = ascending ? ListSortDirection.Ascending : ListSortDirection.Descending;
        foreach (var column in DashboardGrid.Columns.Concat(LogbookGrid.Columns))
            column.SortDirection = column.SortMemberPath == e.Column.SortMemberPath ? e.Column.SortDirection : null;
        await model.SortContactsAsync(e.Column.SortMemberPath, ascending);
    }

    private void NormalizeCallsign(object sender, KeyboardFocusChangedEventArgs e) =>
        FieldCallsign.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateTarget();

    private bool CanHandleEscape(KeyEventArgs e)
    {
        if (e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None || worldMap.BrowserHasFocus)
            return false;
        return !IsInOpenPopup(e.OriginalSource as DependencyObject) &&
            !IsInOpenPopup(Mouse.Captured as DependencyObject);
    }

    private static bool IsInOpenPopup(DependencyObject? source)
    {
        for (var item = source; item is not null; item = InputParent(item))
            if (item is System.Windows.Controls.ComboBox { IsDropDownOpen: true } or
                System.Windows.Controls.DatePicker { IsDropDownOpen: true } or
                System.Windows.Controls.ContextMenu or System.Windows.Controls.MenuItem)
                return true;
        return false;
    }

    private static DependencyObject? InputParent(DependencyObject item) =>
        (item is Visual ? VisualTreeHelper.GetParent(item) : null) ?? LogicalTreeHelper.GetParent(item);

    private static Qso? ContactAt(object source)
    {
        for (var item = source as DependencyObject; item is not null; item = InputParent(item))
            if (item is DataGridRow row) return row.Item as Qso;
        return null;
    }

    private void ContactRowPressed(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 1 || ContactAt(e.OriginalSource) is not { } contact ||
            viewModel.Selected?.Id != contact.Id) return;
        e.Handled = true;
        viewModel.ToggleContactRow(contact);
    }

    private void ContactRowChanged(object sender, SelectionChangedEventArgs e)
    {
        // Replacing ItemsSource also clears WPF selection. Only explicit input clears the shared selection.
        if (!synchronizingSelection && e.OriginalSource == sender &&
            sender is System.Windows.Controls.DataGrid { SelectedItem: Qso contact })
            viewModel.SelectContact(contact);
    }

    private void SynchronizeSelection()
    {
        var id = viewModel.Selected?.Id;
        synchronizingSelection = true;
        try
        {
            DashboardGrid.SelectedItem = viewModel.DashboardRows.FirstOrDefault(q => q.Id == id);
            LogbookGrid.SelectedItem = viewModel.Rows.FirstOrDefault(q => q.Id == id);
        }
        finally { synchronizingSelection = false; }
    }

    private void EditRow(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || ContactAt(e.OriginalSource) is not { } contact) return;
        viewModel.SelectContact(contact);
        if (viewModel.EditCommand.CanExecute(null))
        {
            e.Handled = true;
            viewModel.EditCommand.Execute(null);
        }
    }

    private static bool HasErrors(DependencyObject node)
    {
        if (Validation.GetHasError(node))
            return true;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            if (HasErrors(VisualTreeHelper.GetChild(node, i)))
                return true;
        return false;
    }
}
