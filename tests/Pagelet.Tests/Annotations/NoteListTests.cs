using Pagelet.Annotations;
using System.Drawing;

namespace Pagelet.Tests.Annotations;

public sealed class NoteListTests
{
    private static readonly Annotation[] Notes = [Note(0, "b"), Note(0, "a", "Zoe"), Note(0, "c", "Ann"), Note(0, "d", "Zoe"), Note(4, "e")];

    private readonly NoteList _list = new();

    [Test]
    public void Rows_SeveralPagesAndPeople_GroupsByPageThenByPerson() =>
        Assert.That(Shown(), Is.EqualTo(["page 0: 4", "b", "Ann: 1", "c", "Zoe: 2", "a", "d", "page 4: 1", "e"]));

    [Test]
    public void Toggle_PersonAndPage_HidesAndShowsWhatIsBelow()
    {
        _list.Toggle(_list.Rows(Notes)[4]);
        var withoutZoe = Shown();
        _list.Toggle(_list.Rows(Notes)[0]);
        var withoutPage = Shown();
        _list.Toggle(_list.Rows(Notes)[0]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutZoe, Is.EqualTo(["page 0: 4", "b", "Ann: 1", "c", "Zoe: 2", "page 4: 1", "e"]));
            Assert.That(withoutPage, Is.EqualTo(["page 0: 4", "page 4: 1", "e"]));
            Assert.That(Shown(), Is.EqualTo(withoutZoe));
        }
    }

    private string[] Shown() => [.. _list.Rows(Notes).Select(r => r.Note?.Text ?? $"{r.Author ?? $"page {r.Page}"}: {r.Count}")];

    private static Annotation Note(int page, string text, string author = "") => new(1, page, AnnotationKind.Note, RectangleF.Empty, 0, 0, [], text, author);
}