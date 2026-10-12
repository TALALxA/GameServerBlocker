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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private bool _isBlocked;

    [ObservableProperty]
    private bool _isActive;

    public string StatusText => IsBlocked ? "BLOCKED" : "Allowed";

    public Action? OnChanged { get; set; }

    public ServerRegionItemViewModel(
        string id,
        string name,
        string locations,
        bool isBlocked = false,
        bool isActive = false,
        Action? onChanged = null)
    {
        Id = id;
        Name = name;
        Locations = locations;
        _isBlocked = isBlocked;
        _isActive = isActive;
        OnChanged = onChanged;
    }

    partial void OnIsBlockedChanged(bool value)
    {
        OnChanged?.Invoke();
    }
}
