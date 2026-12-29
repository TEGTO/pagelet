using Pagelet.Native;
using System.Runtime.InteropServices;

namespace Pagelet.Integration.Tests.Native;

[NonParallelizable]
public sealed partial class ShellTests
{
    private const uint AllAccess = 0x37F;
    private const uint UnicodeText = 13;

    private nint _userStation;
    private nint _ownStation;

    [SetUp]
    public void UseAPrivateClipboard()
    {
        _userStation = GetProcessWindowStation();
        _ownStation = CreateWindowStationW(null, 0, AllAccess, 0);
        Assert.That(SetProcessWindowStation(_ownStation), Is.True);
    }

    [TearDown]
    public void ReturnToTheUsersClipboard()
    {
        _ = SetProcessWindowStation(_userStation);
        _ = CloseWindowStation(_ownStation);
    }

    [Test]
    public void CopyText_AnyLanguage_ReachesTheClipboard()
    {
        var copied = Shell.CopyText(default, "Page, сторінка, 日本語");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(copied, Is.True);
            Assert.That(ReadClipboard(), Is.EqualTo("Page, сторінка, 日本語"));
        }
    }

    private static string? ReadClipboard()
    {
        Assert.That(OpenClipboard(0), Is.True);
        try
        {
            var memory = GetClipboardData(UnicodeText);
            var text = Marshal.PtrToStringUni(GlobalLock(memory));
            _ = GlobalUnlock(memory);
            return text;
        }
        finally
        {
            _ = CloseClipboard();
        }
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetProcessWindowStation();

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowStationW(string? name, uint flags, uint access, nint security);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessWindowStation(nint station);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseWindowStation(nint station);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint owner);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll")]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalLock(nint memory);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint memory);
}