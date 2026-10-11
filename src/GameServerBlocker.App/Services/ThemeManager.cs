using System.Windows;
using System.Windows.Media;

namespace GameServerBlocker.App.Services;

/// <summary>
/// Dynamically coordinates per-game UI accent color themes.
/// Adapts primary accent, hover, pressed, and card selection brushes based on the active game.
/// </summary>
public static class ThemeManager
{
    public const string OverwatchPrimaryHex = "#F06414";
    public const string OverwatchHoverHex = "#FF771F";
    public const string OverwatchPressedHex = "#D4540B";

    public const string DeadlockPrimaryHex = "#14B8A6";
    public const string DeadlockHoverHex = "#2DD4BF";
    public const string DeadlockPressedHex = "#0D9488";

    /// <summary>
    /// Applies the dynamic color palette corresponding to the specified game identifier.
    /// Thread-safe and handles headless / unit-test scenarios safely.
    /// </summary>
    public static void ApplyGameTheme(string gameId)
    {
        var app = Application.Current;
        if (app == null) return;

        if (app.Dispatcher.CheckAccess())
        {
            SetThemeBrushes(app, gameId);
        }
        else
        {
            app.Dispatcher.Invoke(() => SetThemeBrushes(app, gameId));
        }
    }

    private static void SetThemeBrushes(Application app, string gameId)
    {
        string primaryHex;
        string hoverHex;
        string pressedHex;

        if (string.Equals(gameId, "deadlock", StringComparison.OrdinalIgnoreCase))
        {
            primaryHex = DeadlockPrimaryHex;
            hoverHex = DeadlockHoverHex;
            pressedHex = DeadlockPressedHex;
        }
        else
        {
            primaryHex = OverwatchPrimaryHex;
            hoverHex = OverwatchHoverHex;
            pressedHex = OverwatchPressedHex;
        }

        var converter = new BrushConverter();
        var primaryBrush = (SolidColorBrush)converter.ConvertFromString(primaryHex)!;
        var hoverBrush = (SolidColorBrush)converter.ConvertFromString(hoverHex)!;
        var pressedBrush = (SolidColorBrush)converter.ConvertFromString(pressedHex)!;

        primaryBrush.Freeze();
        hoverBrush.Freeze();
        pressedBrush.Freeze();

        // Dynamic theme brushes
        app.Resources["AccentPrimaryBrush"] = primaryBrush;
        app.Resources["AccentHoverBrush"] = hoverBrush;
        app.Resources["AccentPressedBrush"] = pressedBrush;
        app.Resources["CardSelectedBorderBrush"] = primaryBrush;

        // Legacy / alias brushes for backward compatibility
        app.Resources["AccentOrangeBrush"] = primaryBrush;
        app.Resources["AccentOrangeHoverBrush"] = hoverBrush;
        app.Resources["AccentOrangePressedBrush"] = pressedBrush;
    }
}
