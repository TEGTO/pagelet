using Windows.Win32;
using Windows.Win32.NetworkManagement.NetManagement;

namespace Pagelet.Native;

internal static unsafe class Account
{
    private const uint WithFullName = 10;

    private static readonly Lazy<string> Current = new(() => FullName() is { Length: > 0 } name ? name : Environment.UserName);

    // As in Okular: the full name of the Windows account, or else the name it signs in with.
    public static string Name => Current.Value;

    private static string? FullName()
    {
        byte* found = null;
        fixed (char* user = Environment.UserName)
        {
            if (PInvoke.NetUserGetInfo(null, user, WithFullName, &found) != 0)
            {
                return null; // an account of a domain
            }
        }

        var name = ((USER_INFO_10*)found)->usri10_full_name.ToString();
        _ = PInvoke.NetApiBufferFree(found);
        return name.Trim();
    }
}