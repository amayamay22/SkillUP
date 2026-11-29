using SkillUp.ViewModels;

namespace SkillUp.Models;

/// <summary>
/// Пункт боковой навигации.
/// </summary>
public class NavItem
{
    public string Title { get; }
    public string Icon { get; }
    public ViewModelBase Page { get; }

    public NavItem(string title, string icon, ViewModelBase page)
    {
        Title = title;
        Icon = icon;
        Page = page;
    }
}
