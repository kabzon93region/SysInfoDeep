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
}
