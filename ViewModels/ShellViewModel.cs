using CommunityToolkit.Mvvm.ComponentModel;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Корневая ViewModel одного цельного окна.
/// Переключает вид: окно приветствия <-> основной интерфейс, с анимацией между ними.
/// </summary>
public partial class ShellViewModel : ViewModelBase
{
    [ObservableProperty]
    private object _currentView;

    private readonly WelcomeViewModel _welcome = new();

    public ShellViewModel()
    {
        _currentView = _welcome;
        _welcome.EnterMainRequested += ShowMain;

        // QA-режим: если демо-пользователь уже авторизован, сразу открыть основной интерфейс.
        if (Environment.GetEnvironmentVariable("SKILLUP_DEMO") == "1"
            && AuthService.Instance.IsAuthenticated)
            ShowMain();
    }

    /// <summary>После входа/регистрации — плавный переход к основному интерфейсу.</summary>
    private void ShowMain()
    {
        var main = new MainViewModel();
        main.EnterWelcomeRequested += ShowWelcome;
        CurrentView = main;
    }

    /// <summary>При выходе из аккаунта — плавный переход обратно на окно приветствия.</summary>
    private void ShowWelcome()
    {
        _welcome.Reset();
        CurrentView = _welcome;
    }
}
