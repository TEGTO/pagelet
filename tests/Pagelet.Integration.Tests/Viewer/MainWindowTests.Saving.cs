using System.Drawing;
using Pagelet.Annotations;
using Pagelet.Document;
using Pagelet.Native;
using Pagelet.Saving;
using Pagelet.Settings;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;

namespace Pagelet.Integration.Tests.Viewer;

public sealed partial class MainWindowTests
{
    [Test]
    public void DiscardChanges_AfterASave_KeepsWhatWasSavedAndCanBeRedone()
    {
        OpenArticle();
        AddRectangle();
        WithKey(VkControl, () => Key('S'));
        PumpUntil(() => !Notes.CanSave);
        Key(VkF6);
        Notes.Add(new NewAnnotation(AnnotationKind.Rectangle, 0, [new(10, 10), new(50, 50)], 0xFFFF0000, 2));
        Notes.Add(new NewAnnotation(AnnotationKind.Rectangle, 0, [new(60, 60), new(90, 90)], 0xFFFF0000, 2));
        PumpUntil(() => !Notes.IsWaiting);
        var before = Notes.On(0).Length;

        Click(ViewCommand.DiscardChanges);
        PumpUntil(() => !Notes.IsWaiting);
        var (after, isUnsaved) = (Notes.On(0).Length, Notes.HasChanges);
        WithKey(VkControl, () => Key('Y'));
        PumpUntil(() => !Notes.IsWaiting);

        Assert.That((before, after, isUnsaved, Notes.On(0).Length), Is.EqualTo((3, 1, false, 2)));
    }

    private string ChangesPath => Path.Combine(_folder.Path, "changes");

    private string CopyPath => Path.Combine(_folder.Path, "copy.pdf");

    private string[] BookmarkTitles => [.. _window.View!.Bookmarks.Select(b => b.Title)];

    [Test]
    public void Bookmark_AddedOnTwoPages_IsListedInOrderAndRemovedAgain()
    {
        Open(TestPdf.WithPages(5, withContents: true));
        ShowPage(3);
        PressBookmark(1);
        ShowPage(0);
        PressBookmark(2);
        var added = BookmarkTitles;
        WithKey(VkControl, () => Key('B'));
        PumpUntil(() => BookmarkTitles.Length == 1);
        var removed = BookmarkTitles;
        WithKey(VkControl, () => Key('Z'));
        PumpUntil(() => BookmarkTitles.Length == 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(added, Is.EqualTo(["Chapter 1", "Chapter 1"]));
            Assert.That(_window.View!.Bookmarks.Select(b => b.Page), Is.EqualTo([0, 3]));
            Assert.That(removed, Has.Length.EqualTo(1));
            Assert.That(Notes.HasChanges, Is.True);
        }
    }

    [Test]
    public void Bookmark_NoContents_IsNamedAfterThePageAndShownOnIt()
    {
        Open(TestPdf.WithPages(2));
        var before = PagePixels().ToArray();

        PressBookmark(1);
        PumpUntil(() => _window.View!.IsSettled);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BookmarkTitles, Is.EqualTo(["Page 1"]));
            Assert.That(PagePixels().ToArray(), Is.Not.EqualTo(before));
        }
    }

    [Test]
    public void Bookmark_TextSelected_TakesItsNameAndPlace()
    {
        OpenArticle();
        SelectWord();

        PressBookmark(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BookmarkTitles, Is.EqualTo(["quick"]));
            Assert.That(_window.View!.Bookmarks[0].Y, Is.EqualTo(180).Within(12));
        }
    }

    [Test]
    public void BookmarksPanel_MouseOnPencilOrBin_KnowsWhichOne()
    {
        Open(TestPdf.WithPages(2));
        Key(VkF9);
        Click(ViewCommand.ShowBookmarks);
        PressBookmark(1);

        ViewCommand?[] seen = [HoveredAt(100), HoveredAt(60), HoveredAt(25)];

        Assert.That(seen, Is.EqualTo(new ViewCommand?[] { null, ViewCommand.RenameBookmark, ViewCommand.Delete }));

        ViewCommand? HoveredAt(int fromRight)
        {
            SendMessageW(_window.Handle, WmMouseMove, 0, At(BookmarkRow(fromRight)));
            return _window.Hovered;
        }
    }

    [Test]
    public void BookmarksPanel_JumpRenameAndDelete_ChangeTheBookmark()
    {
        Open(TestPdf.WithPages(9));
        Key(VkF9);
        Click(ViewCommand.ShowBookmarks);
        Pump();
        ShowPage(6);
        PressBookmark(1);
        ShowPage(0);

        Drag(BookmarkRow(100), BookmarkRow(100));
        var shown = Viewport.CurrentPage;
        Drag(BookmarkRow(60), BookmarkRow(60));
        Type("!");
        SendMessageW(Editor, WmKeyDown, VkEscape, 0);
        Drag(BookmarkRow(60), BookmarkRow(60));
        SetWindowTextW(Editor, "Мітка");
        SendMessageW(Editor, WmKeyDown, VkReturn, 0);
        PumpUntil(() => BookmarkTitles is ["Мітка"]);
        Drag(BookmarkRow(25), BookmarkRow(25));
        PumpUntil(() => BookmarkTitles.Length == 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shown, Is.EqualTo(6));
            Assert.That(_saved!.SidebarPanel, Is.EqualTo(SidebarPanel.Bookmarks));
        }
    }

    [Test]
    public void BookmarksPanel_ClickElsewhereWhileRenaming_KeepsTheNewName()
    {
        Open(TestPdf.WithPages(9));
        Key(VkF9);
        Click(ViewCommand.ShowBookmarks);
        Pump();
        PressBookmark(1);

        Drag(BookmarkRow(60), BookmarkRow(60));
        SetWindowTextW(Editor, "Start");
        Drag(OnPage(0, 300, 300), OnPage(0, 300, 300));

        Assert.That(() => PumpUntil(() => BookmarkTitles is ["Start"]), Throws.Nothing);
    }

    [Test]
    public void SavingOutsideThePdf_ClosedAndMoved_IsFoundAgainAndNeverAsked()
    {
        var original = TestPdf.Article();
        _changes.IsPreferred = true;
        OpenArticle();
        AddRectangle();
        var isUnsaved = Notes.HasChanges;
        WithKey(VkControl, () => Key('W'));
        var moved = Path.Combine(_folder.Path, "moved.pdf");
        File.Move(FilePath, moved);

        ShowFile(moved);
        PumpUntil(() => Notes.On(0).Length == 1);
        PressBookmark(1);
        WithKey(VkControl, () => Key('S'));
        var notice = _window.View!.Notice;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((isUnsaved, Notes.CanSave, _asked.Count), Is.EqualTo((false, false, 0)));
            Assert.That(notice, Does.Contain("kept on this computer"));
            Assert.That(File.ReadAllBytes(moved), Is.EqualTo(original));
            Assert.That(Directory.GetFiles(ChangesPath), Has.Length.EqualTo(1));
        }
    }

    [Test]
    public void SavingOutsideThePdf_ClosedRightAfterAnEdit_IsKeptAndNotAsked()
    {
        _changes.IsPreferred = true;
        OpenArticle();

        WithKey(VkControl, () => Key('B'));
        WithKey(VkControl, () => Key('W'));
        PumpUntil(() => _window.Tabs.Count == 0);

        Assert.That((_asked.Count, Directory.GetFiles(ChangesPath).Length), Is.EqualTo((0, 1)));
    }

    [TestCase(nameof(SaveChoice.Save), 0, 1)]
    [TestCase(nameof(SaveChoice.Other), 0, 0)]
    [TestCase(nameof(SaveChoice.Cancel), 1, 0)]
    public void CloseTab_RightAfterAnEdit_AsksOnce(string answer, int tabs, int saved)
    {
        OpenArticle();
        _answer = Enum.Parse<SaveChoice>(answer);

        WithKey(VkControl, () => Key('B'));
        WithKey(VkControl, () => Key('W'));
        PumpUntil(() => _asked.Count > 0 && _window.Tabs.Count == tabs);

        using var document = PdfDocument.Open(FilePath);
        Assert.That((_asked.Count, document.ReadBookmarks().Length), Is.EqualTo((1, saved)));
    }

    [Test]
    public void SavingOutsideThePdf_FileDeleted_SaysSoAndSavesACopy()
    {
        _changes.IsPreferred = true;
        OpenArticle();
        File.Delete(FilePath);

        PressBookmark(1);
        var notice = _window.View!.Notice;
        WithKey(VkControl, () => WithKey(VkShift, () => Key('S')));
        PumpUntil(() => File.Exists(CopyPath) && _window.View!.Notice != notice);

        using var copy = PdfDocument.Open(CopyPath);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(notice, Is.EqualTo("Not saved. The file is gone. Ctrl+Shift+S saves a copy."));
            Assert.That(Notes.HasChanges, Is.True);
            Assert.That(copy.ReadBookmarks(), Has.Length.EqualTo(1));
        }
    }

    [Test]
    public void Open_LongPdfWithASavedBookmarkNearItsEnd_ListsItButNotInTheContents()
    {
        Open(TestPdf.WithPages(300, withContents: true), "a.pdf");
        ShowPage(290);
        PressBookmark(1);
        WithKey(VkControl, () => Key('S'));
        PumpUntil(() => !Notes.CanSave);
        WithKey(VkControl, () => Key('W'));

        ShowFile(FilePath);
        Key(VkF9);
        PumpUntil(() => _window.View!.Bookmarks.Count == 1 && _window.View.Contents != null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_window.View!.Bookmarks[0].Page, Is.EqualTo(290));
            Assert.That(TitlesInContents(), Has.None.EqualTo(PdfDocument.BookmarkGroup));
        }
    }

    [Test]
    public void SavingOutsideThePdf_EverythingUndone_LeavesNoFile()
    {
        _changes.IsPreferred = true;
        OpenArticle();
        AddRectangle();
        var kept = Directory.GetFiles(ChangesPath).Length;

        WithKey(VkControl, () => Key('Z'));
        WaitForNotes(0);

        Assert.That((kept, Directory.GetFiles(ChangesPath).Length), Is.EqualTo((1, 0)));
    }

    [Test]
    public void SavingIntoThePdf_TurnedOnAgain_MovesKeptChangesIntoItOnSave()
    {
        _changes.IsPreferred = true;
        OpenArticle();
        AddRectangle();
        WithKey(VkControl, () => Key('W'));
        _changes.IsPreferred = false;

        ShowFile(FilePath);
        PumpUntil(() => Notes.On(0).Length == 1);
        var before = (Notes.CanSave, Notes.HasChanges);
        WithKey(VkControl, () => Key('S'));
        PumpUntil(() => !Notes.CanSave);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.EqualTo((true, false)));
            Assert.That(SavedKinds(), Is.EqualTo([AnnotationKind.Rectangle]));
            Assert.That(Directory.GetFiles(ChangesPath), Is.Empty);
        }
    }

    [Test]
    public void KeptChanges_Unreadable_OpenThePdfWithoutThemAndSaySo()
    {
        _changes.IsPreferred = true;
        OpenArticle();
        AddRectangle();
        WithKey(VkControl, () => Key('W'));
        var kept = Directory.GetFiles(ChangesPath)[0];
        File.WriteAllBytes(kept, [1, 2, 3]);

        ShowFile(FilePath);
        PumpUntil(() => _window.View!.Notice != null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_window.View!.Error, Is.Null);
            Assert.That(Directory.GetFiles(ChangesPath), Is.EqualTo([kept + ".unreadable"]));
        }
    }

    [Test]
    public void ReadOnlyFile_Annotated_IsKeptOutsideWithANotice()
    {
        var content = TestPdf.Article();
        File.SetAttributes(_folder.Write("a.pdf", content), FileAttributes.ReadOnly);
        try
        {
            ShowFile(FilePath);
            Key('R');
            Drag(OnPage(0, 300, 300), OnPage(0, 400, 360));
            WaitForNotes(1);
            var notice = _window.View!.Notice;
            WithKey(VkControl, () => Key('W'));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notice, Does.StartWith("This file is read-only"));
                Assert.That((_window.Tabs.Count, _asked.Count), Is.EqualTo((0, 0)));
                Assert.That(File.ReadAllBytes(FilePath), Is.EqualTo(content));
                Assert.That(Directory.GetFiles(ChangesPath), Has.Length.EqualTo(1));
            }
        }
        finally
        {
            File.SetAttributes(FilePath, FileAttributes.Normal);
        }
    }

    [Test]
    public void SaveCopy_ChosenName_HoldsTheChangesAndLeavesTheTabUnsaved()
    {
        OpenArticle();
        AddRectangle();

        WithKey(VkControl, () => WithKey(VkShift, () => Key('S')));
        PumpUntil(() => _window.View!.Notice != null);

        using var copy = PdfDocument.Open(CopyPath);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(copy.ReadAnnotations(0), Has.Length.EqualTo(1));
            Assert.That(_window.View!.Notice, Is.EqualTo("Saved a copy as copy.pdf."));
            Assert.That(Notes.HasChanges, Is.True);
            Assert.That(SavedKinds(), Is.Empty);
        }
    }

    [TestCase(nameof(SaveChoice.Save), true, false)]
    [TestCase(nameof(SaveChoice.Other), false, true)]
    [TestCase(nameof(SaveChoice.Cancel), false, false)]
    public void Save_SignedPdf_AsksFirst(string answer, bool isSaved, bool isCopied) =>
        AssertAsks(TestPdf.WithSignature(isSigned: true), "signed", answer, isSaved, isCopied);

    [TestCase(nameof(SaveChoice.Save), true, false)]
    [TestCase(nameof(SaveChoice.Other), false, true)]
    [TestCase(nameof(SaveChoice.Cancel), false, false)]
    public void Save_DamagedPdf_AsksFirst(string answer, bool isSaved, bool isCopied) =>
        AssertAsks(TestPdf.WithPages(2)[..^200], "damaged", answer, isSaved, isCopied);

    [Test]
    public void Save_SignedPdfTwice_AsksOnlyOnce()
    {
        Open(TestPdf.WithSignature(isSigned: true), "a.pdf");
        _answer = SaveChoice.Save;
        for (var i = 1; i <= 2; i++)
        {
            PressBookmark(i % 2);
            WithKey(VkControl, () => Key('S'));
            PumpUntil(() => !Notes.CanSave);
        }

        Assert.That(_asked, Has.Count.EqualTo(1));
    }

    [Test]
    public void CloseTab_DamagedPdf_AsksTwiceThenSavesAndCloses()
    {
        Open(TestPdf.WithPages(2)[..^200], "a.pdf");
        PressBookmark(1);
        _answer = SaveChoice.Save;

        WithKey(VkControl, () => Key('W'));
        PumpUntil(() => _window.Tabs.Count == 0);

        using var saved = PdfDocument.Open(FilePath);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_asked, Has.Count.EqualTo(2));
            Assert.That(saved.ReadBookmarks(), Has.Length.EqualTo(1));
            Assert.That(saved.CanSaveIncrementally, Is.True);
        }
    }

    private void AssertAsks(byte[] content, string reason, string answer, bool isSaved, bool isCopied)
    {
        Open(content, "a.pdf");
        PressBookmark(1);
        _answer = Enum.Parse<SaveChoice>(answer);

        WithKey(VkControl, () => Key('S'));
        PumpUntil(() => _asked.Count > 0 && !_window.View!.IsSaving && (!isCopied || File.Exists(CopyPath)));
        Pump();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_asked, Has.Count.EqualTo(1));
            Assert.That(_asked[0], Does.Contain(reason));
            Assert.That(Notes.HasChanges, Is.EqualTo(!isSaved));
            Assert.That(File.ReadAllBytes(FilePath).AsSpan().SequenceEqual(content), Is.EqualTo(!isSaved));
            Assert.That(File.Exists(CopyPath), Is.EqualTo(isCopied));
        }
    }

    private string[] TitlesInContents()
    {
        var contents = _window.View!.Contents!;
        return [.. Enumerable.Range(0, contents.RowCount).Select(row => contents[row].Title)];
    }

    private void PressBookmark(int expected)
    {
        WithKey(VkControl, () => Key('B'));
        PumpUntil(() => BookmarkTitles.Length == expected && _window.View!.IsSettled);
    }

    private void ShowPage(int page)
    {
        Viewport.GoTo(page);
        PumpUntil(() => _window.View!.IsSettled);
    }

    private void ShowFile(string path)
    {
        _window.Open(path);
        _window.Show();
        PumpUntil(() => _window.View!.IsSettled);
    }

    private Point BookmarkRow(int fromRight)
    {
        var rows = _window.View!.BookmarkRows;
        return new Point(_window.PageArea().Left - (int)(fromRight * DpiScale), _window.PageArea().Top + (int)(38 * DpiScale) + (rows.RowHeight / 2));
    }

    [System.Runtime.InteropServices.LibraryImport("user32.dll", StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf16)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool SetWindowTextW(nint window, string text);
}