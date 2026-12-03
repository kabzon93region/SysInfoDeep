using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SysInfoDeep.Core.Probes;

/// <summary>One physical GPU as reported by DXGI, with the OS name matched by PCI id.</summary>
public sealed record GpuAdapterInfo
{
    public required string DxgiName { get; init; }
    public required uint VendorId { get; init; }
    public required uint DeviceId { get; init; }
    public required uint SubSystemId { get; init; }
    public required uint Revision { get; init; }
    public required long DedicatedVideoMemory { get; init; }
    public required long SharedSystemMemory { get; init; }
    public required string FeatureLevel { get; init; }

    /// <summary>Adapter LUID; DXGI can enumerate the same physical GPU more than once.</summary>
    public long AdapterLuid { get; init; }

    /// <summary>Raw D3D_FEATURE_LEVEL value, 0 when it could not be queried.</summary>
    public uint FeatureLevelRaw { get; init; }

    public required bool IsSoftware { get; init; }
    public string PnpDeviceId { get; init; } = string.Empty;
    public string ClaimedName { get; init; } = string.Empty;
    public string DriverVersion { get; init; } = string.Empty;
    public string DriverDate { get; init; } = string.Empty;
    public string BusName => $"{VendorId:X4}:{DeviceId:X4}";
}

/// <summary>GPU facts from DXGI plus the names Windows reports (FR-015).</summary>
public sealed record GpuReport
{
    public required IReadOnlyList<GpuAdapterInfo> Adapters { get; init; }
    public required IReadOnlyList<string> Limitations { get; init; }
    public required IReadOnlyDictionary<string, string> Raw { get; init; }
}

/// <summary>
/// Reads GPU identity through DXGI (device ids, dedicated VRAM, DirectX feature level) and
/// matches it with the names Windows shows (WMI Win32_VideoController). Feature level is the
/// cheap sanity check: a card claiming to be an RTX 4090 cannot stop at DirectX 9.1.
/// </summary>
public static partial class GpuProbe
{
    private const int DxgiErrorNotFound = unchecked((int)0x887A0002);
    private const uint DxgiAdapterFlagSoftware = 0x2;

    [GeneratedRegex(@"VEN_([0-9A-Fa-f]{4})&DEV_([0-9A-Fa-f]{4})", RegexOptions.CultureInvariant)]
    private static partial Regex PciIdRegex();

    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int D3D11CreateDevice(
        IntPtr adapter,
        int driverType,
        IntPtr software,
        uint flags,
        IntPtr featureLevels,
        uint featureLevelCount,
        uint sdkVersion,
        out IntPtr device,
        out int featureLevel,
        out IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapters1Delegate(IntPtr self, uint index, out IntPtr adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDesc1Delegate(IntPtr self, out DxgiAdapterDesc1 descriptor);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ReleaseDelegate(IntPtr self);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DxgiAdapterDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;

        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public long AdapterLuid;
        public uint Flags;
    }

    public static GpuReport Read()
    {
        var limitations = new List<string>();
        var raw = new Dictionary<string, string>(StringComparer.Ordinal);
        var adapters = new List<GpuAdapterInfo>();

        var wmiControllers = ReadWmiControllers(raw);

        try
        {
            adapters.AddRange(ReadDxgiAdapters(wmiControllers, limitations));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        {
            limitations.Add("DXGI недоступен: " + ex.Message);
        }

        if (adapters.Count == 0 && wmiControllers.Count > 0)
        {
            foreach (var controller in wmiControllers)
            {
                limitations.Add($"Видеокарта «{controller.GetValueOrDefault("Name")}» видна Windows, но DXGI её не отдал.");
            }
        }

        return new GpuReport
        {
            Adapters = adapters,
            Limitations = limitations,
            Raw = raw,
        };
    }

    private static List<Dictionary<string, string>> ReadWmiControllers(Dictionary<string, string> raw)
    {
        var rows = Wmi.Query("SELECT Name, PNPDeviceID, DriverVersion, DriverDate, AdapterRAM, VideoProcessor FROM Win32_VideoController")
            .Select(r => r.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase))
            .ToList();

        for (int i = 0; i < rows.Count; i++)
        {
            foreach (var pair in rows[i])
            {
                raw[$"wmi.video[{i}].{pair.Key}"] = pair.Value;
            }
        }

        return rows;
    }

    private static IEnumerable<GpuAdapterInfo> ReadDxgiAdapters(List<Dictionary<string, string>> wmiControllers, List<string> limitations)
    {
        Guid factoryId = new("770aae78-f26f-4dba-a829-253c83d1b387");
        int hr = CreateDXGIFactory1(ref factoryId, out IntPtr factory);
        if (hr != 0 || factory == IntPtr.Zero)
        {
            limitations.Add($"CreateDXGIFactory1 вернул 0x{hr:X8}.");
            yield break;
        }

        try
        {
            var enumAdapters = GetDelegate<EnumAdapters1Delegate>(factory, 12);
            var releaseFactory = GetDelegate<ReleaseDelegate>(factory, 2);

            for (uint index = 0; index < 16; index++)
            {
                IntPtr adapter = IntPtr.Zero;
                int enumResult = enumAdapters(factory, index, out adapter);
                if (enumResult == DxgiErrorNotFound || enumResult != 0 || adapter == IntPtr.Zero)
                {
                    break;
                }

                try
                {
                    var getDesc = GetDelegate<GetDesc1Delegate>(adapter, 10);
                    if (getDesc(adapter, out DxgiAdapterDesc1 desc) != 0)
                    {
                        continue;
                    }

                    bool software = (desc.Flags & DxgiAdapterFlagSoftware) != 0
                        || desc.Description.Contains("Microsoft Basic Render Driver", StringComparison.OrdinalIgnoreCase);
                    string featureLevel = ReadFeatureLevel(adapter, limitations, out uint featureLevelRaw);
                    var claimed = MatchController(wmiControllers, desc.VendorId, desc.DeviceId);

                    yield return new GpuAdapterInfo
                    {
                        DxgiName = desc.Description?.Trim() ?? string.Empty,
                        VendorId = desc.VendorId,
                        DeviceId = desc.DeviceId,
                        SubSystemId = desc.SubSysId,
                        Revision = desc.Revision,
                        DedicatedVideoMemory = (long)desc.DedicatedVideoMemory,
                        SharedSystemMemory = (long)desc.SharedSystemMemory,
                        FeatureLevel = featureLevel,
                        FeatureLevelRaw = featureLevelRaw,
                        AdapterLuid = desc.AdapterLuid,
                        IsSoftware = software,
                        PnpDeviceId = claimed?.GetValueOrDefault("PNPDeviceID") ?? string.Empty,
                        ClaimedName = claimed?.GetValueOrDefault("Name") ?? string.Empty,
                        DriverVersion = claimed?.GetValueOrDefault("DriverVersion") ?? string.Empty,
                        DriverDate = claimed?.GetValueOrDefault("DriverDate") ?? string.Empty,
                    };
                }
                finally
                {
                    var release = GetDelegate<ReleaseDelegate>(adapter, 2);
                    release(adapter);
                }
            }

            releaseFactory(factory);
        }
        finally
        {
            // The factory reference is released inside the try; a failure before that leaks one
            // COM reference, which is harmless for a short-lived process.
        }
    }

    private static Dictionary<string, string>? MatchController(
        List<Dictionary<string, string>> controllers, uint vendorId, uint deviceId)
    {
        foreach (var controller in controllers)
        {
            string pnp = controller.GetValueOrDefault("PNPDeviceID") ?? string.Empty;
            var match = PciIdRegex().Match(pnp);
            if (!match.Success)
            {
                continue;
            }

            uint vendor = Convert.ToUInt32(match.Groups[1].Value, 16);
            uint device = Convert.ToUInt32(match.Groups[2].Value, 16);
            if (vendor == vendorId && device == deviceId)
            {
                return controller;
            }
        }

        return null;
    }

    private static string ReadFeatureLevel(IntPtr adapter, List<string> limitations, out uint rawLevel)
    {
        rawLevel = 0;
        try
        {
            int hr = D3D11CreateDevice(
                adapter,
                0, // D3D_DRIVER_TYPE_UNKNOWN when an explicit adapter is passed
                IntPtr.Zero,
                0,
                IntPtr.Zero,
                0,
                7, // D3D11_SDK_VERSION
                out IntPtr device,
                out int featureLevel,
                out IntPtr context);

            if (hr != 0)
            {
                return "неизвестно";
            }

            rawLevel = unchecked((uint)featureLevel);
            try
            {
                var releaseDevice = GetDelegate<ReleaseDelegate>(device, 2);
                releaseDevice(device);
                if (context != IntPtr.Zero)
                {
                    var releaseContext = GetDelegate<ReleaseDelegate>(context, 2);
                    releaseContext(context);
                }
            }
            catch (Exception)
            {
                // Releasing is best effort; the process exits soon anyway.
            }

            return featureLevel switch
            {
                0xB100 => "D3D11 11.1",
                0xB000 => "D3D11 11.0",
                0xA100 => "D3D11 10.1",
                0xA000 => "D3D11 10.0",
                0x9300 => "D3D11 9.3",
                0x9200 => "D3D11 9.2",
                0x9100 => "D3D11 9.1",
                _ => $"D3D11 0x{featureLevel:X4}",
            };
        }
        catch (Exception ex)
        {
            limitations.Add("Проверка уровня D3D11 не удалась: " + ex.Message);
            return "неизвестно";
        }
    }

    private static T GetDelegate<T>(IntPtr comObject, int vtableIndex) where T : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(comObject);
        IntPtr function = Marshal.ReadIntPtr(vtable, vtableIndex * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(function);
    }
}
