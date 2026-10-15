using System;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace GameServerBlocker.App.ViewModels;

/// <summary>
/// ViewModel representing an individual server region in the multi-select region list.
/// </summary>
public partial class ServerRegionItemViewModel : ObservableObject
{
    private static readonly SolidColorBrush FastBrush = CreateFrozenBrush(0x34, 0xD3, 0x99);
    private static readonly SolidColorBrush MediumBrush = CreateFrozenBrush(0xFB, 0xBF, 0x24);
    private static readonly SolidColorBrush HighBrush = CreateFrozenBrush(0x94, 0xA3, 0xB8);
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

            if (PingMs.Value < 60)
            {
                return FastBrush;
            }

            if (PingMs.Value <= 120)
            {
                return MediumBrush;
            }

            return HighBrush;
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
