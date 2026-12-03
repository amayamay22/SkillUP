using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Services;
// для навигации

namespace SkillUp.ViewModels;

public partial class LoginViewModel : ViewModelBase
{
    public string Heading => "Авторизация";

    [ObservableProperty]
    private string _email = string.Empty;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [RelayCommand]
    private void Login()
    {
        var result = AuthService.Instance.Login(Email, Password);
        ErrorMessage = result.Ok ? string.Empty : (result.Error ?? "Ошибка входа.");
        if (result.Ok)
        {
            Email = string.Empty;
            Password = string.Empty;
        }
    }

    /// <summary>Перейти на страницу регистрации.</summary>
    [RelayCommand]
    private void OpenRegister() => NavigationService.Instance.OpenRegister();
}
