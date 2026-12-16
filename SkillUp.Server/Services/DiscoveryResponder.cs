using System.Net;
using System.Net.Sockets;
using System.Text;
using SkillUp.Server.Data;

namespace SkillUp.Server.Services;

/// <summary>
/// Отвечает на UDP-запросы автопоиска сервера в локальной сети.
/// Клиент шлёт "SKILLUP_DISCOVER_V1", сервер возвращает схему, порт,
/// количество пользователей и версию.
/// </summary>
public sealed class DiscoveryResponder : BackgroundService
{
    public const int DefaultPort = 5081;

    private readonly ServerDatabase _db;
    private readonly int _port;
    private readonly int _httpPort;
    private readonly string _scheme;
    private readonly string _version;
    private readonly ILogger<DiscoveryResponder> _logger;

    public DiscoveryResponder(
        ServerDatabase db,
        int port,
        int httpPort,
        string scheme,
        string version,
        ILogger<DiscoveryResponder> logger)
    {
        _db = db;
        _port = port;
        _httpPort = httpPort;
        _scheme = scheme;
        _version = version;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        UdpClient udp;
        try
        {
            udp = new UdpClient(new IPEndPoint(IPAddress.Any, _port));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось запустить автопоиск на UDP-порту {Port}", _port);
            return;
        }

        using (udp)
        {
            _logger.LogInformation("Автопоиск SkillUp.Server слушает UDP {Port}", _port);

            while (!stoppingToken.IsCancellationRequested)
            {
                UdpReceiveResult request;
                try
                {
                    request = await udp.ReceiveAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset)
                {
                    // Клиент уже получил ответ и закрыл UDP-сокет — это нормально.
                    continue;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Ошибка UDP-автопоиска");
                    continue;
                }

                var text = Encoding.UTF8.GetString(request.Buffer);
                if (!text.StartsWith("SKILLUP_DISCOVER", StringComparison.Ordinal))
                    continue;

                var response = $"SKILLUP_SERVER_V1|{_scheme}|{_httpPort}|{_db.CountUsers()}|{_version}";
                var bytes = Encoding.UTF8.GetBytes(response);

                try
                {
                    await udp.SendAsync(bytes, request.RemoteEndPoint, stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Не удалось ответить на UDP-запрос автопоиска");
                }
            }
        }
    }
}
