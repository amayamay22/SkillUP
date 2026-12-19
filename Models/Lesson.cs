using CommunityToolkit.Mvvm.ComponentModel;

namespace SkillUp.Models;

public partial class Lesson : ObservableObject
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public int Order { get; set; }
    public string? VideoUrl { get; set; }

    /// <summary>Отметка пользователя о прохождении (заполняется на страницах курса/урока, в БД не хранится).</summary>
    [ObservableProperty] private bool _isCompleted;

    /// <summary>Текущий открытый урок в списке навигации (только UI-состояние).</summary>
    [ObservableProperty] private bool _isCurrent;
}
