using System.Runtime.InteropServices;
using System.Text;
using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Native;
using SysInfoDeep.Core.Storage;
using SysInfoDeep.Storage.Native;

namespace SysInfoDeep.Storage;

/// <summary>
/// Reads the disk passport without ever writing: IOCTL_STORAGE_QUERY_PROPERTY for the model,
/// firmware and bus; NVMe Identify / ATA IDENTIFY for what the drive itself says; SMART for
/// health flags. Every step degrades to "not available" instead of failing the run (FR-009,
/// FR-010, FR-019).
/// </summary>
public sealed class WindowsDiskInspector
{
    private readonly bool _isElevated;

    public WindowsDiskInspector(bool isElevated)
    {
        _isElevated = isElevated;
    }

    /// <summary>Enumerates physical drives with the query-only IOCTL (works without admin).</summary>
    public IReadOnlyList<DiskInfo> Enumerate()
    {
        var disks = new List<DiskInfo>();
        int systemDisk = FindSystemDiskNumber();

        for (int number = 0; number < 32; number++)
        {
            string path = $@"\\.\PhysicalDrive{number}";
            IntPtr handle = DiskNative.OpenDevice(path, 0);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            {
                continue;
            }

            try
            {
                if (!TryReadDescriptor(handle, out var descriptor, out long size))
                {
                    continue;
                }

                disks.Add(new DiskInfo
                {
                    Number = number,
                    Model = descriptor.Model,
                    Serial = descriptor.Serial,
                    Firmware = descriptor.Revision,
                    Bus = descriptor.Bus,
                    SizeBytes = size,
                    IsSystemDisk = number == systemDisk,
                    Protection = number == systemDisk ? "системный диск" : string.Empty,
                    Removable = descriptor.Removable,
                });
            }
            finally
            {
                Win32Native.CloseHandle(handle);
            }
        }

        return disks;
    }

    /// <summary>Adds Identify and SMART data to disks that FlashTester already listed.</summary>
    public IReadOnlyList<DiskInfo> Enrich(IReadOnlyList<DiskInfo> disks)
    {
        var result = new List<DiskInfo>(disks.Count);
        foreach (var disk in disks)
        {
            result.Add(EnrichOne(disk));
        }

        return result;
    }

    private DiskInfo EnrichOne(DiskInfo disk)
    {
        string path = $@"\\.\PhysicalDrive{disk.Number}";
        var limitations = new List<string>(disk.Limitations);
        var smart = new Dictionary<string, string>(disk.Smart, StringComparer.Ordinal);
        string identifyModel = disk.IdentifyModel;
        string identifySerial = disk.IdentifySerial;
        long? identifyCapacity = disk.IdentifyCapacityBytes;
        bool? ssdHint = disk.SsdHint;
        bool limited = disk.Limited;

        // The system disk is opened read-only on purpose (SC-005). Identify works over a read
        // handle; ATA Identify and SMART need write access, so they are skipped there.
        uint access = disk.IsSystemDisk
            ? DiskNative.GenericRead
            : DiskNative.GenericRead | DiskNative.GenericWrite;

        IntPtr handle = DiskNative.OpenDevice(path, access);
        bool smartAllowed = !disk.IsSystemDisk;

        // Some controllers deny write access even to an administrator (error 5). The passport is
        // still readable over a read-only handle, so retry before giving up (F-08).
        if ((handle == IntPtr.Zero || handle == new IntPtr(-1)) && access != DiskNative.GenericRead)
        {
            int writeError = Marshal.GetLastWin32Error();
            handle = DiskNative.OpenDevice(path, DiskNative.GenericRead);
            if (handle != IntPtr.Zero && handle != new IntPtr(-1))
            {
                smartAllowed = false;
                limitations.Add($"Диск открыт только на чтение (запись недоступна, код {writeError}): SMART пропущен.");
            }
        }

        if (handle == IntPtr.Zero || handle == new IntPtr(-1))
        {
            int openError = Marshal.GetLastWin32Error();
            limitations.Add(_isElevated
                ? $"Паспорт диска не прочитан: устройство не открылось (код {openError})."
                : "Паспорт диска (NVMe/ATA Identify, SMART) недоступен без прав администратора (EC-003).");
            return disk with { Limited = true, Limitations = limitations.Distinct(StringComparer.Ordinal).ToArray() };
        }

        try
        {
            if (string.Equals(disk.Bus, "NVMe", StringComparison.OrdinalIgnoreCase))
            {
                var controller = QueryNvmeIdentify(handle, DiskNative.NvmeIdentifyController);
                if (controller is { Length: >= 72 })
                {
                    string? model = PrintableAscii(controller, 24, 40);
                    string? serial = PrintableAscii(controller, 4, 20);
                    string? firmware = PrintableAscii(controller, 64, 8, 2);

                    if (model is null && serial is null)
                    {
                        limitations.Add("NVMe Identify вернул нечитаемые данные: паспорт диска не принят (ожидается печатный ASCII).");
                    }
                    else
                    {
                        identifyModel = model ?? string.Empty;
                        identifySerial = serial ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(firmware))
                        {
                            disk = disk with { Firmware = firmware };
                        }

                        var ns = QueryNvmeIdentify(handle, DiskNative.NvmeIdentifyNamespace);
                        if (ns is { Length: >= 132 })
                        {
                            ulong nsze = BitConverter.ToUInt64(ns, 0);
                            int lbads = ns[130];
                            if (lbads is >= 9 and <= 12 && nsze > 0)
                            {
                                long sectorSize = 1L << lbads;
                                identifyCapacity = (long)Math.Min(ulong.MaxValue / 2, nsze * (ulong)sectorSize);
                            }
                            else
                            {
                                limitations.Add("NVMe Identify пространства вернул неправдоподобные данные: объём не принят.");
                            }
                        }

                        ssdHint = true;
                    }
                }
                else
                {
                    limitations.Add("NVMe Identify не прочитан: драйвер не отдал данные.");
                }

                // The NVMe SMART log (02h) is not implemented yet: say so instead of staying silent.
                limitations.Add("SMART NVMe не читается: журнал SMART NVMe в этой версии не реализован (FR-010).");
            }
            else
            {
                var identify = ReadAtaIdentify(handle, out int ataError);
                if (identify is { Length: >= 512 })
                {
                    string model = IdentifyString(identify, 54, 40);
                    string serial = IdentifyString(identify, 20, 20);
                    int rotation = BitConverter.ToUInt16(identify, 217 * 2);

                    if (IsPrintable(model, 4))
                    {
                        identifyModel = model;
                    }
                    else
                    {
                        limitations.Add("ATA IDENTIFY: модель нечитаемая, значение не принято.");
                    }

                    if (IsPrintable(serial, 4))
                    {
                        identifySerial = serial;
                    }

                    long lba48 = BitConverter.ToInt64(identify, 200);
                    if (lba48 > 0)
                    {
                        identifyCapacity = lba48 * 512;
                    }

                    ssdHint = rotation == 1;

                    var attributes = smartAllowed ? ReadAtaSmart(handle) : null;
                    if (attributes is not null)
                    {
                        foreach (var pair in attributes)
                        {
                            smart[pair.Key] = pair.Value;
                        }
                    }
                    else if (smartAllowed)
                    {
                        limitations.Add("SMART не прочитан: диск не отдал атрибуты (частая причина — контроллер или права).");
                    }
                    else if (disk.IsSystemDisk)
                    {
                        limitations.Add("SMART на системном диске не читается: доступ только на чтение (SC-005).");
                    }
                }
                else
                {
                    limitations.Add(disk.IsSystemDisk
                        ? $"ATA IDENTIFY на системном диске недоступен без записи (код {ataError}); паспорт взят из IOCTL (SC-005)."
                        : $"ATA IDENTIFY не прочитан (код {ataError}): так бывает за RAID-контроллером, USB-мостом или без прав администратора.");
                }
            }

            if (identifiedMismatch(disk.Model, identifyModel))
            {
                limitations.Add($"Драйвер и паспорт диска называют разные модели: «{disk.Model}» и «{identifyModel}».");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            limitations.Add("Паспорт диска не прочитан: " + ex.Message);
        }
        finally
        {
            Win32Native.CloseHandle(handle);
        }

        if (limitations.Count > 0)
        {
            limited = true;
        }

        return disk with
        {
            IdentifyModel = identifyModel,
            IdentifySerial = identifySerial,
            IdentifyCapacityBytes = identifyCapacity,
            SsdHint = ssdHint,
            Smart = smart,
            Limited = limited,
            Limitations = limitations.Distinct(StringComparer.Ordinal).ToArray(),
        };

        static bool identifiedMismatch(string left, string right) =>
            left.Length > 0 && right.Length > 0 && !string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Finds the disk that holds the Windows volume (FR-012, SC-005).</summary>
    public static int FindSystemDiskNumber()
    {
        string systemDrive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
        return FindDiskNumberForVolume(systemDrive.TrimEnd('\\', '/') + "\\");
    }

    public static int FindDiskNumberForVolume(string mountPoint)
    {
        string path = @"\\.\" + mountPoint.TrimEnd('\\');
        IntPtr handle = DiskNative.OpenDevice(path, 0);
        if (handle == IntPtr.Zero || handle == new IntPtr(-1))
        {
            return -1;
        }

        try
        {
            var output = new byte[8 + (24 * 8)];
            if (!DiskNative.TryIoctl(handle, DiskNative.IoctlVolumeGetVolumeDiskExtents, null, 0, output, out _, out _))
            {
                return -1;
            }

            uint count = BitConverter.ToUInt32(output, 0);
            if (count == 0)
            {
                return -1;
            }

            // VOLUME_DISK_EXTENTS: ULONG NumberOfDiskExtents; DISK_EXTENT Extents[].
            return (int)BitConverter.ToUInt32(output, 8);
        }
        finally
        {
            Win32Native.CloseHandle(handle);
        }
    }

    private static bool TryReadDescriptor(IntPtr handle, out Descriptor descriptor, out long sizeBytes)
    {
        descriptor = default;
        sizeBytes = 0;

        var query = new DiskNative.StoragePropertyQuery
        {
            PropertyId = DiskNative.StorageDeviceProperty,
            QueryType = DiskNative.PropertyStandardQuery,
        };

        var input = DiskNative.ToBytes(query);
        var output = new byte[1024];
        if (!DiskNative.TryIoctl(handle, DiskNative.IoctlStorageQueryProperty, input, input.Length, output, out int returned, out _) || returned < 36)
        {
            return false;
        }

        var header = DiskNative.FromBytes<DiskNative.StorageDeviceDescriptorHeader>(output, 0);
        string model = DiskNative.ReadAscii(output, header.ProductIdOffset);
        string vendor = DiskNative.ReadAscii(output, header.VendorIdOffset);
        string revision = DiskNative.ReadAscii(output, header.ProductRevisionOffset);
        string serial = DiskNative.ReadAscii(output, header.SerialNumberOffset);

        descriptor = new Descriptor(
            string.IsNullOrWhiteSpace(vendor) ? model : $"{vendor} {model}".Trim(),
            revision,
            serial,
            DiskNative.BusName(header.BusType),
            header.RemovableMedia != 0);

        var lengthOutput = new byte[8];
        if (DiskNative.TryIoctl(handle, DiskNative.IoctlDiskGetLengthInfo, null, 0, lengthOutput, out _, out _))
        {
            sizeBytes = BitConverter.ToInt64(lengthOutput, 0);
        }

        return true;
    }

    private static byte[]? QueryNvmeIdentify(IntPtr handle, uint requestValue)
    {
        const int payloadSize = 4096;
        var query = new DiskNative.StoragePropertyQueryProtocol
        {
            PropertyId = DiskNative.StorageAdapterProtocolSpecificProperty,
            QueryType = DiskNative.PropertyStandardQuery,
            ProtocolSpecific = new DiskNative.StorageProtocolSpecificData
            {
                ProtocolType = DiskNative.ProtocolTypeNvme,
                DataType = DiskNative.NvmeDataTypeIdentify,
                ProtocolDataRequestValue = requestValue,
                ProtocolDataRequestSubValue = 0,
                ProtocolDataOffset = (uint)Marshal.SizeOf<DiskNative.StorageProtocolSpecificData>(),
                ProtocolDataLength = payloadSize,
            },
        };

        var input = DiskNative.ToBytes(query);
        var output = new byte[8 + Marshal.SizeOf<DiskNative.StorageProtocolSpecificData>() + payloadSize];

        if (!DiskNative.TryIoctl(handle, DiskNative.IoctlStorageQueryProperty, input, input.Length, output, out int returned, out _) || returned < 48)
        {
            return null;
        }

        var header = DiskNative.FromBytes<DiskNative.StorageProtocolDataDescriptorHeader>(output, 0);
        int offset = 8 + (int)header.ProtocolSpecific.ProtocolDataOffset;
        if (offset <= 8 || offset >= output.Length)
        {
            offset = 8 + Marshal.SizeOf<DiskNative.StorageProtocolSpecificData>();
        }

        int available = Math.Min(payloadSize, output.Length - offset);
        if (available <= 0)
        {
            return null;
        }

        var payload = new byte[available];
        Array.Copy(output, offset, payload, 0, available);
        return payload;
    }

    /// <summary>
    /// Reads a printable-ASCII field. Firmware that returns binary garbage must not be turned into
    /// a model name (a fake "--json" of "????" once got compared against the real model).
    /// </summary>
    private static string? PrintableAscii(byte[] buffer, int offset, int length, int minLength = 4)
    {
        if (offset < 0 || offset + length > buffer.Length)
        {
            return null;
        }

        int end = offset + length;
        while (end > offset && (buffer[end - 1] == 0 || buffer[end - 1] == (byte)' '))
        {
            end--;
        }

        if (end - offset < minLength)
        {
            return null;
        }

        for (int i = offset; i < end; i++)
        {
            if (buffer[i] < 0x20 || buffer[i] > 0x7E)
            {
                return null;
            }
        }

        return Encoding.ASCII.GetString(buffer, offset, end - offset).Trim();
    }

    private static bool IsPrintable(string value, int minLength) =>
        value.Length >= minLength && value.All(c => c is >= (char)0x20 and <= (char)0x7E);

    private static string IdentifyString(byte[] buffer, int offset, int length)
    {
        if (offset < 0 || offset + length > buffer.Length)
        {
            return string.Empty;
        }

        var chars = new char[length / 2];
        for (int i = 0; i < chars.Length; i++)
        {
            chars[i] = (char)((buffer[offset + (i * 2)] << 8) | buffer[offset + (i * 2) + 1]);
        }

        return new string(chars).Trim('\0', ' ');
    }

    private static byte[]? ReadAtaIdentify(IntPtr handle, out int error)
    {
        error = 0;
        const int dataSize = 512;
        int structSize = Marshal.SizeOf<AtaPassThroughEx>();
        var buffer = new byte[structSize + dataSize];

        var request = new AtaPassThroughEx
        {
            Length = (ushort)structSize,
            AtaFlags = 0x02, // ATA_FLAGS_DATA_IN
            PathId = 0,
            TargetId = 0,
            Lun = 0,
            DataTransferLength = dataSize,
            TimeOutValue = 10,
            DataBufferOffset = (ulong)structSize,
        };

        request.CurrentTaskFile = new byte[8];
        request.CurrentTaskFile[5] = 0xA0; // drive 0, LBA mode
        request.CurrentTaskFile[6] = 0xEC; // IDENTIFY DEVICE

        IntPtr memory = Marshal.AllocHGlobal(buffer.Length);
        try
        {
            Marshal.StructureToPtr(request, memory, false);
            if (!Win32Native.DeviceIoControlPointer(handle, DiskNative.IoctlAtaPassThrough, memory, (uint)buffer.Length, memory, (uint)buffer.Length, out _, IntPtr.Zero))
            {
                error = Marshal.GetLastWin32Error();
                return null;
            }

            Marshal.Copy(memory, buffer, 0, buffer.Length);
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }

        var data = new byte[dataSize];
        Array.Copy(buffer, structSize, data, 0, dataSize);
        return data;
    }

    private static Dictionary<string, string>? ReadAtaSmart(IntPtr handle)
    {
        const int dataSize = 512;
        const int outputSize = 16 + dataSize;
        var input = new DiskNative.SendCmdInParams
        {
            BufferSize = dataSize,
            DriveNumber = 0,
            Reserved = new byte[3],
            Drive = new uint[4],
            Reserved2 = new uint[2],
            IrDriveRegs = new DiskNative.IdeRegs
            {
                Features = 0xD5,     // SMART READ DATA
                SectorCount = 0x01,
                SectorNumber = 0x01,
                CylinderLow = 0x4F,
                CylinderHigh = 0xC2,
                DriveHead = 0xA0,
                Command = 0xB0,      // SMART
            },
        };

        var inputBytes = DiskNative.ToBytes(input);
        var output = new byte[outputSize];
        if (!DiskNative.TryIoctl(handle, DiskNative.IoctlSmartRcvDriveData, inputBytes, inputBytes.Length, output, out int returned, out _) || returned < outputSize)
        {
            return null;
        }

        // SENDCMDOUTPARAMS: ULONG cBufferSize; UCHAR bDriverError; UCHAR bIDEStatus;
        // UCHAR Reserved[2]; ULONG dwReserved[2]; UCHAR bBuffer[512].
        if (output[4] != 0)
        {
            return null;
        }

        var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < 30; i++)
        {
            int offset = 16 + 2 + (i * 12);
            byte id = output[offset];
            if (id == 0)
            {
                continue;
            }

            long raw = ReadSmartRaw(output, offset + 5);
            string key = id switch
            {
                5 => "reallocated",
                9 => "powerOnHours",
                194 => "temperature",
                197 => "pending",
                198 => "uncorrectable",
                199 => "crc",
                _ => "attr" + id,
            };

            attributes[key] = raw.ToString();
        }

        return attributes.Count > 0 ? attributes : null;
    }

    private static long ReadSmartRaw(byte[] buffer, int offset)
    {
        long value = 0;
        for (int i = 5; i >= 0; i--)
        {
            value = (value << 8) | buffer[offset + i];
        }

        return value;
    }

    private readonly record struct Descriptor(string Model, string Revision, string Serial, string Bus, bool Removable);

    [StructLayout(LayoutKind.Sequential)]
    private struct AtaPassThroughEx
    {
        public ushort Length;
        public ushort AtaFlags;
        public byte PathId;
        public byte TargetId;
        public byte Lun;
        public byte ReservedAsUchar;
        public uint DataTransferLength;
        public uint TimeOutValue;
        public uint ReservedAsUlong;
        public ulong DataBufferOffset;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public byte[] PreviousTaskFile;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public byte[] CurrentTaskFile;
    }
}
