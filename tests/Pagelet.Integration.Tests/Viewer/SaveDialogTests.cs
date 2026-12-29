using Pagelet.Native;
using Pagelet.Viewer;
using System.Drawing;
using System.Runtime.InteropServices;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Integration.Tests.Viewer;

[Apartment(ApartmentState.STA)]
public sealed partial class SaveDialogTests
{
    private const uint WmKeyDown = 0x0100;
    private const uint WmLeftDown = 0x0201;
    private const uint WmLeftUp = 0x0202;
    private const uint WmMouseMove = 0x0200;
    private const uint WmClose = 0x0010;
    private const uint EnabledPopup = 6;
    private const uint RemoveMessage = 1;
    private const int Tab = 0x09;
    private const int Enter = 0x0D;
    private const int Escape = 0x1B;
    private const int RightArrow = 0x27;
    private const int LeftArrow = 0x25;

    private static readonly SaveQuestion Question = new("Unsaved changes", "Save the changes to a.pdf?", "They are lost if you don't save them.", "&Save", "&Don't save");

    private NativeWindow _owner = null!;

    [SetUp]
    public void SetUp()
    {
        ForgetQuitOfEarlierTests();
        _owner = new NativeWindow("Pagelet.Test", new WindowOptions(Style: WINDOW_STYLE.WS_POPUP, Bounds: new Rectangle(100, 100, 800, 600)), (_, _, _) => null);
    }

    [TearDown]
    public void TearDown() => _owner.Dispose();

    [TestCase(new[] { Enter }, "Save")]
    [TestCase(new[] { Tab, Enter }, "Other")]
    [TestCase(new[] { RightArrow, RightArrow, Enter }, "Cancel")]
    [TestCase(new[] { LeftArrow, Enter }, "Cancel")]
    [TestCase(new[] { Escape }, "Cancel")]
    [TestCase(new[] { (int)'X', 'D' }, "Other")]
    [TestCase(new[] { (int)'S' }, "Save")]
    public void Ask_Keys_AnswerWithTheirButton(int[] keys, string expected)
    {
        var answer = Ask(window => Array.ForEach(keys, k => PostMessageW(window, WmKeyDown, k, 0)));

        Assert.That(answer.ToString(), Is.EqualTo(expected));
    }

    [Test]
    public void Ask_Closed_Cancels() => Assert.That(Ask(window => PostMessageW(window, WmClose, 0, 0)), Is.EqualTo(SaveChoice.Cancel));

    [Test]
    public void Ask_ClickOnTheLastButton_CancelsAndGivesTheOwnerBack()
    {
        var wasEnabled = true;

        var answer = Ask(window =>
        {
            wasEnabled = IsWindowEnabled(_owner.Handle);
            _ = GetClientRect(window, out var client);
            var scale = GetDpiForWindow(window) / 96f;
            var at = ((nint)(client.Bottom - (int)(30 * scale)) << 16) | (client.Right - (int)(30 * scale));
            _ = PostMessageW(window, WmMouseMove, 0, at);
            _ = PostMessageW(window, WmLeftDown, 1, at);
            _ = PostMessageW(window, WmLeftUp, 0, at);
        });

        Assert.That((answer, wasEnabled, IsWindowEnabled(_owner.Handle)), Is.EqualTo((SaveChoice.Cancel, false, true)));
    }

    private static void ForgetQuitOfEarlierTests()
    {
        var isLeft = true;
        while (isLeft)
        {
            isLeft = PeekMessageW(out _, 0, 0, 0, RemoveMessage);
        }
    }

    private SaveChoice Ask(Action<nint> act)
    {
        const int Attempts = 3;
        nint owner = _owner.Handle;
        for (var i = 0; i < Attempts; i++)
        {
            using var answered = new ManualResetEventSlim();
            var acting = Task.Run(() =>
            {
                while (!answered.Wait(5))
                {
                    var window = GetWindow(owner, EnabledPopup);
                    if (window != 0 && window != owner && IsWindowVisible(window))
                    {
                        act(window);
                        return true;
                    }
                }

                return false;
            });
            var answer = SaveDialog.Ask(_owner.Handle, Question, isDark: true);
            answered.Set();
            if (acting.Result)
            {
                return answer;
            }
        }

        throw new InvalidOperationException("The dialog was answered by something else.");
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(out Message message, nint window, uint first, uint last, uint remove);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint relation);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowEnabled(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, out ClientSize size);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Message(nint Window, uint Id, nint WParam, nint LParam, uint Time, int X, int Y);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct ClientSize(int Left, int Top, int Right, int Bottom);
}