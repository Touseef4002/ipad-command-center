using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace CommandCenter;

sealed class Telemetry
{
    [DllImport("kernel32")] static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Memory memory);
    [StructLayout(LayoutKind.Sequential)]
    struct Memory
    {
        public uint Size, Load;
        public ulong Total, Free, Page, AvailablePage, Virtual, AvailableVirtual, Extended;
    }

    ulong idle, total;
    public object Sample()
    {
        int? cpu = null;
        if (GetSystemTimes(out var currentIdle, out var kernel, out var user))
        {
            var sum = kernel + user;
            if (total > 0 && sum > total)
                cpu = Math.Clamp((int)Math.Round(100 - 100d * (currentIdle - idle) / (sum - total)),0,100);
            idle = currentIdle;
            total = sum;
        }
        var mem = new Memory { Size = (uint)Marshal.SizeOf<Memory>() };
        GlobalMemoryStatusEx(ref mem);
        return new { at = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), cpu,
            used = (mem.Total - mem.Free) >> 20, total = mem.Total >> 20 };
    }
}

sealed partial class Mixer(Action<object> send) : IMMNotificationClient, IDisposable
{
    readonly MMDeviceEnumerator devices = new();
    MMDevice? output;
    volatile bool changed = true;
    int generation;
    public void Start() => devices.RegisterEndpointNotificationCallback(this);
    void Detach()
    {
        ReleaseChannels();
        if (output == null) return;
        try { output.AudioEndpointVolume.OnVolumeNotification -= VolumeChanged; }
        catch (COMException) { }
        output.Dispose();
        output = null;
    }

    public void Refresh()
    {
        if (!changed) return;
        changed = false;
        generation++;
        try
        {
            Detach();
            if (devices.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
            {
                output = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                output.AudioEndpointVolume.OnVolumeNotification += VolumeChanged;
            }
            Publish();
        }
        catch (Exception)
        {
            changed = true;
            send(new { audio = new { available = false } });
        }
    }

    void Publish()
    {
        var audio = output?.AudioEndpointVolume;
        send(new { audio = new { available = audio != null, generation, device = output?.FriendlyName,
            level = (int)Math.Round((audio?.MasterVolumeLevelScalar ?? 0) * 100), mute = audio?.Mute } });
    }

    public void Set(int version, int value, bool mute)
    {
        if (version != generation || changed || output == null || value is < 0 or > 100)
            throw new InvalidOperationException();
        if (mute && value > 1) throw new InvalidOperationException();
        var endpoint = output.AudioEndpointVolume;
        if (mute) endpoint.Mute = value == 1;
        else endpoint.MasterVolumeLevelScalar = value / 100f;
        send(new { volume = new { generation, level = (int)Math.Round(endpoint.MasterVolumeLevelScalar * 100), mute = endpoint.Mute } });
    }

    public bool SetAndVerify(int value)
    {
        Set(generation,value,false);
        return Math.Abs(output!.AudioEndpointVolume.MasterVolumeLevelScalar * 100 - value) <= 1.001;
    }

    void VolumeChanged(AudioVolumeNotificationData data)
    {
        if (!changed) send(new { volume = new { generation, level = (int)Math.Round(data.MasterVolume * 100), mute = data.Muted } });
    }

    public void OnDefaultDeviceChanged(DataFlow flow,Role role,string id)
    {
        if (flow == DataFlow.Render && role == Role.Multimedia) changed = true;
    }
    public void OnDeviceStateChanged(string id, DeviceState state) { }
    public void OnDeviceAdded(string id) { }
    public void OnDeviceRemoved(string id) { }
    public void OnPropertyValueChanged(string id, PropertyKey key) { }
    public void Dispose()
    {
        devices.UnregisterEndpointNotificationCallback(this);
        Detach();
        devices.Dispose();
    }
}
