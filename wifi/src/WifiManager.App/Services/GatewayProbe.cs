using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace WifiManager.App.Services;

/// <summary>Ping tới router của chính mạng Wi-Fi đang dùng. Đây là gói tin duy nhất ứng dụng gửi đi và nó không rời mạng nội bộ.</summary>
public sealed class GatewayProbe : ILatencyProbe
{
    private const int TimeoutMs = 900;

    public async Task<(bool Sent, double? Milliseconds)> MeasureAsync(Guid interfaceId)
    {
        try
        {
            var gateway = await Task.Run(() => FindGateway(interfaceId));
            if (gateway is null)
            {
                return (false, null);
            }

            using var ping = new Ping();
            var reply = await ping.SendPingAsync(gateway, TimeoutMs);
            return (true, reply.Status == IPStatus.Success ? reply.RoundtripTime : null);
        }
        catch (Exception e) when (e is PingException or NetworkInformationException)
        {
            return (false, null);
        }
    }

    private static IPAddress? FindGateway(Guid interfaceId) => NetworkInterface.GetAllNetworkInterfaces()
        .FirstOrDefault(n => Guid.TryParse(n.Id, out var id) && id == interfaceId)?
        .GetIPProperties().GatewayAddresses
        .Select(g => g.Address)
        .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
}
