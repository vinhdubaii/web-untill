using System.Runtime.InteropServices;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;

namespace WebUntill;

/// <summary>Battery and network, for the top bar.</summary>
public static class SystemStatus
{
    public readonly record struct BatteryInfo(int Percent, bool PluggedIn);

    /// <param name="Name">The Wi-Fi network or connection, when there is one.</param>
    /// <param name="Bars">Wi-Fi signal from 0 to 5.</param>
    public readonly record struct NetworkInfo(bool Connected, bool Wireless, string? Name, int Bars);

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte AcLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    private const byte NoBattery = 128; // also set when the state is unknown (255)

    /// <summary>Null on a PC without a battery.</summary>
    public static BatteryInfo? Battery()
    {
        try
        {
            if (!GetSystemPowerStatus(out var power)) return null;
            if ((power.BatteryFlag & NoBattery) != 0 || power.BatteryLifePercent > 100) return null;
            return new BatteryInfo(power.BatteryLifePercent, power.AcLineStatus == 1);
        }
        catch (Exception ex)
        {
            Log.Error("battery", ex);
            return null;
        }
    }

    public static NetworkInfo Network()
    {
        try
        {
            if (NetworkInformation.GetInternetConnectionProfile() is not { } profile)
                return new NetworkInfo(false, false, null, 0);
            return new NetworkInfo(true, profile.IsWlanConnectionProfile, profile.ProfileName,
                profile.GetSignalBars() ?? 0);
        }
        catch (Exception ex)
        {
            Log.Error("network", ex);
            return new NetworkInfo(false, false, null, 0);
        }
    }

    /// <summary>Whether the Wi-Fi radio is on. Null when there is no Wi-Fi adapter or Windows does not allow the question.</summary>
    public static async Task<bool?> WifiIsOnAsync()
    {
        try
        {
            var radio = await FindWifiAsync();
            if (radio is null) return null;
            return radio.State == RadioState.On;
        }
        catch (Exception ex)
        {
            Log.Error("wifi state", ex);
            return null;
        }
    }

    public static async Task<bool> SetWifiAsync(bool on)
    {
        try
        {
            if (await FindWifiAsync() is not { } radio) return false;
            return await radio.SetStateAsync(on ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed;
        }
        catch (Exception ex)
        {
            Log.Error("wifi switch", ex);
            return false;
        }
    }

    private static async Task<Radio?> FindWifiAsync()
    {
        if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return null;
        var radios = await Radio.GetRadiosAsync();
        return radios.FirstOrDefault(r => r.Kind == RadioKind.WiFi);
    }
}
