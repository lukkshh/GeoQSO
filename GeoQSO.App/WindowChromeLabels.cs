using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Wpf.Ui.Controls;
using Calendar = System.Windows.Controls.Calendar;

namespace GeoQSO.App;

internal static class WindowChromeLabels
{
    public static void Attach(TitleBar bar) => bar.Loaded += (_, _) => Apply(bar);

    private static void Apply(DependencyObject node)
    {
        if (node is TitleBarButton button)
        {
            var binding = new MultiBinding { Converter = ButtonLabel.Instance };
            binding.Bindings.Add(new Binding(nameof(TitleBarButton.ButtonType)) { Source = button });
            binding.Bindings.Add(new Binding(nameof(LocalizedStrings.Language)) { Source = Localization.Strings });
            BindingOperations.SetBinding(button, FrameworkElement.ToolTipProperty, binding);
            button.SetBinding(AutomationProperties.NameProperty,
                new Binding(nameof(FrameworkElement.ToolTip)) { Source = button });
        }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            Apply(VisualTreeHelper.GetChild(node, i));
    }

    public static void Attach(DatePicker picker, Action invalidDate)
    {
        string? textLanguage = null;
        string? calendarLanguage = null;

        void RefreshDateText()
        {
            var culture = Localization.Culture;
            if (textLanguage == culture.Name) return;
            textLanguage = culture.Name;
            picker.SetCurrentValue(DatePicker.FirstDayOfWeekProperty, culture.DateTimeFormat.FirstDayOfWeek);
            if (picker.SelectedDate is { } date)
                picker.SetCurrentValue(DatePicker.TextProperty,
                    date.ToString(picker.SelectedDateFormat == DatePickerFormat.Short ? "d" : "D", culture));
        }

        picker.Loaded += (_, _) =>
        {
            Localization.Changed += RefreshDateText;
            RefreshDateText();
            if (picker.Template.FindName("PART_Button", picker) is FrameworkElement button)
                Describe(button, "OpenCalendar");
            if (picker.Template.FindName("PART_TextBox", picker) is DatePickerTextBox input)
            {
                input.ApplyTemplate();
                if (input.Template.FindName("PART_Watermark", input) is ContentControl watermark)
                    watermark.SetResourceReference(ContentControl.ContentProperty, "SelectDate");
            }
        };
        picker.Unloaded += (_, _) => Localization.Changed -= RefreshDateText;
        picker.CalendarOpened += (_, _) =>
        {
            if (picker.Template.FindName("PART_Popup", picker) is not Popup { Child: { } child } ||
                FindCalendar(child) is not { } calendar)
                return;
            if (calendarLanguage != picker.Language.IetfLanguageTag)
            {
                calendarLanguage = picker.Language.IetfLanguageTag;
                calendar.Language = picker.Language;
                // WPF skips refreshing its cells on a language change when FirstDayOfWeek is bound.
                // Refresh the popup's display mode without changing its date or selection.
                var mode = calendar.DisplayMode;
                calendar.SetCurrentValue(Calendar.DisplayModeProperty,
                    mode == CalendarMode.Month ? CalendarMode.Year : CalendarMode.Month);
                calendar.SetCurrentValue(Calendar.DisplayModeProperty, mode);
            }
            calendar.SetResourceReference(Control.BackgroundProperty, "ElevatedSurfaceBrush");
            calendar.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");
            calendar.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
            calendar.ApplyTemplate();
            if (calendar.Template.FindName("PART_CalendarItem", calendar) is not CalendarItem item) return;
            item.ApplyTemplate();
            if (item.Template.FindName("PART_PreviousButton", item) is FrameworkElement previous)
                Describe(previous, "Previous");
            if (item.Template.FindName("PART_NextButton", item) is FrameworkElement next)
                Describe(next, "Next");
        };
        picker.DateValidationError += (_, error) =>
        {
            error.ThrowException = false;
            invalidDate();
        };
    }

    private static Calendar? FindCalendar(DependencyObject node)
    {
        if (node is Calendar calendar) return calendar;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            if (FindCalendar(VisualTreeHelper.GetChild(node, i)) is { } child) return child;
        return null;
    }

    private static void Describe(FrameworkElement element, string key)
    {
        element.SetResourceReference(FrameworkElement.ToolTipProperty, key);
        element.SetResourceReference(AutomationProperties.NameProperty, key);
    }

    private sealed class ButtonLabel : IMultiValueConverter
    {
        internal static readonly ButtonLabel Instance = new();

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
            values[0] switch
            {
                TitleBarButtonType.Close => Localization.Text("Close"),
                TitleBarButtonType.Maximize => Localization.Text("MaximizeWindow"),
                TitleBarButtonType.Minimize => Localization.Text("MinimizeWindow"),
                TitleBarButtonType.Restore => Localization.Text("RestoreWindow"),
                _ => DependencyProperty.UnsetValue
            };

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
