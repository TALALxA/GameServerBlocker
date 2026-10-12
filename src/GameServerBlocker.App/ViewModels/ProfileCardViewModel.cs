using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.App.ViewModels;

/// <summary>
/// ViewModel representing an individual server profile selection card in the UI.
/// </summary>
public partial class ProfileCardViewModel : ObservableObject
{
    public BlockingProfile Profile { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string? Icon { get; }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isActive;

    public ProfileCardViewModel(
        BlockingProfile profile,
        string title,
        string subtitle,
        string? icon = null,
        bool isSelected = false,
        bool isActive = false)
    {
        Profile = profile;
        Title = title;
        Subtitle = subtitle;
        Icon = icon;
        _isSelected = isSelected;
        _isActive = isActive;
    }

    /// <summary>
    /// Creates a ProfileCardViewModel from a ProfileDefinition.
    /// </summary>
    public static ProfileCardViewModel FromDefinition(ProfileDefinition def, bool isSelected = false, bool isActive = false) =>
        new(def.Profile, def.Title, def.Subtitle, def.Icon, isSelected, isActive);

    /// <summary>
    /// Creates the standard set of 4 server profile cards with clean, user-friendly metadata.
    /// </summary>
    public static ObservableCollection<ProfileCardViewModel> CreateDefaultCards() => new()
    {
        new(BlockingProfile.AllowAll, "Allow All Servers", "No regions blocked (default matchmaking)", isSelected: true, isActive: true),
        new(BlockingProfile.MiddleEast, "Block Middle East", "Prevents matchmaking on Middle East servers"),
        new(BlockingProfile.Asia, "Block Asia", "Prevents matchmaking on Asia servers"),
        new(BlockingProfile.Europe, "Block Europe", "Prevents matchmaking on Europe servers"),
        new(BlockingProfile.OutsideEurope, "Europe Only", "Blocks other regions to force EU matches"),
        new(BlockingProfile.OutsideMiddleEast, "Middle East Only", "Blocks other regions to force ME matches"),
        new(BlockingProfile.OutsideAsia, "Asia Only", "Blocks other regions to force Asia matches")
    };
}
