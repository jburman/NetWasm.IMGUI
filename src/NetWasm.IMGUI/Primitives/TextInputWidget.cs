using System;
using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Input;
using NetWasm.IMGUI.Layout;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.Context;

public sealed partial class ImGuiContext
{
    public string? PendingClipboardWrite { get; private set; }

    public void ClearPendingClipboardWrite() => PendingClipboardWrite = null;

    public void SetTextInputSelection(string id, int anchor, int caret)
    {
        uint wid = GetId(id);
        ref var ws = ref States.GetOrCreate(wid, FrameIndex);
        ws.SelectionAnchor = anchor;
        ws.CaretIndex = caret;
        RequestRedraw();
    }

    public void GetTextInputCaret(string id, out int caret, out int anchor)
    {
        uint wid = GetId(id);
        if (States.TryGet(wid, out var ws))
        {
            caret = ws.CaretIndex;
            anchor = ws.SelectionAnchor;
        }
        else
        {
            caret = 0;
            anchor = 0;
        }
    }

    public bool TextInput(
        string id,
        ImGuiTextBuffer buffer,
        SizeSpec? width = null,
        SizeSpec? height = null,
        bool multiline = false,
        FontFamily family = FontFamily.Mono,
        float fontSize = 0f,
        string? placeholder = null,
        bool wordWrap = false,
        bool showLineNumbers = false) =>
        TextInput(id, buffer, out _, out _, width, height, multiline, family, fontSize, placeholder is null ? ReadOnlySpan<char>.Empty : placeholder.AsSpan(), wordWrap, showLineNumbers);

    public bool TextInput(
        string id,
        ImGuiTextBuffer buffer,
        out bool changed,
        out bool submitted,
        SizeSpec? width = null,
        SizeSpec? height = null,
        bool multiline = false,
        FontFamily family = FontFamily.Mono,
        float fontSize = 0f,
        ReadOnlySpan<char> placeholder = default,
        bool wordWrap = false,
        bool showLineNumbers = false)
    {
        uint wid = GetId(id);
        float size = fontSize > 0f ? fontSize : Theme.DefaultFontSize;
        float lineH = Shaper.GetLineHeight(family, size);
        float padX = 10f;
        float padY = 8f;

        ref var ws = ref States.GetOrCreate(wid, FrameIndex);
        ws.CaretIndex = Math.Clamp(ws.CaretIndex, 0, buffer.Length);
        ws.SelectionAnchor = Math.Clamp(ws.SelectionAnchor, 0, buffer.Length);

        CheckInteractiveState(wid, Rect.Empty, CurrentZLayer, focusable: true, out bool hovered, out bool active, out bool focused, out _, recordHitTest: false, activateOnEnterOrSpace: false);
        if (focused && multiline)
        {
            SetFocusedWantsTab();
        }
        if (hovered || active)
        {
            Cursor = CursorStyle.Text;
        }

        changed = false;
        submitted = false;

        HitTests.TryGetPreviousRect(wid, out var prevRect, out var prevClip);
        float gutterW = (multiline && showLineNumbers) ? 44f : 0f;
        float textOriginX = prevRect.X + padX + gutterW - ws.ScrollX;
        float textOriginY = prevRect.Y + padY - ws.ScrollY;

        // Pointer click / drag / double-click caret & selection
        if (prevRect.Width > 0f && (active || (hovered && Input.IsMousePressed(MouseButton.Left))))
        {
            if (Input.DoubleClicked && Input.IsMousePressed(MouseButton.Left))
            {
                int hitIdx = HitTestBufferCaret(buffer.AsSpan(), family, size, prevRect.Width - padX * 2f - gutterW, wordWrap, Input.PointerPos.X - textOriginX, Input.PointerPos.Y - textOriginY, lineH);
                ws.SelectionAnchor = buffer.FindWordStart(hitIdx);
                ws.CaretIndex = buffer.FindWordEnd(hitIdx);
                RequestRedraw();
            }
            else
            {
                int hitIdx = HitTestBufferCaret(buffer.AsSpan(), family, size, prevRect.Width - padX * 2f - gutterW, wordWrap, Input.PointerPos.X - textOriginX, Input.PointerPos.Y - textOriginY, lineH);
                ws.CaretIndex = hitIdx;
                if (Input.IsMousePressed(MouseButton.Left) && !Input.HasShift)
                {
                    ws.SelectionAnchor = hitIdx;
                }
                RequestRedraw();
            }
        }

        // Mouse wheel scrolling for multiline
        if (multiline && hovered && MathF.Abs(Input.WheelDelta.Y) > 0.01f && !Input.ConsumedWheel)
        {
            ws.ScrollY = MathF.Max(0f, ws.ScrollY + Input.WheelDelta.Y);
            Input.ConsumedWheel = true;
            RequestRedraw();
        }

        // Keyboard editing when focused
        if (focused && !Input.ConsumedKey)
        {
            bool shift = Input.HasShift;
            bool ctrl = Input.HasCtrlOrMeta;

            bool HasSel = ws.CaretIndex != ws.SelectionAnchor;
            int sel0 = Math.Min(ws.CaretIndex, ws.SelectionAnchor);
            int sel1 = Math.Max(ws.CaretIndex, ws.SelectionAnchor);

            if (ctrl && Input.IsKeyPressed(KeyCode.A))
            {
                ws.SelectionAnchor = 0;
                ws.CaretIndex = buffer.Length;
                Input.ConsumedKey = true;
                RequestRedraw();
            }
            else if (ctrl && Input.IsKeyPressed(KeyCode.C))
            {
                if (HasSel)
                {
                    PendingClipboardWrite = buffer.Slice(sel0, sel1 - sel0).ToString();
                }
                Input.ConsumedKey = true;
            }
            else if (ctrl && Input.IsKeyPressed(KeyCode.X))
            {
                if (HasSel)
                {
                    PendingClipboardWrite = buffer.Slice(sel0, sel1 - sel0).ToString();
                    DeleteTextRange(buffer, ref ws, sel0, sel1, ref changed);
                    RequestRedraw();
                }
                Input.ConsumedKey = true;
            }
            else if (!Input.PasteText.IsEmpty)
            {
                if (HasSel) DeleteTextRange(buffer, ref ws, sel0, sel1, ref changed);
                buffer.Insert(ws.CaretIndex, Input.PasteText);
                ws.CaretIndex += Input.PasteText.Length;
                ws.SelectionAnchor = ws.CaretIndex;
                changed = true;
                Input.ConsumedKey = true;
                RequestRedraw();
            }
            else
            {
                if (Input.IsKeyPressed(KeyCode.Left, allowRepeat: true))
                {
                    if (HasSel && !shift && !ctrl)
                    {
                        MoveTextCaret(ref ws, buffer.Length, sel0, false);
                    }
                    else
                    {
                        MoveTextCaret(ref ws, buffer.Length, ctrl ? buffer.FindWordStart(ws.CaretIndex) : ws.CaretIndex - 1, shift);
                    }
                    RequestRedraw();
                    Input.ConsumedKey = true;
                }
                else if (Input.IsKeyPressed(KeyCode.Right, allowRepeat: true))
                {
                    if (HasSel && !shift && !ctrl)
                    {
                        MoveTextCaret(ref ws, buffer.Length, sel1, false);
                    }
                    else
                    {
                        MoveTextCaret(ref ws, buffer.Length, ctrl ? buffer.FindWordEnd(ws.CaretIndex) : ws.CaretIndex + 1, shift);
                    }
                    RequestRedraw();
                    Input.ConsumedKey = true;
                }
                else if (Input.IsKeyPressed(KeyCode.Home, allowRepeat: true))
                {
                    if (ctrl || !multiline)
                    {
                        MoveTextCaret(ref ws, buffer.Length, 0, shift);
                    }
                    else
                    {
                        buffer.GetLineAndColumn(ws.CaretIndex, out int ln, out _);
                        buffer.GetLineBounds(ln, out int start, out _);
                        MoveTextCaret(ref ws, buffer.Length, start, shift);
                    }
                    RequestRedraw();
                    Input.ConsumedKey = true;
                }
                else if (Input.IsKeyPressed(KeyCode.End, allowRepeat: true))
                {
                    if (ctrl || !multiline)
                    {
                        MoveTextCaret(ref ws, buffer.Length, buffer.Length, shift);
                    }
                    else
                    {
                        buffer.GetLineAndColumn(ws.CaretIndex, out int ln, out _);
                        buffer.GetLineBounds(ln, out _, out int end);
                        MoveTextCaret(ref ws, buffer.Length, end, shift);
                    }
                    RequestRedraw();
                    Input.ConsumedKey = true;
                }
                else if (multiline && Input.IsKeyPressed(KeyCode.Up, allowRepeat: true))
                {
                    buffer.GetLineAndColumn(ws.CaretIndex, out int ln, out int col);
                    if (ln > 0)
                    {
                        buffer.GetLineBounds(ln - 1, out int prevStart, out int prevEnd);
                        MoveTextCaret(ref ws, buffer.Length, Math.Min(prevStart + col, prevEnd), shift);
                    }
                    else
                    {
                        MoveTextCaret(ref ws, buffer.Length, 0, shift);
                    }
                    RequestRedraw();
                    Input.ConsumedKey = true;
                }
                else if (multiline && Input.IsKeyPressed(KeyCode.Down, allowRepeat: true))
                {
                    buffer.GetLineAndColumn(ws.CaretIndex, out int ln, out int col);
                    if (ln + 1 < buffer.LineCount)
                    {
                        buffer.GetLineBounds(ln + 1, out int nextStart, out int nextEnd);
                        MoveTextCaret(ref ws, buffer.Length, Math.Min(nextStart + col, nextEnd), shift);
                    }
                    else
                    {
                        MoveTextCaret(ref ws, buffer.Length, buffer.Length, shift);
                    }
                    RequestRedraw();
                    Input.ConsumedKey = true;
                }
                else if (Input.IsKeyPressed(KeyCode.Backspace, allowRepeat: true))
                {
                    if (HasSel)
                    {
                        DeleteTextRange(buffer, ref ws, sel0, sel1, ref changed);
                    }
                    else if (ws.CaretIndex > 0)
                    {
                        int delFrom = ctrl ? buffer.FindWordStart(ws.CaretIndex) : ws.CaretIndex - 1;
                        buffer.DeleteRange(delFrom, ws.CaretIndex - delFrom);
                        ws.CaretIndex = delFrom;
                        ws.SelectionAnchor = delFrom;
                        changed = true;
                    }
                    Input.ConsumedKey = true;
                    RequestRedraw();
                }
                else if (Input.IsKeyPressed(KeyCode.Delete, allowRepeat: true))
                {
                    if (HasSel)
                    {
                        DeleteTextRange(buffer, ref ws, sel0, sel1, ref changed);
                    }
                    else if (ws.CaretIndex < buffer.Length)
                    {
                        int delTo = ctrl ? buffer.FindWordEnd(ws.CaretIndex) : ws.CaretIndex + 1;
                        buffer.DeleteRange(ws.CaretIndex, delTo - ws.CaretIndex);
                        changed = true;
                    }
                    Input.ConsumedKey = true;
                    RequestRedraw();
                }
                else if (Input.IsKeyPressed(KeyCode.Enter, allowRepeat: true))
                {
                    if (multiline)
                    {
                        if (HasSel) DeleteTextRange(buffer, ref ws, sel0, sel1, ref changed);
                        buffer.InsertChar(ws.CaretIndex, '\n');
                        ws.CaretIndex++;
                        ws.SelectionAnchor = ws.CaretIndex;
                        changed = true;
                    }
                    else
                    {
                        submitted = true;
                    }
                    Input.ConsumedKey = true;
                    RequestRedraw();
                }
                else if (multiline && Input.IsKeyPressed(KeyCode.Tab, allowRepeat: true))
                {
                    if (HasSel) DeleteTextRange(buffer, ref ws, sel0, sel1, ref changed);
                    buffer.Insert(ws.CaretIndex, "    ".AsSpan());
                    ws.CaretIndex += 4;
                    ws.SelectionAnchor = ws.CaretIndex;
                    changed = true;
                    Input.ConsumedKey = true;
                    RequestRedraw();
                }
            }

            // Typed UTF-32 chars & IME commits
            if (!Input.ImeCommitText.IsEmpty)
            {
                int s0 = Math.Min(ws.CaretIndex, ws.SelectionAnchor);
                int s1 = Math.Max(ws.CaretIndex, ws.SelectionAnchor);
                if (s1 > s0) DeleteTextRange(buffer, ref ws, s0, s1, ref changed);
                buffer.Insert(ws.CaretIndex, Input.ImeCommitText);
                ws.CaretIndex += Input.ImeCommitText.Length;
                ws.SelectionAnchor = ws.CaretIndex;
                changed = true;
                RequestRedraw();
            }

            var typed = Input.TypedChars;
            if (!typed.IsEmpty)
            {
                int s0 = Math.Min(ws.CaretIndex, ws.SelectionAnchor);
                int s1 = Math.Max(ws.CaretIndex, ws.SelectionAnchor);
                if (s1 > s0) DeleteTextRange(buffer, ref ws, s0, s1, ref changed);
                Span<char> chBuf = stackalloc char[2];
                for (int ti = 0; ti < typed.Length; ti++)
                {
                    uint cp = typed[ti];
                    if (cp <= 0xFFFF)
                    {
                        chBuf[0] = (char)cp;
                        buffer.Insert(ws.CaretIndex, chBuf[..1]);
                        ws.CaretIndex++;
                    }
                    else
                    {
                        int written = new System.Text.Rune(cp).EncodeToUtf16(chBuf);
                        buffer.Insert(ws.CaretIndex, chBuf[..written]);
                        ws.CaretIndex += written;
                    }
                }
                ws.SelectionAnchor = ws.CaretIndex;
                changed = true;
                RequestRedraw();
            }
        }

        // Compute caret visual position & keep caret inside viewport
        float boxW = prevRect.Width > 0f ? prevRect.Width : 240f;
        float boxH = prevRect.Height > 0f ? prevRect.Height : (multiline ? 160f : 34f);
        float innerW = MathF.Max(16f, boxW - padX * 2f - gutterW);
        float innerH = MathF.Max(lineH, boxH - padY * 2f);

        ComputeCaretLocalPos(buffer.AsSpan(), family, size, innerW, wordWrap, lineH, ws.CaretIndex, out float caretLocalX, out float caretLocalY, out float totalContentH);

        if (focused)
        {
            if (caretLocalX - ws.ScrollX > innerW - 4f)
            {
                ws.ScrollX = caretLocalX - innerW + 12f;
            }
            else if (caretLocalX - ws.ScrollX < 0f)
            {
                ws.ScrollX = MathF.Max(0f, caretLocalX - 12f);
            }

            if (multiline)
            {
                if (caretLocalY + lineH - ws.ScrollY > innerH)
                {
                    ws.ScrollY = caretLocalY + lineH - innerH;
                }
                else if (caretLocalY - ws.ScrollY < 0f)
                {
                    ws.ScrollY = MathF.Max(0f, caretLocalY);
                }
                float maxScrollY = MathF.Max(0f, totalContentH - innerH);
                ws.ScrollY = Math.Clamp(ws.ScrollY, 0f, maxScrollY);
            }
            else
            {
                ws.ScrollY = 0f;
            }

            SetTextInputFocus(wid, new Rect(prevRect.X + padX + gutterW + caretLocalX - ws.ScrollX, prevRect.Y + padY + caretLocalY - ws.ScrollY, 2f, lineH));
        }

        // Build layout leaf & deferred PaintCmds
        var boxStyle = BoxStyle.Default;
        boxStyle.Width = width ?? SizeSpec.Grow();
        boxStyle.Height = height ?? (multiline ? SizeSpec.Grow() : SizeSpec.Fixed(lineH + padY * 2f));
        boxStyle.Background = Theme.SurfaceBg;
        boxStyle.BorderColor = focused ? Theme.FocusRing : (hovered ? Theme.TextSecondary : Theme.SurfaceBorder);
        boxStyle.BorderWidth = focused ? 2f : 1f;
        boxStyle.CornerRadii = Theme.DefaultRadius;
        boxStyle.ClipContent = true;

        int nodeIdx = Layout.AddLeaf(in boxStyle, wid, isInteractive: true, blocksPointer: true, focusable: true);
        Layout.GetNode(nodeIdx).IsTextInput = true;

        float drawTextX = padX + gutterW - ws.ScrollX;
        float drawTextY = multiline ? padY - ws.ScrollY : (boxH - lineH) * 0.5f;

        // Optional line-number gutter
        if (multiline && showLineNumbers)
        {
            Layout.AddPaintCmd(nodeIdx, new PaintCmd
            {
                Type = PaintCmdType.RoundedRect,
                X = 0f, Y = 0f, W = gutterW - 4f, H = boxH,
                FillColor = Theme.SurfaceElevatedBg,
            });
            Layout.AddPaintCmd(nodeIdx, new PaintCmd
            {
                Type = PaintCmdType.Line,
                X = gutterW - 4f, Y = 0f, W = gutterW - 4f, H = boxH,
                FillColor = Theme.SurfaceBorder,
                Param0 = 1f,
            });
        }

        if (buffer.Length == 0 && !placeholder.IsEmpty && !focused)
        {
            Layout.AddPaintCmd(nodeIdx, new PaintCmd
            {
                Type = PaintCmdType.Text,
                X = drawTextX, Y = drawTextY,
                FillColor = Theme.TextSecondary,
                FontFamily = family,
                FontSize = size,
            }, placeholder);
        }
        else
        {
            EmitTextBufferPaintCmds(nodeIdx, buffer.AsSpan(), family, size, innerW, wordWrap, lineH, drawTextX, drawTextY, boxH, gutterW, showLineNumbers && multiline, ws.CaretIndex, ws.SelectionAnchor, focused);
        }

        if (focused)
        {
            // Caret blink (0.53s half-period)
            bool showCaret = ((int)(TotalTime / 0.53) & 1) == 0 || Input.HasAnyInputThisFrame;
            if (showCaret)
            {
                Layout.AddPaintCmd(nodeIdx, new PaintCmd
                {
                    Type = PaintCmdType.RoundedRect,
                    X = drawTextX + caretLocalX,
                    Y = drawTextY + caretLocalY + 1f,
                    W = 2f,
                    H = MathF.Max(4f, lineH - 2f),
                    FillColor = Theme.CaretColor,
                    CornerRadii = 1,
                });
            }
        }

        return changed;
    }

    private void EmitTextBufferPaintCmds(
        int nodeIdx,
        ReadOnlySpan<char> text,
        FontFamily family,
        float fontSize,
        float innerW,
        bool wordWrap,
        float lineH,
        float drawTextX,
        float drawTextY,
        float boxH,
        float gutterW,
        bool showLineNumbers,
        int caretIndex,
        int selectionAnchor,
        bool focused)
    {
        int selStart = Math.Min(caretIndex, selectionAnchor);
        int selEnd = Math.Max(caretIndex, selectionAnchor);
        bool hasSel = focused && selEnd > selStart;

        int lineCount = TextLayout.Wrap(text, Glyphs, Shaper, family, fontSize, innerW, wordWrap, ref _textInputLines);

        int logicalLineNum = 1;
        for (int li = 0; li < lineCount; li++)
        {
            ref readonly var line = ref _textInputLines[li];
            float ly = drawTextY + li * lineH;
            bool visible = ly + lineH >= -4f && ly <= boxH + 4f;

            if (visible)
            {
                if (showLineNumbers && (li == 0 || _textInputLines[li - 1].EndedByNewline))
                {
                    var numSpan = FormatInt(ReadOnlySpan<char>.Empty, logicalLineNum);
                    Layout.AddPaintCmd(nodeIdx, new PaintCmd
                    {
                        Type = PaintCmdType.Text,
                        X = 6f,
                        Y = ly,
                        FillColor = Theme.TextSecondary,
                        FontFamily = FontFamily.Mono,
                        FontSize = MathF.Max(11f, fontSize - 1f),
                    }, numSpan);
                }

                var lineSpan = text.Slice(line.Start, line.Length);
                if (hasSel)
                {
                    int lineEnd = line.Start + line.Length;
                    int ov0 = Math.Max(line.Start, selStart);
                    int ov1 = Math.Min(lineEnd, selEnd);
                    if (ov1 > ov0 || (selStart <= lineEnd && selEnd > lineEnd && line.EndedByNewline))
                    {
                        float x0 = TextLayout.GetCaretX(lineSpan, Glyphs, Shaper, family, fontSize, Math.Max(0, ov0 - line.Start));
                        float x1 = ov1 > ov0
                            ? TextLayout.GetCaretX(lineSpan, Glyphs, Shaper, family, fontSize, ov1 - line.Start)
                            : line.Width + 6f;
                        if (ov1 == lineEnd && selEnd > lineEnd) x1 += 6f;
                        Layout.AddPaintCmd(nodeIdx, new PaintCmd
                        {
                            Type = PaintCmdType.RoundedRect,
                            X = drawTextX + x0,
                            Y = ly,
                            W = MathF.Max(4f, x1 - x0),
                            H = lineH,
                            FillColor = Theme.SelectionBg,
                            CornerRadii = 2,
                        });
                    }
                }

                if (line.Length > 0)
                {
                    Layout.AddPaintCmd(nodeIdx, new PaintCmd
                    {
                        Type = PaintCmdType.Text,
                        X = drawTextX,
                        Y = ly,
                        FillColor = Theme.TextPrimary,
                        FontFamily = family,
                        FontSize = fontSize,
                    }, lineSpan);
                }
            }

            if (line.EndedByNewline)
            {
                logicalLineNum++;
            }
        }
    }

    private WrappedLine[] _textInputLines = new WrappedLine[64];

    private int HitTestBufferCaret(
        ReadOnlySpan<char> text,
        FontFamily family,
        float fontSize,
        float innerW,
        bool wordWrap,
        float localX,
        float localY,
        float lineH)
    {
        int lineCount = TextLayout.Wrap(text, Glyphs, Shaper, family, fontSize, innerW, wordWrap, ref _textInputLines);
        if (lineCount <= 0) return 0;

        int targetLine = Math.Clamp((int)MathF.Floor(localY / MathF.Max(1f, lineH)), 0, lineCount - 1);
        ref readonly var line = ref _textInputLines[targetLine];
        int localCol = TextLayout.HitTestCaret(text.Slice(line.Start, line.Length), Glyphs, Shaper, family, fontSize, localX);
        return Math.Clamp(line.Start + localCol, 0, text.Length);
    }

    private void ComputeCaretLocalPos(
        ReadOnlySpan<char> text,
        FontFamily family,
        float fontSize,
        float innerW,
        bool wordWrap,
        float lineH,
        int caretIndex,
        out float localX,
        out float localY,
        out float totalContentH)
    {
        int lineCount = TextLayout.Wrap(text, Glyphs, Shaper, family, fontSize, innerW, wordWrap, ref _textInputLines);
        totalContentH = MathF.Max(1, lineCount) * lineH;

        for (int li = 0; li < lineCount; li++)
        {
            ref readonly var line = ref _textInputLines[li];
            int lineEnd = line.Start + line.Length;
            bool isLast = li == lineCount - 1;
            if (caretIndex <= lineEnd || isLast)
            {
                int col = Math.Clamp(caretIndex - line.Start, 0, line.Length);
                localX = TextLayout.GetCaretX(text.Slice(line.Start, line.Length), Glyphs, Shaper, family, fontSize, col);
                localY = li * lineH;
                return;
            }
        }

        localX = 0f;
        localY = 0f;
    }

    private static void MoveTextCaret(ref WidgetState ws, int maxLen, int newIdx, bool keepAnchor)
    {
        ws.CaretIndex = Math.Clamp(newIdx, 0, maxLen);
        if (!keepAnchor) ws.SelectionAnchor = ws.CaretIndex;
    }

    private static void DeleteTextRange(ImGuiTextBuffer buffer, ref WidgetState ws, int s0, int s1, ref bool changed)
    {
        if (s1 > s0)
        {
            buffer.DeleteRange(s0, s1 - s0);
            ws.CaretIndex = s0;
            ws.SelectionAnchor = s0;
            changed = true;
        }
    }
}
