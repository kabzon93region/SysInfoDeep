using SysInfoDeep.Core.Storage;

namespace SysInfoDeep.Storage;

/// <summary>Decision of the safety gate in front of any destructive disk operation.</summary>
public sealed record GuardDecision(bool Allowed, string Reason);

/// <summary>
/// Refuses to touch a disk that holds Windows or is protected by FlashTester (FR-012, SC-005).
/// The guard is deliberately redundant: FlashTester refuses system disks on its own, and so do we.
/// </summary>
public static class SystemDiskGuard
{
    public const string ConsentFlag = "--i-understand-data-loss";

    public static GuardDecision Check(DiskInfo disk, bool consentGiven)
    {
        if (disk.IsSystemDisk)
        {
            return new GuardDecision(false, "Это системный диск (на нём Windows). Запись на него запрещена всегда — SC-005.");
        }

        if (!string.IsNullOrWhiteSpace(disk.Protection))
        {
            return new GuardDecision(false, $"Диск защищён: {disk.Protection}. Запись на него не выполняется.");
        }

        if (disk.Removable == false && string.Equals(disk.Bus, "Virtual", StringComparison.OrdinalIgnoreCase))
        {
            return new GuardDecision(false, "Виртуальный диск без съёмного носителя: проверка объёма не выполняется.");
        }

        if (!consentGiven)
        {
            return new GuardDecision(false, $"Нужно явное подтверждение разрушительной проверки: {ConsentFlag}.");
        }

        return new GuardDecision(true, "Диск не системный, согласие получено: можно проверять реальный объём.");
    }
}
