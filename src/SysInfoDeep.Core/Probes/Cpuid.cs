using System.Runtime.Intrinsics.X86;

namespace SysInfoDeep.Core.Probes;

/// <summary>
/// Direct CPUID access in user mode (FR-003). This is the CPU asking itself; no OS table
/// and no driver is involved, so a registry edit cannot change these values.
/// </summary>
internal static class Cpuid
{
    public static bool IsSupported => X86Base.IsSupported;

    public readonly record struct LeafResult(uint Eax, uint Ebx, uint Ecx, uint Edx)
    {
        public static string Ascii(uint value) =>
            new(new[]
            {
                (char)(value & 0xFF),
                (char)((value >> 8) & 0xFF),
                (char)((value >> 16) & 0xFF),
                (char)((value >> 24) & 0xFF),
            });
    }

    public static LeafResult Leaf(uint function, uint subFunction = 0)
    {
        if (!X86Base.IsSupported)
        {
            throw new PlatformNotSupportedException("CPUID is only available on x86/x64.");
        }

        var result = X86Base.CpuId(unchecked((int)function), unchecked((int)subFunction));
        return new LeafResult(
            unchecked((uint)result.Eax),
            unchecked((uint)result.Ebx),
            unchecked((uint)result.Ecx),
            unchecked((uint)result.Edx));
    }
}
