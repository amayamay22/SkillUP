using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using SkillUp.Services;
using SkillUp.Models;
using SkillUp.ViewModels;
using SkillUp.Views;

namespace SkillUp;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Этап 2: инициализация SQLite-базы (схема + демо-данные).
        DatabaseService.Instance.Initialize();

        // Настройки: применить тему/акцент из settings.json.
        SettingsService.Instance.Apply();

        // Автоподключение к общей базе: если адрес из настроек недоступен,
        // клиент ищет SkillUp.Server в локальной сети и запоминает найденный адрес.
        if (SettingsService.Instance.Settings.UseServer)
        {
            try
            {
                _ = ApiClient.Instance.Health();
            }
            catch
            {
                // отсутствие сервера не должно мешать запуску приложения
            }
        }

        // QA-режим: автоматический демо-вход для скриншотов (включается переменной окружения).
        if (Environment.GetEnvironmentVariable("SKILLUP_DEMO") == "1"
            && !AuthService.Instance.IsAuthenticated)
        {
            const string demoEmail = "demo@example.com";
            const string demoPass = "demo1234";
            var (ok, _) = AuthService.Instance.Login(demoEmail, demoPass);
            if (!ok)
                AuthService.Instance.Register("Демо Ученик", demoEmail, demoPass, UserRole.Student, 8);
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Сначала красивое окно приветствия; основное окно откроется после входа/регистрации.
            // ОДНО цельное окно; внутри плавный переход приветствие <-> основной интерфейс.
            desktop.MainWindow = new MainWindow
            {
                DataContext = new ShellViewModel(),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}