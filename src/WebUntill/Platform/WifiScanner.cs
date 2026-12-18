using Windows.Devices.WiFi;
using Windows.Security.Credentials;

namespace WebUntill;

/// <summary>A Wi-Fi network in range.</summary>
public sealed class WifiNetwork
{
    public required string Ssid { get; init; }
    /// <summary>Signal strength from 0 to 5.</summary>
    public int Bars { get; init; }
    /// <summary>Needs a password.</summary>
    public bool Secured { get; init; }
    public bool Connected { get; init; }
    internal WiFiAvailableNetwork Native { get; init; } = null!;
}

/// <summary>Lists the Wi-Fi networks in range and connects to them, through the first Wi-Fi adapter.</summary>
public sealed class WifiScanner
{
    private WiFiAdapter? _adapter;

    /// <summary>Strongest first, the one in use on top. Null when there is no adapter or Windows does not allow it.</summary>
    public async Task<IReadOnlyList<WifiNetwork>?> ScanAsync()
    {
        try
        {
            if (await GetAdapterAsync() is not { } adapter) return null;
            await adapter.ScanAsync();

            string? current = null;
            if (adapter.NetworkAdapter is { } card && await card.GetConnectedProfileAsync() is { } profile)
                current = profile.WlanConnectionProfileDetails?.GetConnectedSsid();

            return adapter.NetworkReport.AvailableNetworks
                .Where(n => !string.IsNullOrWhiteSpace(n.Ssid))
                .GroupBy(n => n.Ssid) // one network can be heard on several access points
                .Select(group => group.OrderByDescending(n => n.SignalBars).First())
                .Select(n => new WifiNetwork
                {
                    Ssid = n.Ssid,
                    Bars = n.SignalBars,
                    Secured = n.SecuritySettings.NetworkAuthenticationType
                        is not (Windows.Networking.Connectivity.NetworkAuthenticationType.Open80211
                            or Windows.Networking.Connectivity.NetworkAuthenticationType.None),
                    Connected = current != null && n.Ssid == current,
                    Native = n,
                })
                .OrderByDescending(n => n.Connected)
                .ThenByDescending(n => n.Bars)
                .ThenBy(n => n.Ssid, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            Log.Error("wifi scan", ex);
            return null;
        }
    }

    /// <summary>
    /// Tries to connect. Without a password it works for open networks and for those Windows already knows.
    /// </summary>
    public async Task<bool> ConnectAsync(WifiNetwork network, string? password)
    {
        try
        {
            if (await GetAdapterAsync() is not { } adapter) return false;
            var result = string.IsNullOrEmpty(password)
                ? await adapter.ConnectAsync(network.Native, WiFiReconnectionKind.Automatic)
                : await adapter.ConnectAsync(network.Native, WiFiReconnectionKind.Automatic,
                    new PasswordCredential { Password = password });
            return result.ConnectionStatus == WiFiConnectionStatus.Success;
        }
        catch (Exception ex)
        {
            Log.Error("wifi connect", ex);
            return false;
        }
    }

    public void Disconnect()
    {
        try
        {
            _adapter?.Disconnect();
        }
        catch (Exception ex)
        {
            Log.Error("wifi disconnect", ex);
        }
    }

    private async Task<WiFiAdapter?> GetAdapterAsync()
    {
        if (await WiFiAdapter.RequestAccessAsync() != WiFiAccessStatus.Allowed) return null;
        return _adapter ??= (await WiFiAdapter.FindAllAdaptersAsync()).FirstOrDefault();
    }
}
