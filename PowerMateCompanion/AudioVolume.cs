using System.Runtime.InteropServices;

namespace PowerMateCompanion;

/// <summary>Default playback device volume through the Windows Core Audio API.</summary>
static class AudioVolume
{
    static IAudioEndpointVolume? GetEndpoint()
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            if (enumerator.GetDefaultAudioEndpoint(0 /*eRender*/, 1 /*eMultimedia*/, out var device) != 0) return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 23 /*CLSCTX_ALL*/, IntPtr.Zero, out var obj) != 0) return null;
            return (IAudioEndpointVolume)obj;
        }
        catch { return null; }
    }

    /// <summary>Change volume by percent points; returns the new level 0..1, or null if no audio device.</summary>
    public static float? Change(int percent)
    {
        var ep = GetEndpoint();
        if (ep == null) return null;
        ep.GetMasterVolumeLevelScalar(out float level);
        level = Math.Clamp((float)Math.Round(level * 100 + percent) / 100f, 0f, 1f);
        var ctx = Guid.Empty;
        ep.SetMasterVolumeLevelScalar(level, ref ctx);
        if (percent > 0) { ep.GetMute(out bool m); if (m) ep.SetMute(false, ref ctx); }
        return level;
    }

    public static void ToggleMute()
    {
        var ep = GetEndpoint();
        if (ep == null) return;
        ep.GetMute(out bool m);
        var ctx = Guid.Empty;
        ep.SetMute(!m, ref ctx);
    }

    public static (float level, bool muted)? Read()
    {
        var ep = GetEndpoint();
        if (ep == null) return null;
        ep.GetMasterVolumeLevelScalar(out float level);
        ep.GetMute(out bool m);
        return (level, m);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr notify);
        void UnregisterControlChangeNotify(IntPtr notify);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float levelDb, ref Guid ctx);
        void SetMasterVolumeLevelScalar(float level, ref Guid ctx);
        void GetMasterVolumeLevel(out float levelDb);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel, float levelDb, ref Guid ctx);
        void SetChannelVolumeLevelScalar(uint channel, float level, ref Guid ctx);
        void GetChannelVolumeLevel(uint channel, out float levelDb);
        void GetChannelVolumeLevelScalar(uint channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
