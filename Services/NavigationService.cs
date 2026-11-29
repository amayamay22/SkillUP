using SkillUp.ViewModels;

namespace SkillUp.Services;

/// <summary>
/// Единая система навигации поверх оболочки.
/// </summary>
public sealed class NavigationService
{
    public static NavigationService Instance { get; } = new();

    private NavigationService() { }

    public event Action<ViewModelBase, string>? NavigateRequested;

    public void Request(ViewModelBase page, string title) => NavigateRequested?.Invoke(page, title);

    /// <summary>Открыть страницу курса по Id.</summary>
    public void OpenCourse(int courseId)
    {
        CourseDetail.Load(courseId);
        Request(CourseDetail, "Страница курса");
    }

    public CourseDetailViewModel CourseDetail { get; } = new();
}
