using System;
using NetWasm.IMGUI.Notepad;
using Xunit;

namespace NetWasm.IMGUI.Tests;

public class NotepadTests
{
    [Fact]
    public void UndoRedoAndDirtyTrackingWorkCorrectly()
    {
        var doc = new NotepadDocument();
        doc.NewDocument();
        Assert.False(doc.IsModified);
        Assert.False(doc.CanUndo);

        doc.Buffer.SetText("Alpha");
        doc.RecordEdit();
        Assert.True(doc.IsModified);
        Assert.True(doc.CanUndo);

        doc.Buffer.SetText("Alpha Beta");
        doc.RecordEdit();

        Assert.True(doc.Undo());
        Assert.Equal("Alpha", doc.Buffer.ToString());
        Assert.True(doc.CanRedo);

        Assert.True(doc.Undo());
        Assert.Equal(string.Empty, doc.Buffer.ToString());

        Assert.True(doc.Redo());
        Assert.Equal("Alpha", doc.Buffer.ToString());

        doc.MarkSaved();
        Assert.False(doc.IsModified);
    }

    [Fact]
    public void FindNextFindPreviousAndReplaceAllWorkCaseInsensitively()
    {
        var doc = new NotepadDocument();
        doc.LoadText("notes.txt", "Foo bar foo baz FOO");

        Assert.Equal(3, doc.CountMatches("foo".AsSpan()));

        Assert.True(doc.FindNext("foo".AsSpan(), 1, out int m1, out int l1));
        Assert.Equal(8, m1);
        Assert.Equal(3, l1);

        // Wrap around past end
        Assert.True(doc.FindNext("foo".AsSpan(), 18, out int mWrap, out _));
        Assert.Equal(0, mWrap);

        // FindPrevious wraps around from 0
        Assert.True(doc.FindPrevious("foo".AsSpan(), 0, out int mPrev, out _));
        Assert.Equal(16, mPrev);

        int replaced = doc.ReplaceAll("foo".AsSpan(), "qux".AsSpan());
        Assert.Equal(3, replaced);
        Assert.Equal("qux bar qux baz qux", doc.Buffer.ToString());
        Assert.True(doc.CanUndo);
    }
}
