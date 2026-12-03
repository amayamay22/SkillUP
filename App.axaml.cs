using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using SkillUp.Services;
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

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainViewModel(),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}