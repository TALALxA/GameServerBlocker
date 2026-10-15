using System;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace GameServerBlocker.App.ViewModels;

/// <summary>
/// ViewModel representing an individual server region in the multi-select region list.
/// </summary>
public partial class ServerRegionItemViewModel : ObservableObject
{
    private static readonly SolidColorBrush LimeBrush = CreateFrozenBrush(0x9A, 0xE6, 0x1A);
    private static readonly SolidColorBrush DarkGreenBrush = CreateFrozenBrush(0x16, 0xA3, 0x4A);
    private static readonly SolidColorBrush YellowBrush = CreateFrozenBrush(0xFA, 0xCC, 0x15);
    private static readonly SolidColorBrush LightRedBrush = CreateFrozenBrush(0xF8, 0x71, 0x71);
    private static readonly SolidColorBrush DarkRedBrush = CreateFrozenBrush(0xDC, 0x26, 0x26);
    private static readonly SolidColorBrush NeutralBrush = CreateFrozenBrush(0x64, 0x74, 0x8B);

    public string Id { get; }
    public string Name { get; }
    public string Locations { get; }
    public bool IsAvailable { get; }
    public string? TooltipText { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(ShowAllowedBadge))]
    [NotifyPropertyChangedFor(nameof(ShowBlockedBadge))]
    private bool _isBlocked;

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PingDisplay))]
    [NotifyPropertyChangedFor(nameof(PingForegroundBrush))]
    private int? _pingMs;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PingDisplay))]
    [NotifyPropertyChangedFor(nameof(PingForegroundBrush))]
    private bool _isPinging;

    public string StatusText => !IsAvailable ? "N/A" : (IsBlocked ? "BLOCKED" : "Allowed");

    public bool ShowAllowedBadge => IsAvailable && !IsBlocked;
    public bool ShowBlockedBadge => IsAvailable && IsBlocked;
    public bool ShowNotAvailableBadge => !IsAvailable;

    public string? EffectiveLocationsTooltip => !IsAvailable ? TooltipText : Locations;

    public string PingDisplay
    {
        get
        {
            if (!IsAvailable) return "N/A";
            if (IsPinging) return "...";
            if (PingMs.HasValue) return $"{PingMs.Value} ms";
            return "-- ms";
        }
    }

    public Brush PingForegroundBrush
    {
        get
        {
            if (!IsAvailable || !PingMs.HasValue)
            {
                return NeutralBrush;
            }

            int ping = PingMs.Value;
            if (ping < 50)
            {
                return LimeBrush;
            }

            if (ping < 100)
            {
                return DarkGreenBrush;
            }

            if (ping < 150)
            {
                return YellowBrush;
            }

            if (ping < 200)
            {
                return LightRedBrush;
            }

            return DarkRedBrush;
        }
    }

    public Action? OnChanged { get; set; }

    public ServerRegionItemViewModel(
        string id,
        string name,
        string locations,
        bool isBlocked = false,
        bool isActive = false,
        bool isAvailable = true,
        string? tooltipText = null,
        Action? onChanged = null)
    {
        Id = id;
        Name = name;
        Locations = locations;
        _isBlocked = isBlocked;
        _isActive = isActive;
        IsAvailable = isAvailable;
        TooltipText = tooltipText;
        OnChanged = onChanged;
    }

    partial void OnIsBlockedChanged(bool value)
    {
        OnChanged?.Invoke();
    }

    private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
