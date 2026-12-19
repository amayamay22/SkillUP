using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Controls;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Настройки. Тема (тёмная/светлая/системная), размер текста, боковая панель, уменьшить анимации, акцент.
/// Сохраняется локально; схему БД не меняет. Всё рабочее (нет кнопок «в никуда»).
/// </summary>
public partial class SettingsViewModel : ViewModelBase
{
    public string Heading => "Настройки";

    private readonly SettingsService _settings = SettingsService.Instance;

    [ObservableProperty] private string _themeMode;
    [ObservableProperty] private double _fontScale;
    [ObservableProperty] private bool _showSidebar;
    [ObservableProperty] private bool _reduceMotion;
    [ObservableProperty] private string _accentColor;
    [ObservableProperty] private Color _accentColorValue;

    // ---- Центральный сервер / синхронизация ----
    [ObservableProperty] private string _apiUrl;
    [ObservableProperty] private bool _useServer;
    [ObservableProperty] private string _syncKey;
    [ObservableProperty] private bool _isServerOnline;
    [ObservableProperty] private int _serverUserCount;
    [ObservableProperty] private string _serverStatusText = "Проверка не выполнялась";
    [ObservableProperty] private string _syncMessage = string.Empty;
    [ObservableProperty] private bool _isSyncing;

    // ---- Диагностика сервера ----
    [ObservableProperty] private string _serverVersion = string.Empty;
    [ObservableProperty] private string _serverUptime = string.Empty;
    [ObservableProperty] private string _serverStartedAt = string.Empty;
    [ObservableProperty] private string _serverDatabaseSize = string.Empty;
    [ObservableProperty] private int _serverStudents;
    [ObservableProperty] private int _serverTeachers;
    [ObservableProperty] private int _serverNewUsers;
    [ObservableProperty] private string _serverDiscoveryInfo = string.Empty;
    [ObservableProperty] private string _lastCheckedLabel = "Ещё не проверялся";
    [ObservableProperty] private string _backupMessage = string.Empty;
    [ObservableProperty] private bool _isBackingUp;

    private bool _syncingAccent;

    public string[] ThemeModes { get; } = { "Dark", "Light", "System" };

    public bool IsDarkTheme => ThemeMode == "Dark";
    public bool IsLightTheme => ThemeMode == "Light";
    public bool IsSystemTheme => ThemeMode == "System";
    public string ThemeModeLabel => ThemeMode switch
    {
        "Dark" => "Тёмная",
        "Light" => "Светлая",
        _ => "Системная",
    };

    /// <summary>Куда переключит кнопка темы (подпись и иконка).</summary>
    public string ThemeToggleLabel => _settings.IsEffectiveDark ? "Светлая тема" : "Тёмная тема";
    public Geometry ThemeToggleIcon => _settings.IsEffectiveDark ? VectorIcons.Sun : VectorIcons.Moon;

    /// <summary>Пресеты размера текста.</summary>
    public double[] FontPresets { get; } = { 0.9, 1.0, 1.15, 1.3 };

    public string FontScaleLabel => $"{FontScale * 100:0}%";

    // ---- Состояние сервера ----
    public IBrush ServerStatusBrush => IsServerOnline
        ? new SolidColorBrush(Color.Parse("#22C55E"))
        : new SolidColorBrush(Color.Parse("#F59E0B"));

    public string ServerModeLabel => UseServer ? "Сервер включён" : "Только этот компьютер";
    public bool HasSyncMessage => !string.IsNullOrWhiteSpace(SyncMessage);
    public bool HasBackupMessage => !string.IsNullOrWhiteSpace(BackupMessage);
    public bool HasServerDetails => IsServerOnline && !string.IsNullOrWhiteSpace(ServerVersion);

    public string ServerVersionLabel => string.IsNullOrWhiteSpace(ServerVersion) ? "—" : $"v{ServerVersion}";
    public string ServerUptimeLabel => string.IsNullOrWhiteSpace(ServerUptime) ? "—" : ServerUptime;
    public string ServerDatabaseSizeLabel => string.IsNullOrWhiteSpace(ServerDatabaseSize) ? "—" : ServerDatabaseSize;
    public string ServerUsersBreakdown => HasServerDetails
        ? $"Учеников: {ServerStudents} · преподавателей: {ServerTeachers} · новых за 7 дней: {ServerNewUsers}"
        : "Данные появятся после успешной проверки сервера.";

    public string BackupDirectory => ResolveBackupDirectory();

    private static string ResolveBackupDirectory()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(docs))
            docs = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(docs))
            docs = AppContext.BaseDirectory;
        return Path.Combine(docs, "SkillUp Backups");
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 Б";
        if (bytes < 1024) return $"{bytes} Б";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.#} КБ";
        return $"{bytes / (1024.0 * 1024):0.##} МБ";
    }

    public SettingsViewModel()
    {
        _themeMode = _settings.Settings.ThemeMode;
        _fontScale = _settings.Settings.FontScale;
        _showSidebar = _settings.Settings.ShowSidebar;
        _reduceMotion = _settings.Settings.ReduceMotion;
        _accentColor = _settings.Settings.AccentColor;
        _accentColorValue = ParseColor(_accentColor, Color.Parse("#6366F1"));
        _apiUrl = _settings.Settings.ApiUrl;
        _useServer = _settings.Settings.UseServer;
        _syncKey = _settings.Settings.SyncKey;
        _settings.Changed += OnSettingsChanged;
    }

    private static Color ParseColor(string? value, Color fallback)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            try { return Color.Parse(value); } catch { /* invalid */ }
        }
        return fallback;
    }

    private void OnSettingsChanged()
    {
        var s = _settings.Settings;
        ThemeMode = s.ThemeMode;
        FontScale = s.FontScale;
        ShowSidebar = s.ShowSidebar;
        ReduceMotion = s.ReduceMotion;
        AccentColor = s.AccentColor;
        ApiUrl = s.ApiUrl;
        UseServer = s.UseServer;
        SyncKey = s.SyncKey;
        SyncAccentValueFromString(s.AccentColor);
        RaiseThemeStateChanged();
        OnPropertyChanged(nameof(ServerModeLabel));
    }

    private void RaiseThemeStateChanged()
    {
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsSystemTheme));
        OnPropertyChanged(nameof(ThemeModeLabel));
        OnPropertyChanged(nameof(ThemeToggleLabel));
        OnPropertyChanged(nameof(ThemeToggleIcon));
    }

    partial void OnThemeModeChanged(string value) => RaiseThemeStateChanged();

    private void SyncAccentValueFromString(string? accent)
    {
        if (_syncingAccent) return;
        _syncingAccent = true;
        try { AccentColorValue = ParseColor(accent, Color.Parse("#6366F1")); }
        finally { _syncingAccent = false; }
    }

    // ---- тема ----
    [RelayCommand] private void SetTheme(string mode) => _settings.Update(s => s.ThemeMode = mode);
    [RelayCommand] private void DarkTheme() => SetTheme("Dark");
    [RelayCommand] private void LightTheme() => SetTheme("Light");
    [RelayCommand] private void SystemTheme() => SetTheme("System");
    [RelayCommand] private void ToggleTheme() => _settings.ToggleLightDark();

    // ---- размер текста ----
    // Принимаем object: XAML передаёт CommandParameter как строку ("0.9"), не double. Парсим культурно-независимо.
    [RelayCommand] private void SetFontScale(object? value)
    {
        double scale = value switch
        {
            double d => d,
            float f => f,
            int i => i,
            string s when System.Double.TryParse(s.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p) => p,
            _ => 1.0,
        };
        _settings.Update(s => s.FontScale = scale);
    }
    [RelayCommand] private void FontSmaller() => _settings.Update(s => s.FontScale = System.Math.Max(0.8, s.FontScale - 0.1));
    [RelayCommand] private void FontBigger() => _settings.Update(s => s.FontScale = System.Math.Min(1.6, s.FontScale + 0.1));
    [RelayCommand] private void FontReset() => SetFontScale(1.0);

    // ---- другие функции ----
    [RelayCommand] private void ToggleSidebar() => _settings.Update(s => s.ShowSidebar = !s.ShowSidebar);
    [RelayCommand] private void ToggleReduceMotion() => _settings.Update(s => s.ReduceMotion = !s.ReduceMotion);
    [RelayCommand] private void SetAccent(string color) => _settings.Update(s => s.AccentColor = color?.Trim() ?? string.Empty);
    [RelayCommand] private void ResetAccent() => SetAccent(string.Empty);

    /// <summary>Выбор любого цвета в палитре (ColorPicker) -> сохранить как hex-акцент.</summary>
    partial void OnAccentColorValueChanged(Color value)
    {
        if (_syncingAccent) return;

        var hex = value.ToString(); // #AARRGGBB / #RRGGBB, Color.Parse это понимает
        _settings.Update(s => s.AccentColor = hex);
    }

    /// <summary>Сбросить все настройки к значениям по умолчанию.</summary>
    [RelayCommand]
    private void ResetAll() => _settings.Update(s =>
    {
        s.ThemeMode = "Dark";
        s.FontScale = 1.0;
        s.ShowSidebar = true;
        s.ReduceMotion = false;
        s.AccentColor = string.Empty;
        s.ApiUrl = "http://localhost:5080";
        s.UseServer = true;
        s.SyncKey = "skillup-admin-2026";
    });

    // ==================================================================
    // Центральный сервер
    // ==================================================================
    [RelayCommand]
    private void SaveServer()
    {
        PersistServerSettings();
        RefreshServerStatus();
        SyncMessage = UseServer
            ? "Настройки сервера сохранены."
            : "Сервер отключён — данные хранятся только на этом компьютере.";
    }

    [RelayCommand]
    private void CheckServer()
    {
        PersistServerSettings();
        RefreshServerStatus();
    }

    /// <summary>Найти сервер в локальной сети и подставить его адрес.</summary>
    [RelayCommand]
    private void DiscoverServer()
    {
        PersistServerSettings();
        SyncMessage = "Ищу сервер в локальной сети...";

        var found = ApiClient.Instance.TryDiscoverServer(force: true);
        if (found is null)
        {
            SyncMessage = "Сервер не найден. Проверьте, что SkillUp.Server запущен и компьютеры в одной сети.";
            RefreshServerStatus();
            return;
        }

        ApiUrl = found.Url;
        UseServer = true;
        PersistServerSettings();
        RefreshServerStatus();
        SyncMessage = $"Сервер найден: {found.Url} · пользователей: {found.Users}.";
    }

    [RelayCommand]
    private void ToggleUseServer()
    {
        _settings.Update(s => s.UseServer = !s.UseServer);
        SyncMessage = UseServer
            ? "Сервер включён. Проверьте адрес и нажмите «Проверить»."
            : "Сервер отключён — приложение работает с локальной базой.";
        if (UseServer) RefreshServerStatus();
    }

    [RelayCommand]
    private void SyncUsers()
    {
        if (IsSyncing) return;

        IsSyncing = true;
        SyncMessage = "Синхронизация пользователей...";
        try
        {
            var result = AuthService.Instance.SyncLocalUsersToServer(SyncKey);
            SyncMessage = result.Ok
                ? $"Готово: добавлено {result.Imported}, уже было на сервере {result.Skipped} (всего {result.Total})."
                : (result.Error ?? "Не удалось синхронизировать пользователей.");
            if (result.Ok) RefreshServerStatus();
        }
        catch (Exception ex)
        {
            SyncMessage = $"Ошибка синхронизации: {ex.Message}";
        }
        finally
        {
            IsSyncing = false;
        }
    }

    /// <summary>Скачать резервную копию базы сервера в «Документы\SkillUp Backups».</summary>
    [RelayCommand]
    private void DownloadBackup()
    {
        if (IsBackingUp) return;
        PersistServerSettings();

        IsBackingUp = true;
        BackupMessage = "Создаю резервную копию на сервере...";
        try
        {
            var (path, error) = ApiClient.Instance.DownloadBackup(BackupDirectory);
            if (path is not null)
            {
                var info = new FileInfo(path);
                BackupMessage = $"Резервная копия сохранена: {path} ({FormatBytes(info.Length)}).";
            }
            else
            {
                BackupMessage = error ?? "Не удалось скачать резервную копию.";
            }
        }
        catch (Exception ex)
        {
            BackupMessage = $"Ошибка резервного копирования: {ex.Message}";
        }
        finally
        {
            IsBackingUp = false;
        }
    }

    partial void OnIsBackingUpChanged(bool value)
    {
        OnPropertyChanged(nameof(CanDownloadBackup));
        DownloadBackupCommand.NotifyCanExecuteChanged();
    }

    public bool CanDownloadBackup => !IsBackingUp && UseServer;

    partial void OnUseServerChanged(bool value)
    {
        OnPropertyChanged(nameof(ServerModeLabel));
        OnPropertyChanged(nameof(CanDownloadBackup));
        DownloadBackupCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Проверить доступность сервера. Вызывается при открытии страницы настроек.</summary>
    public void RefreshServerStatus()
    {
        LastCheckedLabel = $"Проверено: {DateTime.Now:HH:mm:ss}";

        if (!UseServer)
        {
            IsServerOnline = false;
            ServerUserCount = 0;
            ServerStatusText = "Сервер отключён";
            ClearServerDetails();
            return;
        }

        var health = ApiClient.Instance.Health();
        if (health.Ok && health.Data is not null)
        {
            IsServerOnline = true;
            ServerUserCount = health.Data.Users;
            ServerVersion = health.Data.Version;
            ServerStatusText = string.IsNullOrWhiteSpace(health.Data.Version)
                ? $"Онлайн · пользователей: {health.Data.Users}"
                : $"Онлайн · v{health.Data.Version} · пользователей: {health.Data.Users}";

            var status = ApiClient.Instance.Status();
            if (status.Ok && status.Data is not null)
            {
                var s = status.Data;
                ServerVersion = string.IsNullOrWhiteSpace(s.Version) ? ServerVersion : s.Version;
                ServerUptime = s.Uptime;
                ServerStartedAt = s.StartedAt == default
                    ? string.Empty
                    : $"Запущен: {s.StartedAt.ToLocalTime():dd.MM.yyyy HH:mm}";
                ServerDatabaseSize = FormatBytes(s.DatabaseSizeBytes);
                ServerStudents = s.Students;
                ServerTeachers = s.Teachers;
                ServerNewUsers = s.NewUsersLast7Days;
                ServerUserCount = s.Users;
                ServerDiscoveryInfo = s.DiscoveryPort > 0
                    ? $"Автопоиск в сети: UDP {s.DiscoveryPort} · HTTP-порт {s.HttpPort}"
                    : string.Empty;
                ServerStatusText = $"Онлайн · v{ServerVersion} · пользователей: {s.Users}";
            }
            else
            {
                ServerUptime = string.Empty;
                ServerStartedAt = string.Empty;
                ServerDatabaseSize = string.Empty;
                ServerDiscoveryInfo = string.Empty;
            }
        }
        else
        {
            IsServerOnline = false;
            ServerUserCount = 0;
            ServerVersion = string.Empty;
            ClearServerDetails();
            ServerStatusText = health.Error ?? "Сервер недоступен";
        }

        OnPropertyChanged(nameof(HasServerDetails));
        OnPropertyChanged(nameof(ServerVersionLabel));
        OnPropertyChanged(nameof(ServerUptimeLabel));
        OnPropertyChanged(nameof(ServerDatabaseSizeLabel));
        OnPropertyChanged(nameof(ServerUsersBreakdown));
    }

    private void ClearServerDetails()
    {
        ServerVersion = string.Empty;
        ServerUptime = string.Empty;
        ServerStartedAt = string.Empty;
        ServerDatabaseSize = string.Empty;
        ServerDiscoveryInfo = string.Empty;
        ServerStudents = 0;
        ServerTeachers = 0;
        ServerNewUsers = 0;
    }

    partial void OnServerVersionChanged(string value)
    {
        OnPropertyChanged(nameof(HasServerDetails));
        OnPropertyChanged(nameof(ServerVersionLabel));
    }

    partial void OnServerUptimeChanged(string value) => OnPropertyChanged(nameof(ServerUptimeLabel));
    partial void OnServerDatabaseSizeChanged(string value) => OnPropertyChanged(nameof(ServerDatabaseSizeLabel));

    partial void OnServerTeachersChanged(int value) => OnPropertyChanged(nameof(ServerUsersBreakdown));
    partial void OnServerStudentsChanged(int value) => OnPropertyChanged(nameof(ServerUsersBreakdown));
    partial void OnServerNewUsersChanged(int value) => OnPropertyChanged(nameof(ServerUsersBreakdown));

    partial void OnBackupMessageChanged(string value) => OnPropertyChanged(nameof(HasBackupMessage));

    private void PersistServerSettings()
    {
        _settings.Update(s =>
        {
            s.ApiUrl = ApiUrl?.Trim() ?? string.Empty;
            s.UseServer = UseServer;
            s.SyncKey = SyncKey?.Trim() ?? string.Empty;
        });
    }

    partial void OnFontScaleChanged(double value) => OnPropertyChanged(nameof(FontScaleLabel));

    partial void OnIsServerOnlineChanged(bool value)
    {
        OnPropertyChanged(nameof(ServerStatusBrush));
        OnPropertyChanged(nameof(HasServerDetails));
    }

    partial void OnSyncMessageChanged(string value) => OnPropertyChanged(nameof(HasSyncMessage));
}
