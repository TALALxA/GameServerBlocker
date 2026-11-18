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
}
