using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

public partial class RegisterViewModel : ViewModelBase
{
    public string Heading => "Регистрация";

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _confirmPassword = string.Empty;
    [ObservableProperty] private bool _isTeacher;
    [ObservableProperty] private string _errorMessage = string.Empty;

    [RelayCommand]
    private void Register()
    {
        if (Password != ConfirmPassword)
        {
            ErrorMessage = "Пароли не совпадают.";
            return;
        }

        var role = IsTeacher ? UserRole.Teacher : UserRole.Student;
        var result = AuthService.Instance.Register(Name, Email, Password, role);

        if (result.Ok)
        {
            ErrorMessage = string.Empty;
            Name = Email = Password = ConfirmPassword = string.Empty;
            IsTeacher = false;
        }
        else
        {
            ErrorMessage = result.Error ?? "Ошибка регистрации.";
        }
    }

    /// <summary>Вернуться на страницу авторизации.</summary>
    [RelayCommand]
    private void OpenLogin() => NavigationService.Instance.OpenLogin();
}
