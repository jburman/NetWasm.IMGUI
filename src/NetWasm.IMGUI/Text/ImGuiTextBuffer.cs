using System;

namespace NetWasm.IMGUI.Text;

/// <summary>
/// Growable pooled char[] buffer for zero-allocation rendering and in-place editing.
/// </summary>
public sealed class ImGuiTextBuffer
{
    private char[] _chars;
    private int _length;
    private int _version;

    public ImGuiTextBuffer(int initialCapacity = 256)
    {
        _chars = new char[Math.Max(16, initialCapacity)];
    }

    public ImGuiTextBuffer(string initialText)
    {
        _chars = new char[Math.Max(64, (initialText?.Length ?? 0) * 2)];
        if (!string.IsNullOrEmpty(initialText))
        {
            initialText.AsSpan().CopyTo(_chars);
            _length = initialText.Length;
        }
    }

    public int Length => _length;
    public int Version => _version;
    public ReadOnlySpan<char> AsSpan() => _chars.AsSpan(0, _length);
    public ReadOnlySpan<char> Slice(int start, int length) => _chars.AsSpan(start, length);

    public char this[int index] => _chars[index];

    public void Clear()
    {
        _length = 0;
        _version++;
    }

    public void SetText(ReadOnlySpan<char> text)
    {
        EnsureCapacity(text.Length);
        text.CopyTo(_chars);
        _length = text.Length;
        _version++;
    }

    public void SetText(string? text) => SetText(text is null ? ReadOnlySpan<char>.Empty : text.AsSpan());

    public void Insert(int index, ReadOnlySpan<char> text)
    {
        if (text.IsEmpty) return;
        index = Math.Clamp(index, 0, _length);
        EnsureCapacity(_length + text.Length);
        if (index < _length)
        {
            Array.Copy(_chars, index, _chars, index + text.Length, _length - index);
        }
        text.CopyTo(_chars.AsSpan(index));
        _length += text.Length;
        _version++;
    }

    public void InsertChar(int index, char ch)
    {
        Span<char> s = stackalloc char[1] { ch };
        Insert(index, s);
    }

    public void DeleteRange(int start, int length)
    {
        if (length <= 0 || start >= _length) return;
        start = Math.Clamp(start, 0, _length);
        length = Math.Min(length, _length - start);
        if (start + length < _length)
        {
            Array.Copy(_chars, start + length, _chars, start, _length - (start + length));
        }
        _length -= length;
        _version++;
    }

    public void ReplaceRange(int start, int length, ReadOnlySpan<char> replacement)
    {
        start = Math.Clamp(start, 0, _length);
        length = Math.Clamp(length, 0, _length - start);
        int delta = replacement.Length - length;
        if (delta > 0)
        {
            EnsureCapacity(_length + delta);
        }
        if (delta != 0 && start + length < _length)
        {
            Array.Copy(_chars, start + length, _chars, start + replacement.Length, _length - (start + length));
        }
        if (!replacement.IsEmpty)
        {
            replacement.CopyTo(_chars.AsSpan(start));
        }
        _length += delta;
        _version++;
    }

    public int LineCount
    {
        get
        {
            int lines = 1;
            for (int i = 0; i < _length; i++)
            {
                if (_chars[i] == '\n') lines++;
            }
            return lines;
        }
    }

    public int WordCount
    {
        get
        {
            int words = 0;
            bool inWord = false;
            for (int i = 0; i < _length; i++)
            {
                bool ws = char.IsWhiteSpace(_chars[i]);
                if (!ws && !inWord)
                {
                    words++;
                    inWord = true;
                }
                else if (ws)
                {
                    inWord = false;
                }
            }
            return words;
        }
    }

    public void GetLineAndColumn(int index, out int line, out int col)
    {
        index = Math.Clamp(index, 0, _length);
        line = 0;
        int lineStart = 0;
        for (int i = 0; i < index; i++)
        {
            if (_chars[i] == '\n')
            {
                line++;
                lineStart = i + 1;
            }
        }
        col = index - lineStart;
    }

    public void GetLineBounds(int lineIndex, out int start, out int end)
    {
        int curLine = 0;
        start = 0;
        for (int i = 0; i < _length; i++)
        {
            if (curLine == lineIndex)
            {
                start = i;
                int e = i;
                while (e < _length && _chars[e] != '\n') e++;
                if (e > start && _chars[e - 1] == '\r') e--;
                end = e;
                return;
            }
            if (_chars[i] == '\n')
            {
                curLine++;
                start = i + 1;
            }
        }
        start = _length;
        end = _length;
    }

    public int FindWordStart(int index)
    {
        index = Math.Clamp(index, 0, _length);
        if (index == 0) return 0;
        int i = index - 1;
        while (i > 0 && char.IsWhiteSpace(_chars[i])) i--;
        bool targetWord = IsWordChar(_chars[i]);
        while (i > 0 && IsWordChar(_chars[i - 1]) == targetWord && !char.IsWhiteSpace(_chars[i - 1])) i--;
        return i;
    }

    public int FindWordEnd(int index)
    {
        index = Math.Clamp(index, 0, _length);
        if (index >= _length) return _length;
        int i = index;
        bool targetWord = IsWordChar(_chars[i]);
        while (i < _length && IsWordChar(_chars[i]) == targetWord && !char.IsWhiteSpace(_chars[i])) i++;
        return i;
    }

    public override string ToString() => new string(_chars, 0, _length);

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private void EnsureCapacity(int required)
    {
        if (required <= _chars.Length) return;
        int cap = _chars.Length;
        while (cap < required) cap *= 2;
        Array.Resize(ref _chars, cap);
    }
}
