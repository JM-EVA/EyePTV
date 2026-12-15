using System.Net;
using System.Net.Sockets;

namespace IptvPlayer.Engine;

/// <summary>
/// Wat een afspeellijst van een derde niet mag laten ophalen: adressen op deze pc of in je eigen netwerk
/// (router, printer, NAS). Zo'n aanvraag kan acties uitvoeren op dat apparaat; je ziet het antwoord niet maar het gebeurt wel.
/// </summary>
public static class HostPolicy
{
    public static bool IsPrivateHost(string host)
    {
        host = host.Trim().Trim('[', ']');
        if (host.Length == 0) return true;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
            !host.Contains('.') && !host.Contains(':')) // een kale naam ("router", "nas") is lokaal
            return !IPAddress.TryParse(host, out _) || IsPrivate(IPAddress.Parse(host));
        return IPAddress.TryParse(host, out var ip) && IsPrivate(ip);
    }

    public static bool IsPrivateUrl(Uri uri) => IsPrivateHost(uri.Host);

    public static bool IsPrivate(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return true;
        var b = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || (b[0] & 0xFE) == 0xFC; // fe80::/10, fec0::/10, ff00::/8, fc00::/7
        return b[0] == 0 || b[0] == 10 || b[0] == 127 ||
               (b[0] == 100 && b[1] is >= 64 and <= 127) ||    // 100.64.0.0/10 (carrier-grade NAT)
               (b[0] == 169 && b[1] == 254) ||
               (b[0] == 172 && b[1] is >= 16 and <= 31) ||
               (b[0] == 192 && b[1] == 168) ||
               b[0] >= 224;                                      // multicast en gereserveerd
    }
}
