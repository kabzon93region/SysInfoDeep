using System.Runtime.InteropServices;
using System.Security.Principal;

namespace SysInfoDeep.Core.Native;

/// <summary>Current process elevation; the checks degrade instead of failing when it is false (FR-019).</summary>
public static class Elevation
{
    public static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static string CurrentUserName()
    {
        try
        {
            return Environment.UserDomainName + "\\" + Environment.UserName;
        }
        catch (Exception)
        {
            return Environment.UserName;
        }
    }

    /// <summary>Runs a native call that may throw and returns false instead of propagating.</summary>
    public static bool TryRun(Action action, out string error)
    {
        try
        {
            action();
            error = string.Empty;
            return true;
        }
        catch (Exception ex) when (ex is ExternalException or DllNotFoundException or EntryPointNotFoundException)
        {
            error = ex.Message;
            return false;
        }
    }
}
