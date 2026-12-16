using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace SkillUp.Services;

/// <summary>Сервер SkillUp, найденный широковещательным запросом в локальной сети.</summary>
public sealed record DiscoveredServer(string Url, int Users, string Version);

/// <summary>
/// Автопоиск SkillUp.Server в локальной сети.
///
/// Клиент отправляет UDP-широковещательный запрос на порт 5081.
/// Сервер отвечает своим адресом, количеством пользователей и версией.
/// Это позволяет другим компьютерам подключаться к общей базе без ручного
/// ввода IP-адреса.
/// </summary>
public static class ServerDiscovery
{
    public const int Port = 5081;
    private const string Request = "SKILLUP_DISCOVER_V1";

    private static DateTime _lastAttemptUtc = DateTime.MinValue;

    /// <summary>Последний найденный сервер (может быть null).</summary>
    public static DiscoveredServer? LastFound { get; private set; }

    /// <summary>Не искать сервер слишком часто при повторных ошибках сети.</summary>
    public static bool CanTry(TimeSpan cooldown)
        => DateTime.UtcNow - _lastAttemptUtc >= cooldown;

    /// <summary>
    /// Найти сервер. Возвращает null, если за отведённое время никто не ответил.
    /// </summary>
    public static DiscoveredServer? Find(TimeSpan? timeout = null)
    {
        _lastAttemptUtc = DateTime.UtcNow;
        var wait = timeout ?? TimeSpan.FromMilliseconds(900);

        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.EnableBroadcast = true;
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));

            var payload = Encoding.UTF8.GetBytes(Request);
            foreach (var address in GetBroadcastAddresses())
            {
                try
                {
                    udp.Send(payload, payload.Length, new IPEndPoint(address, Port));
                }
                catch (SocketException)
                {
                    // один из интерфейсов может быть недоступен — пробуем остальные
                }
            }

            var deadline = DateTime.UtcNow + wait;
            while (DateTime.UtcNow < deadline)
            {
                var remaining = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                if (remaining <= 0) break;

                udp.Client.ReceiveTimeout = Math.Max(100, remaining);
                IPEndPoint? remote = null;
                byte[] data;
                try
                {
                    data = udp.Receive(ref remote);
                }
                catch (SocketException)
                {
                    break; // таймаут
                }

                if (remote is null) continue;
                var found = ParseResponse(Encoding.UTF8.GetString(data), remote);
                if (found is null) continue;

                LastFound = found;
                return found;
            }
        }
        catch
        {
            // сеть недоступна или UDP запрещён — тихо возвращаем null
        }

        LastFound = null;
        return null;
    }

    private static DiscoveredServer? ParseResponse(string text, IPEndPoint remote)
    {
        // Формат: SKILLUP_SERVER_V1|http|5080|8|1.0.0
        var parts = text.Trim().Split('|');
        if (parts.Length < 4 || parts[0] != "SKILLUP_SERVER_V1")
            return null;

        var scheme = parts[1] is "https" ? "https" : "http";
        if (!int.TryParse(parts[2], out var port) || port is < 1 or > 65535)
            port = 5080;

        _ = int.TryParse(parts[3], out var users);
        var version = parts.Length > 4 ? parts[4] : "1.0.0";

        // Адрес берём из источника ответа: именно он гарантированно доступен клиенту.
        return new DiscoveredServer($"{scheme}://{remote.Address}:{port}", users, version);
    }

    /// <summary>Широковещательные адреса всех активных IPv4-интерфейсов.</summary>
    private static List<IPAddress> GetBroadcastAddresses()
    {
        var result = new List<IPAddress> { IPAddress.Broadcast };

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up)
                    continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;

                foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork)
                        continue;
                    if (unicast.IPv4Mask is null)
                        continue;

                    var ip = unicast.Address.GetAddressBytes();
                    var mask = unicast.IPv4Mask.GetAddressBytes();
                    if (ip.Length != 4 || mask.Length != 4)
                        continue;

                    var broadcast = new byte[4];
                    for (var i = 0; i < 4; i++)
                        broadcast[i] = (byte)(ip[i] | ~mask[i]);

                    var address = new IPAddress(broadcast);
                    if (!result.Contains(address))
                        result.Add(address);
                }
            }
        }
        catch
        {
            // остаётся хотя бы 255.255.255.255
        }

        return result;
    }
}
