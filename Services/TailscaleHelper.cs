using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using QRCoder;
namespace iSyncDrop.Services;

public sealed record Lan(IPAddress Ip, int Prefix, string Adapter)
{
    public static bool Private(IPAddress ip) => ip.GetAddressBytes() is
        [10, _, _, _] or [192, 168, _, _] or [172, >=16 and <=31, _, _];

    public bool Allows(IPAddress? local, IPAddress? peer) =>
        Ip.Equals(local) && peer != null && Private(peer) &&
        new System.Net.IPNetwork(Base(), Prefix).Contains(peer);

    IPAddress Base()
    {
        var bytes = Ip.GetAddressBytes();
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] &= (byte)(255 << Math.Clamp(8*(i+1)-Prefix,0,8));
        return new IPAddress(bytes);
    }
}

public static class TailscaleHelper
{
    static IEnumerable<NetworkInterface> Interfaces() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback);

    public static Lan? CurrentLan() => Interfaces()
        .Where(n => n.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet)
        .OrderByDescending(n => n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
        .ThenByDescending(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses
            .Where(a => Lan.Private(a.Address) && a.PrefixLength is >=8 and <=30)
            .Select(a => new Lan(a.Address,a.PrefixLength,n.Name)))
        .FirstOrDefault();

    public static object Address(int port, Lan? active)
    {
        var tail = Interfaces().OrderByDescending(n => n.Name.Contains("Tailscale", StringComparison.OrdinalIgnoreCase))
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
            .FirstOrDefault(ip => ip.GetAddressBytes() is [100, >=64 and <=127, _, _]);
        var lan = active ?? CurrentLan();
        var address = active?.Ip ?? tail ?? lan?.Ip;
        string? url = address == null ? null : $"http://{address}:{port}";
        string? qr = null;
        if (active != null)
        {
            using var data = QRCodeGenerator.GenerateQrCode(url + "/", QRCodeGenerator.ECCLevel.M);
            using var png = new PngByteQRCode(data);
            qr = "data:image/png;base64," + Convert.ToBase64String(png.GetGraphic(8));
        }
        return new { url, tailscale = tail != null, quick = active != null, qr,
            lanUrl = lan == null ? null : $"http://{lan.Ip}:{port}", adapter = lan?.Adapter,
            hostname = $"http://{Environment.MachineName.ToLowerInvariant()}.local:{port}" };
    }
}
