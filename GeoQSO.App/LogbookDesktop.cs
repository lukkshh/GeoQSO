using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoQSO.Core;

namespace GeoQSO.App;

public partial class LogbookViewModel
{
    private bool narrowSidebar;
    private bool explicitlyExpanded;
    [ObservableProperty] private bool sidebarCollapsed;
    public DesktopLayout Desktop => preferences.Desktop;
    public bool MapToolbarExpanded => Desktop.MapToolbarExpanded;
    public bool SidebarIconsOnly => SidebarCollapsed || narrowSidebar && !explicitlyExpanded;
    public GridLength SidebarWidth => new(FullMap ? 0 : SidebarIconsOnly ? 54 : 220);

    [RelayCommand]
    private void ToggleSidebar()
    {
        var expand = SidebarIconsOnly;
        explicitlyExpanded = expand;
        SidebarCollapsed = !expand;
        NotifySidebar();
    }

    public void SetNarrowSidebar(bool value)
    {
        if (narrowSidebar == value) return;
        narrowSidebar = value;
        if (!value) explicitlyExpanded = false;
        NotifySidebar();
    }

    partial void OnSidebarCollapsedChanged(bool value)
    {
        NotifySidebar();
        preferences = preferences with { Desktop = Desktop with { SidebarCollapsed = value } };
    }

    private void NotifySidebar()
    {
        OnPropertyChanged(nameof(SidebarIconsOnly));
        OnPropertyChanged(nameof(SidebarWidth));
    }

    public void RememberSplit(double editor, double upper) =>
        preferences = preferences with { Desktop = Desktop with
        {
            EditorShare = Math.Clamp(editor, .22, .75), UpperShare = Math.Clamp(upper, .35, .8)
        } };

    [RelayCommand]
    private void ToggleMapToolbar()
    {
        preferences = preferences with { Desktop = Desktop with { MapToolbarExpanded = !MapToolbarExpanded } };
        OnPropertyChanged(nameof(MapToolbarExpanded));
        _ = GuardAsync(() => PersistPreferencesAsync(preferences));
    }

    public Task SaveDesktopAsync(DesktopBounds? bounds, bool maximized, Dictionary<string, DeskColumn[]> columns)
    {
        preferences = preferences with { Desktop = Desktop with { Window = bounds ?? Desktop.Window,
            Maximized = maximized, Columns = columns } };
        return GuardAsync(() => PersistPreferencesAsync(preferences));
    }
}
