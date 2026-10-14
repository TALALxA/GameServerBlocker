using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace GameServerBlocker.App.ViewModels;

/// <summary>
/// ViewModel representing an individual server region in the multi-select region list.
/// </summary>
public partial class ServerRegionItemViewModel : ObservableObject
{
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

    public string StatusText => !IsAvailable ? "N/A" : (IsBlocked ? "BLOCKED" : "Allowed");

    public bool ShowAllowedBadge => IsAvailable && !IsBlocked;
    public bool ShowBlockedBadge => IsAvailable && IsBlocked;
    public bool ShowNotAvailableBadge => !IsAvailable;

    public string? EffectiveLocationsTooltip => !IsAvailable ? TooltipText : Locations;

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
}

