using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using SysInfoDeep.Core.Analysis;
using SysInfoDeep.Core.Models;

namespace SysInfoDeep.Core.Report;

/// <summary>
/// Canonical machine-readable snapshot of a check. Its JSON text is what the report hashes,
/// so a reader can recompute the SHA-256 and prove the numbers were not edited afterwards
/// (FR-017, SC-006).
/// </summary>
public sealed record PassportSnapshot
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public required string Tool { get; init; }
    public required string ToolVersion { get; init; }
    public required string GeneratedAtLocal { get; init; }
    public required string GeneratedAtUtc { get; init; }
    public required double DurationSeconds { get; init; }
    public required MachineSnapshot Machine { get; init; }
    public required string OverallVerdict { get; init; }
    public required bool Limited { get; init; }
    public required IReadOnlyList<ComponentSnapshot> Components { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

    public static PassportSnapshot FromPassport(Passport passport)
    {
        return new PassportSnapshot
        {
            Tool = "SysInfoDeep",
            ToolVersion = passport.Machine.ToolVersion,
            GeneratedAtLocal = Format.DateTime(passport.StartedAt.ToLocalTime()),
            GeneratedAtUtc = passport.StartedAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            DurationSeconds = Math.Round(passport.Duration.TotalSeconds, 1),
            OverallVerdict = Format.VerdictWord(passport.Overall),
            Limited = passport.Limited,
            Machine = new MachineSnapshot
            {
                HostName = passport.Machine.HostName,
                Manufacturer = NullIfEmpty(passport.Machine.Manufacturer),
                Model = NullIfEmpty(passport.Machine.Model),
                OsName = passport.Machine.OsName,
                OsVersion = passport.Machine.OsVersion,
                Architecture = passport.Machine.Architecture,
                BiosVersion = NullIfEmpty(passport.Machine.BiosVersion),
                BiosSerial = NullIfEmpty(passport.Machine.BiosSerial),
                BoardSerial = NullIfEmpty(passport.Machine.BoardSerial),
                Elevated = passport.Machine.IsElevated,
                User = passport.Machine.UserName,
                Runtime = passport.Machine.RuntimeVersion,
            },
            Components = passport.Findings.Select(ToSnapshot).ToArray(),
            Notes = passport.Notes,
        };
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static string ComputeHash(string json) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();

    /// <summary>
    /// SHA-256 of a file in lower-case hex; empty when the file cannot be read. The single place
    /// that hashes report files and the bundled FlashTester binary.
    /// </summary>
    public static string ComputeFileHash(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static ComponentSnapshot ToSnapshot(ComponentFinding finding) => new()
    {
        Id = finding.Component.ToString().ToLowerInvariant(),
        Title = finding.Title,
        Verdict = Format.VerdictWord(finding.Verdict),
        Claimed = finding.Claimed,
        Actual = finding.Actual,
        Summary = finding.Summary,
        Limited = finding.Limited,
        Limitations = finding.Limitations,
        Evidence = finding.Evidence.Select(e => new EvidenceSnapshot { Source = e.Source, Detail = e.Detail, Value = e.Value }).ToArray(),
        Raw = finding.Raw,
    };

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    public sealed record MachineSnapshot
    {
        public required string HostName { get; init; }
        public string? Manufacturer { get; init; }
        public string? Model { get; init; }
        public required string OsName { get; init; }
        public required string OsVersion { get; init; }
        public required string Architecture { get; init; }
        public string? BiosVersion { get; init; }
        public string? BiosSerial { get; init; }
        public string? BoardSerial { get; init; }
        public required bool Elevated { get; init; }
        public required string User { get; init; }
        public required string Runtime { get; init; }
    }

    public sealed record ComponentSnapshot
    {
        public required string Id { get; init; }
        public required string Title { get; init; }
        public required string Verdict { get; init; }
        public required string Claimed { get; init; }
        public required string Actual { get; init; }
        public required string Summary { get; init; }
        public required bool Limited { get; init; }
        public IReadOnlyList<string> Limitations { get; init; } = Array.Empty<string>();
        public IReadOnlyList<EvidenceSnapshot> Evidence { get; init; } = Array.Empty<EvidenceSnapshot>();
        public IReadOnlyDictionary<string, string> Raw { get; init; } = new Dictionary<string, string>();
    }

    public sealed record EvidenceSnapshot
    {
        public required string Source { get; init; }
        public required string Detail { get; init; }
        public string? Value { get; init; }
    }
}
