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