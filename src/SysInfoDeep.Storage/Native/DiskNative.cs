using System.Runtime.InteropServices;
using SysInfoDeep.Core.Native;

namespace SysInfoDeep.Storage.Native;

/// <summary>Disk IOCTL structures and helpers. No write IOCTLs are used anywhere.</summary>
internal static class DiskNative
{
    public const uint IoctlStorageQueryProperty = 0x002D1400;
    public const uint IoctlDiskGetLengthInfo = 0x0007405C;
    public const uint IoctlVolumeGetVolumeDiskExtents = 0x00560000;
    public const uint IoctlAtaPassThrough = 0x0004D030;
    public const uint IoctlSmartRcvDriveData = 0x0007C088;

    public const uint FileShareReadWrite = 0x00000003;
    public const uint OpenExisting = 3;
    public const uint GenericRead = 0x80000000;
    public const uint GenericWrite = 0x40000000;

    public const uint PropertyStandardQuery = 0;
    public const uint StorageDeviceProperty = 0;
    public const uint StorageAdapterProtocolSpecificProperty = 49;
    public const uint ProtocolTypeNvme = 3;
    public const uint NvmeDataTypeIdentify = 2;
    public const uint NvmeIdentifyController = 1;
    public const uint NvmeIdentifyNamespace = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct StoragePropertyQuery
    {
        public uint PropertyId;
        public uint QueryType;
        public byte AdditionalParameters;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StorageDeviceDescriptorHeader
    {
        public uint Version;
        public uint Size;
        public byte DeviceType;
        public byte DeviceTypeModifier;
        public byte RemovableMedia;
        public byte CommandQueueing;
        public uint VendorIdOffset;
        public uint ProductIdOffset;
        public uint ProductRevisionOffset;
        public uint SerialNumberOffset;
        public uint BusType;
        public uint RawPropertiesLength;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StorageProtocolSpecificData
    {
        public uint ProtocolType;
        public uint DataType;
        public uint ProtocolDataRequestValue;
        public uint ProtocolDataRequestSubValue;
        public uint ProtocolDataOffset;
        public uint ProtocolDataLength;
        public uint FixedProtocolReturnData;
        public uint ProtocolDataRequestSubValue2;
        public uint ProtocolDataRequestSubValue3;
        public uint ProtocolDataRequestSubValue4;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StoragePropertyQueryProtocol
    {
        public uint PropertyId;
        public uint QueryType;
        public StorageProtocolSpecificData ProtocolSpecific;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StorageProtocolDataDescriptorHeader
    {
        public uint Version;
        public uint Size;
        public StorageProtocolSpecificData ProtocolSpecific;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IdeRegs
    {
        public byte Features;
        public byte SectorCount;
        public byte SectorNumber;
        public byte CylinderLow;
        public byte CylinderHigh;
        public byte DriveHead;
        public byte Command;
        public byte Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SendCmdInParams
    {
        public uint BufferSize;
        public IdeRegs IrDriveRegs;
        public byte DriveNumber;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public byte[] Reserved;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public uint[] Drive;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
        public uint[] Reserved2;
    }

    public static IntPtr OpenDevice(string path, uint access)
    {
        return Win32Native.CreateFileW(path, access, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
    }

    public static bool TryIoctl(IntPtr handle, uint code, byte[]? input, int inputLength, byte[] output, out int returned, out int error)
    {
        bool ok = Win32Native.DeviceIoControl(
            handle, code, input, (uint)inputLength, output, (uint)output.Length, out uint bytesReturned, IntPtr.Zero);
        returned = (int)bytesReturned;
        error = ok ? 0 : Marshal.GetLastWin32Error();
        return ok;
    }

    public static byte[] ToBytes<T>(T value) where T : struct
    {
        int size = Marshal.SizeOf<T>();
        var bytes = new byte[size];
        IntPtr memory = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(value, memory, false);
            Marshal.Copy(memory, bytes, 0, size);
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }

        return bytes;
    }

    public static T FromBytes<T>(byte[] buffer, int offset) where T : struct
    {
        int size = Marshal.SizeOf<T>();
        IntPtr memory = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(buffer, offset, memory, size);
            return Marshal.PtrToStructure<T>(memory);
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }

    /// <summary>Reads a null-terminated ASCII string at an offset inside the descriptor buffer.</summary>
    public static string ReadAscii(byte[] buffer, uint offset, int maxLength = 128)
    {
        if (offset == 0 || offset >= buffer.Length)
        {
            return string.Empty;
        }

        int end = (int)offset;
        int limit = Math.Min(buffer.Length, (int)offset + maxLength);
        while (end < limit && buffer[end] != 0)
        {
            end++;
        }

        var text = System.Text.Encoding.ASCII.GetString(buffer, (int)offset, end - (int)offset).Trim();
        return text;
    }

    public static int MapBusType(uint busType) => (int)busType;

    public static string BusName(uint busType) => busType switch
    {
        1 => "SCSI",
        2 => "ATAPI",
        3 => "ATA",
        7 => "USB",
        8 => "RAID",
        10 => "SAS",
        11 => "SATA",
        12 => "SD",
        13 => "MMC",
        14 => "Virtual",
        15 => "FileBackedVirtual",
        16 => "Spaces",
        17 => "NVMe",
        18 => "SCM",
        19 => "UFS",
        _ => "неизвестная шина",
    };
}
