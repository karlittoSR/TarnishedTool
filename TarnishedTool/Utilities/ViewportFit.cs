using System.Windows;

namespace TarnishedTool.Utilities;

public enum ViewportFitMode
{
    /// <summary>
    /// The content keeps its natural height and the host scrolls when it is taller than
    /// the window. Nothing can ever be cut off. This is the default.
    /// </summary>
    Scroll,

    /// <summary>
    /// The content is given exactly the height of the window. Only for content that
    /// stretches a list (a "*" row) to the leftover space and scrolls it internally;
    /// in Scroll mode such a list would grow to its full length instead.
    /// </summary>
    Fill
}

/// <summary>
/// How a tab's content fits the fixed-size main window. Set it on the root of a tab:
/// <c>utilities:ViewportFit.Mode="Fill"</c>.
/// </summary>
/// <remarks>
/// Rule: a tab is Scroll unless it stretches a list to fill the window. A Fill tab is
/// responsible for its own overflow: every section of it that is not such a list must
/// sit in its own ScrollViewer, or it will be clipped on a short window.
/// Do not put a ScrollViewer at the root of a Scroll tab: the host already scrolls, and
/// a nested one swallows the mouse wheel.
/// </remarks>
public static class ViewportFit
{
    public static readonly DependencyProperty ModeProperty =
        DependencyProperty.RegisterAttached(
            "Mode",
            typeof(ViewportFitMode),
            typeof(ViewportFit),
            new FrameworkPropertyMetadata(ViewportFitMode.Scroll));

    public static ViewportFitMode GetMode(DependencyObject element) =>
        (ViewportFitMode)element.GetValue(ModeProperty);

    public static void SetMode(DependencyObject element, ViewportFitMode value) =>
        element.SetValue(ModeProperty, value);
}
