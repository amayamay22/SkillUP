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

    // Страница урока (открывается из контента, не в боковом меню).
    public LessonViewModel Lesson { get; } = new();

    /// <summary>Открыть урок по Id.</summary>
    public void OpenLesson(int lessonId)
    {
        Lesson.Load(lessonId);
        Request(Lesson, "Просмотр урока");
    }

    /// <summary>Открыть страницу регистрации.</summary>
    public void OpenRegister()
    {
        Request(new RegisterViewModel(), "Регистрация");
    }

    /// <summary>Открыть страницу авторизации.</summary>
    public void OpenLogin()
    {
        Request(new LoginViewModel(), "Авторизация");
    }
}
