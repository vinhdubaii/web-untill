using System.Runtime.InteropServices;

namespace WebUntill;

/// <summary>Master volume of the default speakers, through the Windows Core Audio API.</summary>
public static class SystemAudio
{
    public readonly record struct State(int Percent, bool Muted);

    private const int Render = 0;      // eRender: speakers and headphones
    private const int Multimedia = 1;  // eMultimedia
    private const int AllContexts = 23; // CLSCTX_ALL
    private static readonly Guid EnumeratorClass = new("BCDE0395-E52F-467C-8E3D-C4579291692E");

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int context, IntPtr parameters,
            [MarshalAs(UnmanagedType.IUnknown)] out object endpoint);
    }

    // The order of the methods is the order in the native table, so unused ones must stay.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float decibels, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float decibels);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float decibels, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float decibels);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    /// <summary>Null when there is no sound device.</summary>
    public static State? Read()
    {
        State? state = null;
        Use(volume =>
        {
            if (volume.GetMasterVolumeLevelScalar(out var level) != 0) return false;
            volume.GetMute(out var muted);
            state = new State((int)Math.Round(Math.Clamp(level, 0f, 1f) * 100), muted);
            return true;
        });
        return state;
    }

    public static void SetVolume(int percent)
    {
        var context = Guid.Empty;
        var level = Math.Clamp(percent, 0, 100) / 100f;
        Use(volume => volume.SetMasterVolumeLevelScalar(level, ref context) == 0);
    }

    public static void SetMuted(bool muted)
    {
        var context = Guid.Empty;
        Use(volume => volume.SetMute(muted, ref context) == 0);
    }

    private static void Use(Func<IAudioEndpointVolume, bool> run)
    {
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        IAudioEndpointVolume? volume = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(EnumeratorClass)!)!;
            if (enumerator.GetDefaultAudioEndpoint(Render, Multimedia, out device) != 0 || device is null) return;
            var iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, AllContexts, IntPtr.Zero, out var endpoint) != 0) return;
            volume = (IAudioEndpointVolume)endpoint;
            run(volume);
        }
        catch (Exception ex)
        {
            Log.Error("audio", ex);
        }
        finally
        {
            Release(volume);
            Release(device);
            Release(enumerator);
        }
    }

    private static void Release(object? com)
    {
        if (com != null && Marshal.IsComObject(com)) Marshal.ReleaseComObject(com);
    }
}
