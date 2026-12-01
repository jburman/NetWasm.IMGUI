using System;
using System.Threading.Tasks;
using NetWasm.IMGUI.Browser.Interop;
using NetWasm.IMGUI.Context;
using NetWasm.IMGUI.Input;
using NetWasm.IMGUI.Layout;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.Notepad;

public sealed class NotepadApp
{
    private const string EditorId = "notepad-editor";

    private readonly NotepadDocument _doc = new();
    private readonly ImGuiTextBuffer _findBuffer = new(64);
    private readonly ImGuiTextBuffer _replaceBuffer = new(64);

    private bool _darkTheme = true;
    private bool _showFindBar;
    private bool _confirmDiscardNew;
    private int _lastBufferVersion = -1;
    private Action? _requestRedraw;

    public NotepadDocument Document => _doc;

    public void AttachRedraw(Action requestRedraw) => _requestRedraw = requestRedraw;

    public void RenderFrame(ImGuiContext ui)
    {
        ui.Theme = _darkTheme ? ImGuiTheme.Dark() : ImGuiTheme.Light();
        var theme = ui.Theme;

        HandleGlobalShortcuts(ui);

        using (ui.Column(new BoxStyle
        {
            Width = SizeSpec.Grow(),
            Height = SizeSpec.Grow(),
            Padding = 8,
            Gap = 8,
            Background = theme.CanvasBg,
        }))
        {
            RenderToolbar(ui);

            if (_showFindBar)
            {
                RenderFindBar(ui);
            }

            // Main monospace multiline editor with line numbers
            bool changed = ui.TextInput(
                EditorId,
                _doc.Buffer,
                width: SizeSpec.Grow(),
                height: SizeSpec.Grow(),
                multiline: true,
                family: FontFamily.Mono,
                fontSize: _doc.FontSize,
                placeholder: "Start typing...",
                wordWrap: _doc.WordWrap,
                showLineNumbers: true);

            if (changed || (_lastBufferVersion >= 0 && _lastBufferVersion != _doc.Buffer.Version))
            {
                _doc.RecordEdit();
            }
            _lastBufferVersion = _doc.Buffer.Version;

            RenderStatusBar(ui);
        }

        if (_confirmDiscardNew)
        {
            float px = MathF.Max(20f, (ui.Input.ViewportWidth - 340f) * 0.5f);
            float py = MathF.Max(20f, (ui.Input.ViewportHeight - 160f) * 0.5f);
            using (var pop = ui.Popup("confirm-new", ref _confirmDiscardNew, px, py, width: 340, backdropDim: true))
            {
                if (pop.IsOpen)
                {
                    ui.Label("Unsaved Changes", 16f, theme.TextPrimary);
                    ui.Label("Discard unsaved edits and create a blank document?", 13f, theme.TextSecondary, wordWrap: true);
                    using (ui.Row(new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Fit(), AlignMain = Align.End, Gap = 8 }))
                    {
                        if (ui.Button("Cancel")) _confirmDiscardNew = false;
                        if (ui.Button("Discard & New", primary: true))
                        {
                            _doc.NewDocument();
                            _lastBufferVersion = _doc.Buffer.Version;
                            ui.SetTextInputSelection(EditorId, 0, 0);
                            _confirmDiscardNew = false;
                        }
                    }
                }
            }
        }
    }

    private void HandleGlobalShortcuts(ImGuiContext ui)
    {
        if (!ui.Input.HasCtrlOrMeta) return;

        if (ui.Input.IsKeyPressed(KeyCode.F))
        {
            _showFindBar = !_showFindBar;
            ui.Input.ConsumedKey = true;
            ui.RequestRedraw();
        }
        else if (ui.Input.IsKeyPressed(KeyCode.Z))
        {
            if (ui.Input.HasShift)
            {
                if (_doc.Redo())
                {
                    _lastBufferVersion = _doc.Buffer.Version;
                    ui.SetTextInputSelection(EditorId, _doc.Buffer.Length, _doc.Buffer.Length);
                }
            }
            else
            {
                if (_doc.Undo())
                {
                    _lastBufferVersion = _doc.Buffer.Version;
                    ui.SetTextInputSelection(EditorId, _doc.Buffer.Length, _doc.Buffer.Length);
                }
            }
            ui.Input.ConsumedKey = true;
        }
        else if (ui.Input.IsKeyPressed(KeyCode.Y))
        {
            if (_doc.Redo())
            {
                _lastBufferVersion = _doc.Buffer.Version;
                ui.SetTextInputSelection(EditorId, _doc.Buffer.Length, _doc.Buffer.Length);
            }
            ui.Input.ConsumedKey = true;
        }
        else if (ui.Input.IsKeyPressed(KeyCode.S))
        {
            SaveCurrentFile();
            ui.Input.ConsumedKey = true;
        }
    }

    private void RenderToolbar(ImGuiContext ui)
    {
        var theme = ui.Theme;
        using (ui.Row(new BoxStyle
        {
            Width = SizeSpec.Grow(),
            Height = SizeSpec.Fit(),
            Padding = new EdgeInsets(10, 6),
            Gap = 6,
            AlignCross = Align.Center,
            AlignMain = Align.SpaceBetween,
            Background = theme.SurfaceBg,
            BorderColor = theme.SurfaceBorder,
            BorderWidth = 1f,
            CornerRadii = theme.DefaultRadius,
        }))
        {
            using (ui.Row(new BoxStyle { Width = SizeSpec.Fit(), Height = SizeSpec.Fit(), Gap = 6, AlignCross = Align.Center }))
            {
                ui.Label("Notepad", 15f, theme.TextPrimary);

                if (ui.Button("New"))
                {
                    if (_doc.IsModified) _confirmDiscardNew = true;
                    else
                    {
                        _doc.NewDocument();
                        _lastBufferVersion = _doc.Buffer.Version;
                        ui.SetTextInputSelection(EditorId, 0, 0);
                    }
                }
                if (ui.HotId == ui.GetId("New")) ui.Tooltip("Create a blank document");

                if (ui.Button("Open"))
                {
                    _ = OpenFileAsync();
                }
                if (ui.HotId == ui.GetId("Open")) ui.Tooltip("Open a local .txt / code file");

                if (ui.Button("Save", primary: _doc.IsModified))
                {
                    SaveCurrentFile();
                }
                if (ui.HotId == ui.GetId("Save")) ui.Tooltip("Download current document (Ctrl+S)");

                if (ui.Button(_doc.CanUndo ? "Undo" : "Undo (0)"))
                {
                    if (_doc.Undo())
                    {
                        _lastBufferVersion = _doc.Buffer.Version;
                        ui.SetTextInputSelection(EditorId, _doc.Buffer.Length, _doc.Buffer.Length);
                    }
                }
                if (ui.Button(_doc.CanRedo ? "Redo" : "Redo (0)"))
                {
                    if (_doc.Redo())
                    {
                        _lastBufferVersion = _doc.Buffer.Version;
                        ui.SetTextInputSelection(EditorId, _doc.Buffer.Length, _doc.Buffer.Length);
                    }
                }
                if (ui.Button("Find", primary: _showFindBar))
                {
                    _showFindBar = !_showFindBar;
                }
                if (ui.HotId == ui.GetId("Find")) ui.Tooltip("Toggle Find & Replace (Ctrl+F)");
            }

            using (ui.Row(new BoxStyle { Width = SizeSpec.Fit(), Height = SizeSpec.Fit(), Gap = 6, AlignCross = Align.Center }))
            {
                if (ui.Button(_doc.WordWrap ? "Wrap: ON" : "Wrap: OFF", id: "wrap-btn"))
                {
                    _doc.WordWrap = !_doc.WordWrap;
                }
                if (ui.Button("A-", width: 38))
                {
                    _doc.FontSize = MathF.Max(11f, _doc.FontSize - 1f);
                }
                if (ui.Button("A+", width: 38))
                {
                    _doc.FontSize = MathF.Min(26f, _doc.FontSize + 1f);
                }
                if (ui.Button(_darkTheme ? "Light" : "Dark", id: "theme-btn"))
                {
                    _darkTheme = !_darkTheme;
                }
                if (ui.Button("Sample"))
                {
                    _doc.LoadSampleDocument();
                    _lastBufferVersion = _doc.Buffer.Version;
                    ui.SetTextInputSelection(EditorId, 0, 0);
                }
            }
        }
    }

    private void RenderFindBar(ImGuiContext ui)
    {
        var theme = ui.Theme;
        using (ui.Row(new BoxStyle
        {
            Width = SizeSpec.Grow(),
            Height = SizeSpec.Fit(),
            Padding = new EdgeInsets(10, 6),
            Gap = 6,
            AlignCross = Align.Center,
            Background = theme.SurfaceElevatedBg,
            BorderColor = theme.SurfaceBorder,
            BorderWidth = 1f,
            CornerRadii = theme.DefaultRadius,
        }))
        {
            ui.Label("Find:", 13f, theme.TextSecondary);
            ui.TextInput("find-input", _findBuffer, out _, out bool findSubmitted, width: 170, placeholder: "Search...");
            ui.Label("Replace:", 13f, theme.TextSecondary);
            ui.TextInput("replace-input", _replaceBuffer, width: 170, placeholder: "Replace with...");

            int matchCount = _doc.CountMatches(_findBuffer.AsSpan());
            ui.Label(ui.FormatInt(ReadOnlySpan<char>.Empty, matchCount, " matches"), 12f, theme.TextSecondary, FontFamily.Mono);

            if (ui.Button("Prev") || (findSubmitted && ui.Input.HasShift))
            {
                ui.GetTextInputCaret(EditorId, out int caret, out int anchor);
                int searchBefore = Math.Min(caret, anchor);
                if (_doc.FindPrevious(_findBuffer.AsSpan(), searchBefore, out int ms, out int ml))
                {
                    ui.SetTextInputSelection(EditorId, ms, ms + ml);
                }
            }

            if (ui.Button("Next") || (findSubmitted && !ui.Input.HasShift))
            {
                ui.GetTextInputCaret(EditorId, out int caret, out int anchor);
                int searchFrom = Math.Max(caret, anchor);
                if (_doc.FindNext(_findBuffer.AsSpan(), searchFrom, out int ms, out int ml))
                {
                    ui.SetTextInputSelection(EditorId, ms, ms + ml);
                }
            }

            if (ui.Button("Replace"))
            {
                ui.GetTextInputCaret(EditorId, out int caret, out int anchor);
                if (_doc.ReplaceSelectionIfMatches(anchor, caret, _findBuffer.AsSpan(), _replaceBuffer.AsSpan()))
                {
                    _lastBufferVersion = _doc.Buffer.Version;
                    int nextPos = Math.Min(anchor, caret) + _replaceBuffer.Length;
                    if (_doc.FindNext(_findBuffer.AsSpan(), nextPos, out int ms, out int ml))
                    {
                        ui.SetTextInputSelection(EditorId, ms, ms + ml);
                    }
                }
                else if (_doc.FindNext(_findBuffer.AsSpan(), caret, out int ms, out int ml))
                {
                    ui.SetTextInputSelection(EditorId, ms, ms + ml);
                }
            }

            if (ui.Button("All"))
            {
                int replaced = _doc.ReplaceAll(_findBuffer.AsSpan(), _replaceBuffer.AsSpan());
                if (replaced > 0)
                {
                    _lastBufferVersion = _doc.Buffer.Version;
                }
            }

            if (ui.Button("Close", width: 64))
            {
                _showFindBar = false;
            }
        }
    }

    private void RenderStatusBar(ImGuiContext ui)
    {
        var theme = ui.Theme;
        ui.GetTextInputCaret(EditorId, out int caret, out _);
        _doc.Buffer.GetLineAndColumn(caret, out int ln, out int col);

        using (ui.Row(new BoxStyle
        {
            Width = SizeSpec.Grow(),
            Height = SizeSpec.Fit(),
            Padding = new EdgeInsets(10, 5),
            AlignCross = Align.Center,
            AlignMain = Align.SpaceBetween,
            Background = theme.SurfaceBg,
            BorderColor = theme.SurfaceBorder,
            BorderWidth = 1f,
            CornerRadii = theme.DefaultRadius,
        }))
        {
            ui.ClearScratch();
            ui.AppendScratch(_doc.FileName);
            if (_doc.IsModified) ui.AppendScratch(" *");
            ui.Label(ui.ScratchSpan, 12f, _doc.IsModified ? theme.Accent : theme.TextPrimary, FontFamily.Mono);

            ui.ClearScratch();
            ui.AppendScratch("Ln ");
            ui.AppendScratch(ln + 1);
            ui.AppendScratch(", Col ");
            ui.AppendScratch(col + 1);
            ui.AppendScratch("  |  ");
            ui.AppendScratch(_doc.Buffer.Length);
            ui.AppendScratch(" chars  |  ");
            ui.AppendScratch(_doc.Buffer.WordCount);
            ui.AppendScratch(" words  |  ");
            ui.AppendScratch(_doc.Buffer.LineCount);
            ui.AppendScratch(" lines  |  Font ");
            ui.AppendScratch((int)_doc.FontSize);
            ui.AppendScratch("px");
            ui.Label(ui.ScratchSpan, 12f, theme.TextSecondary, FontFamily.Mono);
        }
    }

    private void SaveCurrentFile()
    {
        ImGuiInterop.DownloadTextFile(_doc.FileName, _doc.Buffer.ToString());
        _doc.MarkSaved();
    }

    private async Task OpenFileAsync()
    {
        string? payload = await ImGuiInterop.OpenTextFile();
        if (string.IsNullOrEmpty(payload)) return;
        int sep = payload.IndexOf('\0');
        string name = sep >= 0 ? payload[..sep] : "opened.txt";
        string text = sep >= 0 ? payload[(sep + 1)..] : payload;
        _doc.LoadText(name, text);
        _lastBufferVersion = _doc.Buffer.Version;
        _requestRedraw?.Invoke();
    }
}
