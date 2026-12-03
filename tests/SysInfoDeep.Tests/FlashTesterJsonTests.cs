using SysInfoDeep.Storage;
using Xunit;

namespace SysInfoDeep.Tests;

/// <summary>FlashTester JSON parsing (FR-009, FR-011): the field names come from v0.4.1 output.</summary>
public sealed class FlashTesterJsonTests
{
    private const string ListJson = """
    [
      {
        "id": "3",
        "path": "\\\\.\\PhysicalDrive3",
        "vendor": "",
        "product": "jingsha SSD 128GB",
        "revision": "SN12345",
        "serial": "ABC123",
        "bus": "NVMe",
        "removable": false,
        "ssd_hint": true,
        "size": 128035676160,
        "sector_size": 512,
        "usb": null,
        "volumes": [
          {
            "guid": "\\\\?\\Volume{abc}\\",
            "mount_points": ["C:\\"],
            "label": "System",
            "fs": "NTFS",
            "size": 128000000000,
            "free": 50000000000,
            "extents": [["3", 1048576, 128000000000]]
          }
        ],
        "protected": "system disk (holds C:\\Windows)",
        "instance_id": "SCSI\\DISK&VEN_JINGSHA",
        "placeholder_serial": null,
        "controller": "",
        "card": null
      }
    ]
    """;

    private const string ProbeJson = """
    {
      "tool": "FlashTester 0.4.1",
      "command": "probe",
      "started": "2026-12-03 12:00:00",
      "finished": "2026-12-03 12:02:00",
      "seconds": 120.5,
      "target": { "mode": "raw", "path": null, "disk": null, "volume": null, "claimed": 2000398934016 },
      "verdict": {
        "status": "fake",
        "headline": "The drive stores less than it claims.",
        "details": ["Only about 64.00 GB really stores data (3.2% of the claimed 2.00 TB)."]
      },
      "warnings": ["USB 2 link"],
      "notes": [],
      "read_only": false,
      "tested": 4096000,
      "probe": {
        "mode": "raw",
        "claimed": 2000398934016,
        "step": 1073741824,
        "block": 4096,
        "positions": [0, 1073741824],
        "status": "ox",
        "bad": 1,
        "first_bad": 65536000000,
        "usable": 64000000000,
        "module": 64000000000,
        "finding": "fake",
        "seconds": 120.5,
        "examples": ["Data written at 1.00 TB came back with the tag of 0 B."]
      }
    }
    """;

    [Fact]
    public void ParsesDiskList()
    {
        var disks = FlashTesterJson.ParseDiskList(ListJson, out string error);

        Assert.NotNull(disks);
        Assert.Equal(string.Empty, error);
        var disk = Assert.Single(disks!);
        Assert.Equal("3", disk.Id);
        Assert.Equal("jingsha SSD 128GB", disk.Product);
        Assert.Equal("NVMe", disk.Bus);
        Assert.Equal(128035676160, disk.Size);
        Assert.Equal("system disk (holds C:\\Windows)", disk.Protected);
        Assert.True(disk.SsdHint);
    }

    [Fact]
    public void ParsesProbeReport()
    {
        var report = FlashTesterJson.ParseReport(ProbeJson, out string error);

        Assert.NotNull(report);
        Assert.Equal(string.Empty, error);
        Assert.Equal("fake", report!.Verdict!.Status);
        Assert.Equal(64_000_000_000, report.Probe!.Usable);
        Assert.Equal(2_000_398_934_016, report.Probe.Claimed);
        Assert.Equal(120.5, report.Seconds);
        Assert.Equal("USB 2 link", Assert.Single(report.Warnings!));
    }

    [Fact]
    public void ToleratesSurroundingText()
    {
        var report = FlashTesterJson.ParseReport("starting...\n" + ProbeJson + "\ndone", out string error);

        Assert.NotNull(report);
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void BadJsonReturnsError()
    {
        var report = FlashTesterJson.ParseReport("no json here", out string error);

        Assert.Null(report);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}

public sealed class StorageInventoryMappingTests
{
    [Fact]
    public void MapsFlashTesterEntries_AndMarksSystemDisk()
    {
        var entries = new[]
        {
            new FlashTesterDisk
            {
                Id = "0",
                Vendor = "Netac",
                Product = "OnlyDisk",
                Bus = "USB",
                Size = 62_914_560_000,
                Removable = true,
                Protected = "system disk (holds C:\\Windows)",
                Volumes = new List<FlashTesterVolume>
                {
                    new() { MountPoints = new List<string> { "C:\\" }, Label = "System" },
                },
            },
            new FlashTesterDisk
            {
                Id = "1",
                Vendor = "Samsung",
                Product = "SSD 980",
                Bus = "NVMe",
                Size = 500_107_862_016,
                Volumes = new List<FlashTesterVolume>
                {
                    new() { MountPoints = new List<string> { "D:\\" }, Label = "Data" },
                },
            },
        };

        var disks = StorageInventory.MapDisks(entries, "C:");

        Assert.Equal(2, disks.Count);
        Assert.True(disks[0].IsSystemDisk);
        Assert.False(disks[1].IsSystemDisk);
        Assert.Equal("Netac OnlyDisk", disks[0].Model);
        Assert.Equal(new[] { "C:\\" }, disks[0].Volumes);
    }

    [Fact]
    public void SharedVolumeOnTwoDisks_AddsLimitation()
    {
        // A Storage Space / dynamic disk shows one volume on several physical disks.
        var entries = new[]
        {
            new FlashTesterDisk
            {
                Id = "1",
                Vendor = "WDC",
                Product = "WD5000LPLX",
                Bus = "SATA",
                Size = 500_107_862_016,
                Volumes = new List<FlashTesterVolume> { new() { MountPoints = new List<string> { "R:\\" } } },
            },
            new FlashTesterDisk
            {
                Id = "2",
                Vendor = "WDC",
                Product = "WD5000LPLX",
                Bus = "SATA",
                Size = 500_107_862_016,
                Volumes = new List<FlashTesterVolume> { new() { MountPoints = new List<string> { "R:\\" } } },
            },
        };

        var disks = StorageInventory.MapDisks(entries, "C:");

        Assert.All(disks, disk => Assert.True(disk.Limited));
        Assert.All(disks, disk => Assert.Contains(disk.Limitations, item => item.Contains("нескольких дисках", StringComparison.Ordinal)));
    }
}
