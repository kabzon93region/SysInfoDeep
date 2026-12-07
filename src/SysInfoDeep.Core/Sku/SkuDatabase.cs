using System.Text.Json;
using System.Text.Json.Serialization;
using SysInfoDeep.Core.Probes;

namespace SysInfoDeep.Core.Sku;

/// <summary>Rough market class of a part; used to compare a claim with reality.</summary>
public enum SkuClass
{
    Unknown = 0,
    Low = 1,
    Mid = 2,
    High = 3,
}

/// <summary>Plain-language facts about a silicon family, so the reader does not have to search the web.</summary>
public sealed record CpuDetails
{
    public string Codename { get; init; } = string.Empty;
    public int Year { get; init; }
    public string Graphics { get; init; } = string.Empty;
    public string Memory { get; init; } = string.Empty;
    public string Tdp { get; init; } = string.Empty;

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Codename) && Year <= 0 && string.IsNullOrWhiteSpace(Graphics)
        && string.IsNullOrWhiteSpace(Memory) && string.IsNullOrWhiteSpace(Tdp);
}

/// <summary>
/// One concrete model inside a silicon family (for example Celeron J4105: 4 cores, 1.5 GHz).
/// Cores and clock narrow the signature down to a short list of candidates when the firmware
/// hides or rewrites the model name.
/// </summary>
public sealed record CpuSku
{
    public required string Name { get; init; }
    public int Cores { get; init; }
    public int Threads { get; init; }
    public int BaseMhz { get; init; }
}

/// <summary>CPUID signature range: family/model tell the silicon family, not the exact SKU.</summary>
public sealed record CpuSignature
{
    public required string Vendor { get; init; }
    public required int Family { get; init; }
    public required int Model { get; init; }
    public required string Name { get; init; }
    public IReadOnlyList<string> MarketingNames { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Model prefixes accepted for this silicon family (for example "I5-6" for Skylake-U).
    /// Needed because one signature covers dozens of SKUs; a prefix keeps unlisted models of the
    /// same family from being reported as a contradiction.
    /// </summary>
    public IReadOnlyList<string> NamePrefixes { get; init; } = Array.Empty<string>();
    public int CoresMin { get; init; }
    public int CoresMax { get; init; }
    public int ThreadsMin { get; init; }
    public int ThreadsMax { get; init; }
    public long L3MinBytes { get; init; }
    public long L3MaxBytes { get; init; }
    public SkuClass Class { get; init; }
    public string Market { get; init; } = "unknown";
    public string Note { get; init; } = string.Empty;

    /// <summary>Codename, year and typical hardware of the family; empty when not researched yet.</summary>
    public CpuDetails? Details { get; init; }

    /// <summary>Models known to use this silicon, used to name the exact chip when possible.</summary>
    public IReadOnlyList<CpuSku> Skus { get; init; } = Array.Empty<CpuSku>();

    public bool Matches(string vendor, int family, int model) =>
        string.Equals(Vendor, vendor, StringComparison.OrdinalIgnoreCase) && Family == family && Model == model;

    public bool CoresInRange(int cores) => cores >= CoresMin && cores <= CoresMax;

    public bool L3InRange(long l3) => l3 >= L3MinBytes && l3 <= L3MaxBytes;

    public bool MentionsName(string name)
    {
        var tokens = NameComparison.ModelTokens(name);
        return MarketingNames.Any(marketing =>
                   tokens.Any(token => string.Equals(token, marketing, StringComparison.OrdinalIgnoreCase)))
               || NamePrefixes.Any(prefix =>
                   tokens.Any(token => token.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));
    }
}

/// <summary>A common seller claim: marketing name plus the minimum plausible hardware.</summary>
public sealed record CpuClaim
{
    public required string Name { get; init; }
    public IReadOnlyList<string> Tokens { get; init; } = Array.Empty<string>();
    public int MinCores { get; init; }
    public int MinThreads { get; init; }
    public long MinL3Bytes { get; init; }
    public SkuClass Class { get; init; }

    public bool Matches(string name)
    {
        var tokens = NameComparison.ModelTokens(name);
        return Tokens.Any(claim => tokens.Contains(claim, StringComparer.OrdinalIgnoreCase));
    }
}

/// <summary>GPU identity by PCI vendor/device id.</summary>
public sealed record GpuEntry
{
    public required uint VendorId { get; init; }
    public required uint DeviceId { get; init; }
    public required string Name { get; init; }
    public long VramBytes { get; init; }
    public SkuClass Class { get; init; }
    public string Vendor { get; init; } = string.Empty;
}

/// <summary>
/// Offline SKU database (FR-005, FR-015). Embedded in the exe as JSON, no network access.
/// </summary>
public sealed class SkuDatabase
{
    private static readonly Lazy<SkuDatabase> LazyDefault = new(LoadEmbedded);

    private readonly List<CpuSignature> _signatures;
    private readonly List<CpuClaim> _claims;
    private readonly List<GpuEntry> _gpus;

    private SkuDatabase(int version, string updated, List<CpuSignature> signatures, List<CpuClaim> claims, List<GpuEntry> gpus)
    {
        Version = version;
        Updated = updated;
        _signatures = signatures;
        _claims = claims;
        _gpus = gpus;
    }

    public static SkuDatabase Default => LazyDefault.Value;

    public int Version { get; }

    public string Updated { get; }

    public IReadOnlyList<CpuSignature> CpuSignatures => _signatures;

    public IReadOnlyList<CpuClaim> CpuClaims => _claims;

    public IReadOnlyList<GpuEntry> Gpus => _gpus;

    public CpuSignature? FindSignature(string vendor, int family, int model) =>
        _signatures.FirstOrDefault(s => s.Matches(vendor, family, model));

    public CpuClaim? FindClaim(string name) => _claims.FirstOrDefault(c => c.Matches(name));

    public GpuEntry? FindGpu(uint vendorId, uint deviceId) =>
        _gpus.FirstOrDefault(g => g.VendorId == vendorId && g.DeviceId == deviceId);

    /// <summary>Parses the embedded JSON; exposed for tests.</summary>
    public static SkuDatabase LoadFromJson(string json)
    {
        var document = JsonSerializer.Deserialize<DatabaseDocument>(json, JsonOptions)
            ?? throw new InvalidOperationException("SKU database is empty.");

        var signatures = (document.CpuSignatures ?? Array.Empty<CpuSignature>()).ToList();
        var claims = (document.CpuClaims ?? Array.Empty<CpuClaim>()).ToList();
        var gpus = (document.Gpus ?? Array.Empty<GpuEntry>()).ToList();

        if (signatures.Count == 0 && claims.Count == 0 && gpus.Count == 0)
        {
            throw new InvalidOperationException("SKU database has no entries.");
        }

        return new SkuDatabase(document.Version, document.Updated ?? string.Empty, signatures, claims, gpus);
    }

    private static SkuDatabase LoadEmbedded()
    {
        using var stream = typeof(SkuDatabase).Assembly.GetManifestResourceStream("SysInfoDeep.Core.sku.json")
            ?? throw new InvalidOperationException("Embedded SKU database SysInfoDeep.Core.sku.json is missing.");
        using var reader = new StreamReader(stream);
        return LoadFromJson(reader.ReadToEnd());
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: true) },
    };

    private sealed class DatabaseDocument
    {
        public int Version { get; set; }

        public string? Updated { get; set; }

        [JsonPropertyName("cpuSignatures")]
        public CpuSignature[]? CpuSignatures { get; set; }

        [JsonPropertyName("cpuClaims")]
        public CpuClaim[]? CpuClaims { get; set; }

        [JsonPropertyName("gpus")]
        public GpuEntry[]? Gpus { get; set; }
    }
}
