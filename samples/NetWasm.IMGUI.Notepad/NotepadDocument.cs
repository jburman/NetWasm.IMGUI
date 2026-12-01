using System;
using System.Collections.Generic;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.Notepad;

/// <summary>
/// Pure document state, bounded Undo/Redo stack, and Find/Replace engine for the Notepad sample.
/// </summary>
public sealed class NotepadDocument
{
    private const int MaxUndoSteps = 64;

    private readonly List<string> _undoStack = new();
    private readonly List<string> _redoStack = new();
    private string _lastCommittedText = string.Empty;

    public ImGuiTextBuffer Buffer { get; } = new(1024);
    public string FileName { get; set; } = "untitled.txt";
    public bool IsModified { get; private set; }
    public bool WordWrap { get; set; } = true;
    public float FontSize { get; set; } = 14f;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public NotepadDocument()
    {
        LoadSampleDocument();
    }

    public void NewDocument()
    {
        Buffer.Clear();
        FileName = "untitled.txt";
        IsModified = false;
        _undoStack.Clear();
        _redoStack.Clear();
        _lastCommittedText = string.Empty;
    }

    public void LoadText(string fileName, string content)
    {
        Buffer.SetText(content);
        FileName = string.IsNullOrWhiteSpace(fileName) ? "untitled.txt" : fileName;
        IsModified = false;
        _undoStack.Clear();
        _redoStack.Clear();
        _lastCommittedText = Buffer.ToString();
    }

    public void LoadSampleDocument()
    {
        const string sample =
            "# NetWasm.IMGUI Notepad\n\n" +
            "Welcome to a pure C# + WebGPU notepad compiled to WebAssembly via NetWasm!\n\n" +
            "Keyboard Shortcuts:\n" +
            "  Ctrl+F   Toggle Find & Replace bar\n" +
            "  Ctrl+Z   Undo\n" +
            "  Ctrl+Y   Redo\n" +
            "  Ctrl+A   Select All\n" +
            "  Ctrl+C/X/V  Copy / Cut / Paste\n" +
            "  Shift+Arrows / Home / End  Extend Selection\n\n" +
            "Features:\n" +
            "- Zero-allocation rendering of text buffers & line numbers\n" +
            "- Word wrap toggle, font scaling, dark/light theme\n" +
            "- Open local .txt files & Save/Download changes\n";

        LoadText("welcome.txt", sample);
    }

    public void MarkSaved()
    {
        IsModified = false;
    }

    public void RecordEdit()
    {
        string current = Buffer.ToString();
        if (current == _lastCommittedText) return;

        if (_undoStack.Count >= MaxUndoSteps)
        {
            _undoStack.RemoveAt(0);
        }
        _undoStack.Add(_lastCommittedText);
        _redoStack.Clear();
        _lastCommittedText = current;
        IsModified = true;
    }

    public bool Undo()
    {
        if (_undoStack.Count == 0) return false;
        string prev = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        _redoStack.Add(_lastCommittedText);
        _lastCommittedText = prev;
        Buffer.SetText(prev);
        IsModified = true;
        return true;
    }

    public bool Redo()
    {
        if (_redoStack.Count == 0) return false;
        string next = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        _undoStack.Add(_lastCommittedText);
        _lastCommittedText = next;
        Buffer.SetText(next);
        IsModified = true;
        return true;
    }

    public int CountMatches(ReadOnlySpan<char> query)
    {
        if (query.IsEmpty || Buffer.Length < query.Length) return 0;
        var text = Buffer.AsSpan();
        int count = 0;
        int pos = 0;
        while (pos <= text.Length - query.Length)
        {
            int rel = text.Slice(pos).IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (rel < 0) break;
            count++;
            pos += rel + query.Length;
        }
        return count;
    }

    public bool FindNext(ReadOnlySpan<char> query, int startIndex, out int matchStart, out int matchLength)
    {
        matchStart = -1;
        matchLength = 0;
        if (query.IsEmpty || Buffer.Length < query.Length) return false;

        var text = Buffer.AsSpan();
        int start = Math.Clamp(startIndex, 0, text.Length);
        int rel = text.Slice(start).IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (rel >= 0)
        {
            matchStart = start + rel;
            matchLength = query.Length;
            return true;
        }

        // Wrap around from start of document
        rel = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (rel >= 0)
        {
            matchStart = rel;
            matchLength = query.Length;
            return true;
        }
        return false;
    }

    public bool FindPrevious(ReadOnlySpan<char> query, int beforeIndex, out int matchStart, out int matchLength)
    {
        matchStart = -1;
        matchLength = 0;
        if (query.IsEmpty || Buffer.Length < query.Length) return false;

        var text = Buffer.AsSpan();
        int limit = Math.Clamp(beforeIndex, 0, text.Length);
        int rel = text.Slice(0, limit).LastIndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (rel >= 0)
        {
            matchStart = rel;
            matchLength = query.Length;
            return true;
        }

        // Wrap around from end of document
        rel = text.LastIndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (rel >= 0)
        {
            matchStart = rel;
            matchLength = query.Length;
            return true;
        }
        return false;
    }

    public bool ReplaceSelectionIfMatches(int selStart, int selEnd, ReadOnlySpan<char> query, ReadOnlySpan<char> replacement)
    {
        if (query.IsEmpty) return false;
        int a = Math.Clamp(Math.Min(selStart, selEnd), 0, Buffer.Length);
        int b = Math.Clamp(Math.Max(selStart, selEnd), 0, Buffer.Length);
        if (b - a != query.Length) return false;

        if (!Buffer.Slice(a, b - a).Equals(query, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        RecordEdit();
        Buffer.ReplaceRange(a, b - a, replacement);
        RecordEdit();
        return true;
    }

    public int ReplaceAll(ReadOnlySpan<char> query, ReadOnlySpan<char> replacement)
    {
        if (query.IsEmpty || Buffer.Length < query.Length) return 0;

        int count = 0;
        int pos = 0;
        bool pushedSnapshot = false;

        while (pos <= Buffer.Length - query.Length)
        {
            int rel = Buffer.AsSpan().Slice(pos).IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (rel < 0) break;

            if (!pushedSnapshot)
            {
                RecordEdit();
                pushedSnapshot = true;
            }

            int matchAt = pos + rel;
            Buffer.ReplaceRange(matchAt, query.Length, replacement);
            count++;
            pos = matchAt + replacement.Length;
        }

        if (count > 0)
        {
            RecordEdit();
        }
        return count;
    }
}
