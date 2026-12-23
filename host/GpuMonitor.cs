using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace CommandCenter;

// The session's watch loop is the only reader. Never enumerate processes or load a vendor SDK.
sealed class GpuMonitor : IDisposable
{
    const int DriverDescription = 2, IsHardware = 11, IsIntegrated = 12, PhysicalCount = 15, EngineCount = 16;
    const int RunningTimeMicroseconds = 4;
    static readonly Guid Graphics = new("8c47866b-7583-450d-f0f0-6bada895af4b");
    readonly List<Device> devices = [];
    long view;

    public void Dispose() => Clear();

    void Clear()
    {
        foreach (var device in devices) Marshal.ReleaseComObject(device.Adapter);
        devices.Clear();
        view = 0;
    }

    public object? Tick(long request)
    {
        if (request != view)
        {
            Clear();
            if (request == 0) return null;
            view = request;
            try { Discover(); }
            // Older Windows builds may not expose IDXCoreAdapter1 or engine timing.
            catch (Exception ex) when (ex is ExternalException or DllNotFoundException or EntryPointNotFoundException
                or ArgumentException or InvalidCastException or NotSupportedException) { }
            return new { view, adapters = devices.Select(d => new { d.Name, d.Integrated }).ToArray() };
        }
        if (devices.Count == 0) return null;
        var usage = new double?[devices.Count];
        for (int i=0; i<devices.Count; i++) usage[i] = devices[i].Read();
        return new { view, usage };
    }

    void Discover()
    {
        DXCoreCreateAdapterFactory(typeof(Factory).GUID, out var factory);
        try
        {
            factory.CreateAdapterList(1, Graphics, typeof(AdapterList).GUID, out var list);
            try
            {
                uint count = Math.Min(16u,list.GetAdapterCount());
                for (uint i=0; i<count; i++)
                {
                    if (list.GetAdapter(i,typeof(Adapter).GUID,out var adapter) < 0) continue;
                    bool retained = false;
                    try
                    {
                        var device = OpenDevice(adapter);
                        if (device == null) continue;
                        devices.Add(device);
                        retained = true;
                    }
                    catch (Exception ex) when (ex is ExternalException or ArgumentException or InvalidDataException) { }
                    finally { if (!retained) Marshal.ReleaseComObject(adapter); }
                }
            }
            finally { Marshal.ReleaseComObject(list); }
        }
        finally { Marshal.ReleaseComObject(factory); }
    }

    static Device? OpenDevice(Adapter adapter)
    {
        if (Property(adapter,IsHardware)[0] == 0 || adapter.IsPropertySupported(EngineCount) == 0 ||
            adapter.IsQueryStateSupported(RunningTimeMicroseconds) == 0) return null;
        var name = Encoding.UTF8.GetString(Property(adapter,DriverDescription)).TrimEnd('\0');
        int physical = BitConverter.ToInt32(Property(adapter,PhysicalCount));
        if (physical is < 1 or > 16 || string.IsNullOrWhiteSpace(name)) return null;
        var engines = new List<Engine>();
        for (int p=0; p<physical; p++)
        {
            if (adapter.GetPropertyWithInput(EngineCount,4,p,4,out int nodes) < 0 || nodes is < 1 or > 128) continue;
            for (int n=0; n<nodes; n++) engines.Add(new(p,n));
        }
        if (engines.Count == 0) return null;
        bool? integrated = adapter.IsPropertySupported(IsIntegrated) != 0 ? Property(adapter,IsIntegrated)[0] != 0 : null;
        var device = new Device(adapter,name,integrated,engines.ToArray());
        device.Read();
        return device.Available ? device : null;
    }

    internal static double? Busiest(ReadOnlySpan<long> previous, ReadOnlySpan<long> current, double elapsedUs)
    {
        if (elapsedUs <= 0 || previous.Length != current.Length) return null;
        long max = -1;
        for (int i=0; i<current.Length; i++)
            if (previous[i] >= 0 && current[i] >= previous[i]) max = Math.Max(max,current[i]-previous[i]);
        return max < 0 ? null : Math.Round(Math.Min(100,100d*max/elapsedUs),1);
    }

    sealed class Device(Adapter adapter, string name, bool? integrated, Engine[] engines)
    {
        static readonly nuint InputSize = (nuint)Marshal.SizeOf<Engine>(), OutputSize = (nuint)Marshal.SizeOf<Timing>();
        public Adapter Adapter => adapter;
        public string Name => name;
        public bool? Integrated => integrated;
        public bool Available { get; private set; } = true;
        long[] previous = new long[engines.Length], current = new long[engines.Length];
        long last;

        public double? Read()
        {
            if (!Available) return null;
            long now = Stopwatch.GetTimestamp();
            try
            {
                Available = false;
                if (adapter.IsValid() == 0) return null;
                for (int i=0; i<engines.Length; i++)
                {
                    int hr = adapter.QueryState(RunningTimeMicroseconds,InputSize,engines[i],OutputSize,out var time);
                    current[i] = hr < 0 ? -1 : time.Microseconds;
                    if (current[i] >= 0) Available = true;
                }
            }
            catch (ExternalException) { Available = false; return null; }
            var usage = last == 0 ? null : Busiest(previous,current,Stopwatch.GetElapsedTime(last,now).TotalMicroseconds);
            (current,previous) = (previous,current);
            last = now;
            return usage;
        }
    }

    // IDXCoreAdapter1 and its dependencies in dxcore_interface.h vtable order.
    [DllImport("dxcore.dll", PreserveSig=false)]
    static extern void DXCoreCreateAdapterFactory(in Guid iid, out Factory factory);

    [ComImport, Guid("78ee5945-c36e-4b13-a669-005dd11c0f06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Factory
    {
        void CreateAdapterList(uint count, in Guid attribute, in Guid iid, out AdapterList list);
    }

    [ComImport, Guid("526c7776-40e9-459b-b711-f32ad76dfc28"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface AdapterList
    {
        [PreserveSig] int GetAdapter(uint index, in Guid iid, out Adapter adapter);
        [PreserveSig] uint GetAdapterCount();
    }

    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Engine(int Physical,int Node,int Process=0);
    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Timing(long Microseconds, byte Success);

    [ComImport, Guid("a0783366-cfa3-43be-9d79-55b2da97c63c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Adapter
    {
        [PreserveSig] byte IsValid();
        [PreserveSig] byte IsAttributeSupported(in Guid attribute);
        [PreserveSig] byte IsPropertySupported(int property);
        void GetProperty(int property, nuint size, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex=1)] byte[] value);
        void GetPropertySize(int property, out nuint size);
        [PreserveSig] byte IsQueryStateSupported(int state);
        [PreserveSig] int QueryState(int state, nuint size, in Engine index, nuint outputBytes, out Timing value);
        [PreserveSig] byte IsSetStateSupported(int state);
        void SetState(int state, nuint size, IntPtr input, nuint outputBytes, IntPtr output);
        void GetFactory(in Guid iid, out Factory factory);
        [PreserveSig] int GetPropertyWithInput(int property, nuint size, in int index, nuint outputBytes, out int value);
    }

    static byte[] Property(Adapter adapter, int property)
    {
        adapter.GetPropertySize(property, out var size);
        if (size is 0 or > 4096) throw new InvalidDataException();
        var bytes = new byte[size];
        adapter.GetProperty(property,size,bytes);
        return bytes;
    }
}
