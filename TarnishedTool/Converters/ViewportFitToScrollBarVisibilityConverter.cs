using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using TarnishedTool.Utilities;

namespace TarnishedTool.Converters;

/// <summary>
/// Fill content gets the viewport's height (scrolling disabled); anything else, including
/// content that sets nothing, scrolls when it is taller than the viewport.
/// </summary>
public class ViewportFitToScrollBarVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is ViewportFitMode.Fill ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        DependencyProperty.UnsetValue;
}
