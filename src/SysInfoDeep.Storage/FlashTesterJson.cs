using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SysInfoDeep.Storage;

/// <summary>A FlashTester <c>list</c> / <c>info</c> entry (only the fields SysInfoDeep uses).</summary>
public sealed class FlashTesterDisk
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("path")]
    public string? Path { get; set; }

    [JsonPropertyName("vendor")]
    public string? Vendor { get; set; }

    [JsonPropertyName("product")]
    public string? Product { get; set; }

    [JsonPropertyName("revision")]
    public string? Revision { get; set; }

    [JsonPropertyName("serial")]
    public string? Serial { get; set; }

    [JsonPropertyName("bus")]
    public string? Bus { get; set; }

    [JsonPropertyName("removable")]
    public bool Removable { get; set; }

    [JsonPropertyName("ssd_hint")]
    public bool? SsdHint { get; set; }

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("sector_size")]
    public int SectorSize { get; set; }

    [JsonPropertyName("usb")]
    public FlashTesterUsb? Usb { get; set; }

    [JsonPropertyName("volumes")]
    public List<FlashTesterVolume>? Volumes { get; set; }

    [JsonPropertyName("protected")]
    public string? Protected { get; set; }

    [JsonPropertyName("instance_id")]
    public string? InstanceId { get; set; }

    [JsonPropertyName("placeholder_serial")]
    public JsonElement? PlaceholderSerial { get; set; }

    [JsonPropertyName("controller")]
    public string? Controller { get; set; }
}

public sealed class FlashTesterUsb
{
    [JsonPropertyName("vid")]
    public string? Vid { get; set; }

    [JsonPropertyName("pid")]
    public string? Pid { get; set; }

    [JsonPropertyName("link")]
    public string? Link { get; set; }

    [JsonPropertyName("slow_link")]
    public bool SlowLink { get; set; }

    [JsonPropertyName("serial")]
    public string? Serial { get; set; }
}

public sealed class FlashTesterVolume
{
    [JsonPropertyName("guid")]
    public string? Guid { get; set; }

    [JsonPropertyName("mount_points")]
    public List<string>? MountPoints { get; set; }

    [JsonPropertyName("label")]
    public string? Label { get; set; }

    [JsonPropertyName("fs")]
    public string? FileSystem { get; set; }

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("free")]
    public long Free { get; set; }
}

/// <summary>A FlashTester result report (<c>probe --json</c> and others).</summary>
public sealed class FlashTesterReport
{
    [JsonPropertyName("tool")]
    public string? Tool { get; set; }

    [JsonPropertyName("command")]
    public string? Command { get; set; }

    [JsonPropertyName("seconds")]
    public double Seconds { get; set; }

    [JsonPropertyName("verdict")]
    public FlashTesterVerdict? Verdict { get; set; }

    [JsonPropertyName("target")]
    public FlashTesterTarget? Target { get; set; }

    [JsonPropertyName("warnings")]
    public List<string>? Warnings { get; set; }

    [JsonPropertyName("notes")]
    public List<string>? Notes { get; set; }

    [JsonPropertyName("read_only")]
    public bool ReadOnly { get; set; }

    [JsonPropertyName("tested")]
    public long Tested { get; set; }

    [JsonPropertyName("probe")]
    public FlashTesterProbe? Probe { get; set; }
}

public sealed class FlashTesterVerdict
{
    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("headline")]
    public string? Headline { get; set; }

    [JsonPropertyName("details")]
    public List<string>? Details { get; set; }
}

public sealed class FlashTesterTarget
{
    [JsonPropertyName("mode")]
    public string? Mode { get; set; }

    [JsonPropertyName("path")]
    public string? Path { get; set; }

    [JsonPropertyName("disk")]
    public JsonElement? Disk { get; set; }

    [JsonPropertyName("claimed")]
    public long Claimed { get; set; }
}

public sealed class FlashTesterProbe
{
    [JsonPropertyName("mode")]
    public string? Mode { get; set; }

    [JsonPropertyName("claimed")]
    public long Claimed { get; set; }

    [JsonPropertyName("usable")]
    public long Usable { get; set; }

    [JsonPropertyName("module")]
    public long? Module { get; set; }

    [JsonPropertyName("finding")]
    public string? Finding { get; set; }

    [JsonPropertyName("seconds")]
    public double Seconds { get; set; }

    [JsonPropertyName("partial")]
    public bool Partial { get; set; }

    [JsonPropertyName("examples")]
    public List<string>? Examples { get; set; }
}

/// <summary>Tolerant JSON parsing for FlashTester output.</summary>
public static class FlashTesterJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public static IReadOnlyList<FlashTesterDisk>? ParseDiskList(string json, out string error)
    {
        error = string.Empty;
        string? payload = ExtractPayload(json, '[', ']');
        if (payload is null)
        {
            error = "FlashTester не вернул JSON-список дисков.";
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<List<FlashTesterDisk>>(payload, Options);
        }
        catch (JsonException ex)
        {
            error = "JSON списка дисков не разобран: " + ex.Message;
            return null;
        }
    }

    public static FlashTesterReport? ParseReport(string json, out string error)
    {
        error = string.Empty;
        string? payload = ExtractPayload(json, '{', '}');
        if (payload is null)
        {
            error = "FlashTester не вернул JSON-отчёт.";
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<FlashTesterReport>(payload, Options);
        }
        catch (JsonException ex)
        {
            error = "JSON отчёта не разобран: " + ex.Message;
            return null;
        }
    }

    /// <summary>Takes the first complete JSON object/array, ignoring any surrounding text.</summary>
    private static string? ExtractPayload(string text, char open, char close)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        int start = text.IndexOf(open);
        if (start < 0)
        {
            return null;
        }

        int depth = 0;
        bool inString = false;
        bool escaped = false;

        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (c == '"')
            {
                inString = true;
                continue;
            }

            if (c == open)
            {
                depth++;
            }
            else if (c == close)
            {
                depth--;
                if (depth == 0)
                {
                    return text.Substring(start, i - start + 1);
                }
            }
        }

        return null;
    }

    public static string Describe(FlashTesterDisk disk)
    {
        string model = string.Join(" ", new[] { disk.Vendor, disk.Product }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var builder = new StringBuilder(model);
        if (disk.Usb?.Link is { Length: > 0 } link)
        {
            builder.Append(" (").Append(link).Append(')');
        }

        return builder.ToString();
    }
}
