using System.Windows;
using System.Windows.Media;
using GeoQSO.Core;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace GeoQSO.App;

internal static class GeoTheme
{
    private static ResourceDictionary? palette;
    private static Window? window;
    private static bool watchingSystem;
    private static string preference = LoggingPreferences.DefaultTheme;
    public static bool IsDark { get; private set; }
    public static event Action? Changed;

    public static string Normalize(string? value) => value is "Light" or "Dark" or "System"
        ? value : LoggingPreferences.DefaultTheme;

    public static void Initialize(string value)
    {
        ApplicationThemeManager.Changed += OnLibraryThemeChanged;
        Apply(value);
    }

    public static void Attach(Window owner)
    {
        window = owner;
        if (preference == "System") WatchSystem();
    }

    public static void Apply(string value)
    {
        preference = Normalize(value);
        StopWatchingSystem();
        if (preference == "System")
        {
            ApplicationThemeManager.ApplySystemTheme(updateAccent: false);
            ApplicationThemeManager.Apply(ApplicationThemeManager.GetAppTheme(), WindowBackdropType.None, updateAccent: false);
            WatchSystem();
        }
        else
        {
            ApplicationThemeManager.Apply(preference == "Light" ? ApplicationTheme.Light : ApplicationTheme.Dark,
                WindowBackdropType.None, updateAccent: false);
        }
        UpdatePalette(ApplicationThemeManager.GetAppTheme());
    }

    private static void WatchSystem()
    {
        if (window is null || watchingSystem) return;
        SystemThemeWatcher.Watch(window, WindowBackdropType.None, updateAccents: false);
        watchingSystem = true;
    }

    private static void StopWatchingSystem()
    {
        if (watchingSystem && window is { IsLoaded: true } owner &&
            new System.Windows.Interop.WindowInteropHelper(owner).Handle != IntPtr.Zero)
            SystemThemeWatcher.UnWatch(owner);
        watchingSystem = false;
    }

    public static void DetachWindow()
    {
        StopWatchingSystem();
        window = null;
    }

    public static void Detach()
    {
        DetachWindow();
        ApplicationThemeManager.Changed -= OnLibraryThemeChanged;
    }

    private static void OnLibraryThemeChanged(ApplicationTheme theme, Color accent) => UpdatePalette(theme);

    private static void UpdatePalette(ApplicationTheme theme)
    {
        var dark = theme != ApplicationTheme.Light;
        if (palette is not null && dark == IsDark) return;
        IsDark = dark;
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var source = dark ? "Themes/Dark.xaml" : "Themes/Light.xaml";
        var next = new ResourceDictionary { Source = new Uri(source, UriKind.Relative) };
        var native = new ResourceDictionary();
        native[SystemColors.WindowBrushKey] = next["InputBackgroundBrush"];
        native[SystemColors.WindowTextBrushKey] = next["PrimaryTextBrush"];
        native[SystemColors.ControlBrushKey] = next["SurfaceBrush"];
        native[SystemColors.ControlTextBrushKey] = next["PrimaryTextBrush"];
        native[SystemColors.GrayTextBrushKey] = next["DisabledBrush"];
        native[SystemColors.HighlightBrushKey] = next["SelectedBrush"];
        native[SystemColors.HighlightTextBrushKey] = next["PrimaryTextBrush"];
        native[SystemColors.InactiveSelectionHighlightBrushKey] = next["SelectedBrush"];
        native[SystemColors.InactiveSelectionHighlightTextBrushKey] = next["PrimaryTextBrush"];
        native[SystemColors.MenuBrushKey] = next["ElevatedSurfaceBrush"];
        native[SystemColors.MenuTextBrushKey] = next["PrimaryTextBrush"];
        native[SystemColors.MenuHighlightBrushKey] = next["SelectedBrush"];
        native[SystemColors.InfoBrushKey] = next["ElevatedSurfaceBrush"];
        native[SystemColors.InfoTextBrushKey] = next["PrimaryTextBrush"];
        // Adapt the native WPF UI templates through their dynamic brush keys.
        void BindNative(string role, params string[] keys)
        {
            foreach (var key in keys) native[key] = next[role];
        }

        BindNative("InputBackgroundBrush", "TextControlBackground", "TextControlBackgroundFocused", "ComboBoxBackground", "ComboBoxBackgroundFocused", "ControlFillColorInputActiveBrush");
        BindNative("ElevatedSurfaceBrush", "ButtonBackground", "AcrylicBackgroundFillColorDefaultBrush", "SolidBackgroundFillColorQuarternaryBrush", "FlyoutBackground", "CalendarViewBackground", "ContextMenuBackground", "ToolTipBackground");
        BindNative("SurfaceBrush", "ButtonBackgroundDisabled", "ControlFillColorDisabledBrush", "TextControlBackgroundDisabled", "ComboBoxBackgroundDisabled");
        BindNative("PrimaryTextBrush", "TextFillColorPrimaryBrush", "TextControlForeground", "ComboBoxForeground", "ButtonForeground", "ButtonForegroundPointerOver", "CalendarViewForeground", "CalendarViewNavigationButtonForeground", "ContextMenuForeground", "ToolTipForeground");
        BindNative("SecondaryTextBrush", "TextFillColorSecondaryBrush", "TextFillColorTertiaryBrush", "TextControlPlaceholderForeground", "TextPlaceholderColorBrush", "ButtonForegroundPressed");
        BindNative("DisabledBrush", "TextFillColorDisabledBrush", "ButtonForegroundDisabled", "TextControlForegroundDisabled", "ComboBoxForegroundDisabled");
        BindNative("BorderBrush", "ControlStrokeColorDefaultBrush", "ControlStrokeColorSecondaryBrush", "TextControlElevationBorderBrush", "ControlElevationBorderBrush", "CalendarViewBorderBrush", "ContextMenuBorderBrush", "ToolTipBorderBrush");
        BindNative("AccentBrush", "TextControlFocusedBorderBrush", "KeyboardFocusBorderColorBrush");
        BindNative("HoverBrush", "ButtonBackgroundPointerOver", "ComboBoxBackgroundPointerOver", "TextControlBackgroundPointerOver", "ControlFillColorSecondaryBrush", "SubtleFillColorSecondaryBrush", "CalendarViewItemBackgroundPointerOver");
        BindNative("SelectedBrush", "ButtonBackgroundPressed", "ComboBoxItemBackgroundSelected", "ControlFillColorTertiaryBrush", "CalendarViewSelectedBackground", "CalendarViewSelectedBackgroundPointerOver");
        BindNative("PrimaryActionBrush", "AccentButtonBackground", "CheckBoxCheckBackgroundFillChecked", "CalendarViewTodayBackground");
        BindNative("PrimaryActionHoverBrush", "AccentButtonBackgroundPointerOver", "CheckBoxCheckBackgroundFillCheckedPointerOver");
        BindNative("PrimaryActionPressedBrush", "AccentButtonBackgroundPressed", "CheckBoxCheckBackgroundFillCheckedPressed");
        BindNative("AccentForegroundBrush", "AccentButtonForeground", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed", "CheckBoxCheckGlyphForeground", "CalendarViewTodayForeground");
        BindNative(dark ? "WindowBackgroundBrush" : "AccentForegroundBrush",
            "TextOnAccentFillColorPrimaryBrush", "TextOnAccentFillColorSecondaryBrush");
        var neutralAccent = ((SolidColorBrush)next["AccentBrush"]).Color;
        foreach (var key in new[] { "SystemAccentColorPrimary", "SystemAccentColorSecondary",
            "SystemAccentColorTertiary", "AccentFillColorDefault", "AccentFillColorSecondary", "AccentFillColorTertiary" })
            native[key] = neutralAccent;
        next.MergedDictionaries.Add(native);
        if (palette is not null && dictionaries.IndexOf(palette) is var index && index >= 0)
            dictionaries[index] = next;
        else
            dictionaries.Add(next);
        palette = next;
        Changed?.Invoke();
    }
}
