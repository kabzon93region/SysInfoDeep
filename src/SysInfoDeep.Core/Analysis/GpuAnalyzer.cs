using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Probes;
using SysInfoDeep.Core.Sku;

namespace SysInfoDeep.Core.Analysis;

/// <summary>
/// GPU verdict (FR-015, FR-016). PCI ids from DXGI are the anchor: a name can be edited,
/// a vendor/device id and the DirectX feature level cannot (without a driver-level lie).
/// </summary>
public static class GpuAnalyzer
{
    public static ComponentFinding Analyze(GpuReport report, SkuDatabase database)
    {
        var evidence = new List<Evidence>();
        var raw = new Dictionary<string, string>(StringComparer.Ordinal);
        var limitations = new List<string>(report.Limitations);
        // DXGI can enumerate the same physical GPU more than once (one entry per display output,
        // each with its own LUID), so physical identity is vendor/device/VRAM/name.
        var adapters = report.Adapters
            .Where(a => !a.IsSoftware)
            .GroupBy(a => $"{a.VendorId:X4}:{a.DeviceId:X4}:{a.DedicatedVideoMemory}:{a.DxgiName}", StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();

        foreach (var adapter in report.Adapters)
        {
            string key = $"dxgi.{adapter.BusName}";
            raw[key + ".name"] = adapter.DxgiName;
            raw[key + ".luid"] = adapter.AdapterLuid.ToString();
            raw[key + ".subsystem"] = adapter.SubSystemId.ToString("X8");
            raw[key + ".revision"] = adapter.Revision.ToString("X2");
            raw[key + ".dedicatedVideoMemoryBytes"] = adapter.DedicatedVideoMemory.ToString();
            raw[key + ".sharedSystemMemoryBytes"] = adapter.SharedSystemMemory.ToString();
            raw[key + ".featureLevel"] = adapter.FeatureLevel;
            raw[key + ".software"] = adapter.IsSoftware.ToString();
            raw[key + ".pnpDeviceId"] = adapter.PnpDeviceId;
            raw[key + ".claimedName"] = adapter.ClaimedName;
            raw[key + ".driverVersion"] = adapter.DriverVersion;
        }

        // WMI describes the same adapters from the other side (driver, WDDM version, PNP id).
        // Keep it in the raw section: the probe paid for it, and the report is where a dispute
        // is decided, so dropping it silently would lose evidence.
        foreach (var pair in report.Raw)
        {
            raw[pair.Key] = pair.Value;
        }

        if (adapters.Count == 0)
        {
            return new ComponentFinding
            {
                Component = ComponentId.Gpu,
                Title = "Видеокарта",
                Verdict = Verdict.Unknown,
                Claimed = "нет данных",
                Actual = "DXGI не нашёл видеокарту",
                Summary = "Видеокарту не удалось опросить (возможно, удалённый рабочий стол или нет драйвера).",
                Evidence = evidence,
                Raw = raw,
                Limited = true,
                Limitations = limitations.Count > 0 ? limitations : new[] { "DXGI не вернул ни одного адаптера." },
            };
        }

        var primary = adapters.OrderByDescending(a => a.DedicatedVideoMemory).First();
        var verdict = Verdict.Ok;
        var summaries = new List<string>();

        foreach (var adapter in adapters)
        {
            var known = database.FindGpu(adapter.VendorId, adapter.DeviceId);
            string claimed = string.IsNullOrWhiteSpace(adapter.ClaimedName) ? adapter.DxgiName : adapter.ClaimedName;
            bool highEndClaim = LooksHighEnd(claimed);
            long vram = adapter.DedicatedVideoMemory;

            evidence.Add(new Evidence("DXGI",
                $"{adapter.DxgiName}: PCI {adapter.BusName}, видеопамять {Format.BytesBinary(vram)}, {adapter.FeatureLevel} " +
                "(уровень Direct3D 11; полная поддержка DirectX 12 отдельно не проверяется)."));
            if (!string.IsNullOrWhiteSpace(adapter.ClaimedName) && adapter.ClaimedName != adapter.DxgiName)
            {
                evidence.Add(new Evidence("Имя в Windows", adapter.ClaimedName));
            }

            if (known is not null)
            {
                evidence.Add(new Evidence("Офлайн-база", $"PCI {adapter.BusName} — это {known.Name}."));

                if (known.Class == SkuClass.Low && highEndClaim)
                {
                    verdict = Verdict.Fake;
                    summaries.Add($"Видеокарта называется «{claimed}», но по PCI-идентификатору {adapter.BusName} это {known.Name}.");
                    continue;
                }

                if (!NameComparison.SharesModelToken(claimed, known.Name))
                {
                    if (verdict < Verdict.Suspicious)
                    {
                        verdict = Verdict.Suspicious;
                    }

                    summaries.Add($"Имя «{claimed}» не совпадает с моделью по PCI-идентификатору ({known.Name}).");
                }

                if (known.VramBytes > 0 && vram > 0 && vram < known.VramBytes / 2)
                {
                    if (verdict < Verdict.Suspicious)
                    {
                        verdict = Verdict.Suspicious;
                    }

                    summaries.Add($"У {known.Name} обычно {Format.BytesBinary(known.VramBytes)} видеопамяти, а система отдаёт {Format.BytesBinary(vram)}.");
                }
            }
            else
            {
                evidence.Add(new Evidence("Офлайн-база", $"PCI {adapter.BusName} в seed-базе отсутствует."));
                limitations.Add($"Видеокарта {adapter.BusName} отсутствует в базе: проверены только уровень D3D11 и объём видеопамяти.");

                if (highEndClaim && vram > 0 && vram < 4_000_000_000L)
                {
                    if (verdict < Verdict.Suspicious)
                    {
                        verdict = Verdict.Suspicious;
                    }

                    summaries.Add($"Заявлена мощная видеокарта «{claimed}», но видеопамяти всего {Format.BytesBinary(vram)}.");
                }
            }

            if (highEndClaim && adapter.FeatureLevelRaw > 0 && adapter.FeatureLevelRaw < 0xB000)
            {
                if (verdict < Verdict.Suspicious)
                {
                    verdict = Verdict.Suspicious;
                }

                summaries.Add($"Заявлена «{claimed}», но она поддерживает только {adapter.FeatureLevel}.");
            }
        }

        string claimedPrimary = string.IsNullOrWhiteSpace(primary.ClaimedName) ? primary.DxgiName : primary.ClaimedName;
        string actualPrimary = $"{primary.DxgiName} (PCI {primary.BusName}), видеопамять {Format.BytesBinary(primary.DedicatedVideoMemory)}, {primary.FeatureLevel}";

        string summary = summaries.Count > 0
            ? summaries[0]
            : $"Видеокарта соответствует PCI-идентификатору: {primary.DxgiName}, {Format.BytesBinary(primary.DedicatedVideoMemory)} видеопамяти, {primary.FeatureLevel}.";

        return new ComponentFinding
        {
            Component = ComponentId.Gpu,
            Title = "Видеокарта",
            Verdict = verdict,
            Claimed = claimedPrimary,
            Actual = actualPrimary,
            Summary = summary,
            Evidence = evidence,
            Raw = raw,
            Limited = limitations.Count > 0,
            Limitations = limitations,
        };
    }

    private static bool LooksHighEnd(string name)
    {
        string upper = name.ToUpperInvariant();
        return upper.Contains("RTX 40", StringComparison.Ordinal)
            || upper.Contains("RTX 30", StringComparison.Ordinal)
            || upper.Contains("RTX 20", StringComparison.Ordinal)
            || upper.Contains("RX 7", StringComparison.Ordinal)
            || upper.Contains("RX 6", StringComparison.Ordinal)
            || upper.Contains("RADEON PRO", StringComparison.Ordinal)
            || upper.Contains("QUADRO", StringComparison.Ordinal)
            || upper.Contains("ARC A7", StringComparison.Ordinal);
    }
}
