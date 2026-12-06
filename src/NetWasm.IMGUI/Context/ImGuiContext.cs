using System;
using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Input;

namespace NetWasm.IMGUI.Context;

/// <summary>
/// Core Immediate Mode UI context holding input, ID stack, widget state store,
/// hit-test cache, focus/capture state, and pooled draw lists.
/// </summary>
public sealed partial class ImGuiContext
{
    public InputState Input { get; } = new();
    public IdStack Ids { get; } = new();
    public WidgetStateStore States { get; } = new();
    public HitTestCache HitTests { get; } = new();
    public DrawList DrawList { get; } = new();
    public ImGuiTheme Theme { get; set; } = ImGuiTheme.Dark();

    private readonly char[] _scratchChars = new char[512];
    private int _scratchLen;
    private bool _focusedWantsTab;

    public int FrameIndex { get; private set; }
    public float DeltaTime { get; private set; }
    public double TotalTime { get; private set; }

    public uint HotId { get; private set; }
    public uint ActiveId { get; private set; }
    public uint FocusedId { get; private set; }
    public uint ActivatedThisFrameId { get; private set; }
    public uint TextFocusedId { get; private set; }
    public Rect TextFocusedCaretRect { get; private set; }

    public CursorStyle Cursor { get; set; }
    public bool NeedsRedraw { get; private set; }
    public bool WantsPointerCapture => ActiveId != 0;

    // Optional hooks wired by Layout / Text / Browser partial components
    partial void OnBeginFrameCore();
    partial void OnEndFrameCore();

    public void RequestRedraw() => NeedsRedraw = true;

    public void SetFocusedId(uint widgetId)
    {
        if (FocusedId != widgetId)
        {
            FocusedId = widgetId;
            NeedsRedraw = true;
        }
    }

    public void SetActiveId(uint widgetId)
    {
        if (ActiveId != widgetId)
        {
            ActiveId = widgetId;
            NeedsRedraw = true;
        }
    }

    public void ClearActiveId()
    {
        if (ActiveId != 0)
        {
            ActiveId = 0;
            NeedsRedraw = true;
        }
    }

    public void SetTextInputFocus(uint widgetId, Rect caretRect)
    {
        TextFocusedId = widgetId;
        TextFocusedCaretRect = caretRect;
    }

    public void BeginFrame(ReadOnlySpan<InputEvent> events, float deltaTime)
    {
        FrameIndex++;
        DeltaTime = Math.Clamp(deltaTime, 0f, 0.25f);
        TotalTime += DeltaTime;
        NeedsRedraw = false;
        ActivatedThisFrameId = 0;
        TextFocusedId = 0;
        Cursor = CursorStyle.Default;

        Input.BeginFrame(events, TotalTime);
        Ids.Reset();
        HitTests.BeginFrame();
        DrawList.Reset(Input.ViewportWidth, Input.ViewportHeight);

        if (Input.HasAnyInputThisFrame || Input.ResizedThisFrame || Input.DprChangedThisFrame)
        {
            NeedsRedraw = true;
        }

        if (Input.FocusLostThisFrame)
        {
            ActiveId = 0;
            HotId = 0;
        }

        // Compute HotId from previous frame's Z-layered hit-test cache.
        // On touchscreens, clear HotId after the finger lifts so controls do not stay stuck in hover state.
        uint hit = HitTests.HitTest(Input.PointerPos);
        if (Input.IsTouchPointer && !Input.IsMouseDown(MouseButton.Left) && !Input.IsMouseReleased(MouseButton.Left) && ActiveId == 0)
        {
            HotId = 0;
        }
        else
        {
            HotId = hit;
        }

        // Keyboard Tab focus cycling (skip if a multiline TextInput wants Tab or key already consumed)
        if (Input.IsKeyPressed(KeyCode.Tab, allowRepeat: true) && !Input.ConsumedKey && !_focusedWantsTab)
        {
            uint nextFocus = HitTests.GetNextFocusable(FocusedId, Input.HasShift);
            if (nextFocus != 0)
            {
                FocusedId = nextFocus;
                NeedsRedraw = true;
            }
        }
        _focusedWantsTab = false;

        // Clear focus on background click if click hit nothing focusable
        if (Input.IsMousePressed(MouseButton.Left) && hit == 0)
        {
            FocusedId = 0;
        }

        OnBeginFrameCore();
    }

    public void EndFrame()
    {
        OnEndFrameCore();

        // Release ActiveId on mouse release after widgets have observed IsMouseReleased
        if (Input.IsMouseReleased(MouseButton.Left) && ActiveId != 0)
        {
            ActiveId = 0;
            NeedsRedraw = true;
        }

        // Prune stale widget state periodically
        if ((FrameIndex & 31) == 0)
        {
            States.PruneStale(FrameIndex, maxUnseenFrames: 120);
        }

        DrawList.BuildMergedBuffers();
    }

    // --- ID Stack Helpers ---
    public void PushId(ReadOnlySpan<char> key) => Ids.PushId(key);
    public void PushId(string key) => Ids.PushId(key.AsSpan());
    public void PushId(int key) => Ids.PushId(key);
    public void PopId() => Ids.PopId();
    public uint GetId(ReadOnlySpan<char> key) => Ids.GetId(key);
    public uint GetId(string key) => Ids.GetId(key.AsSpan());
    public uint GetId(int key) => Ids.GetId(key);

    internal void SetFocusedWantsTab() => _focusedWantsTab = true;
    public void SuppressTabFocusCycle() => _focusedWantsTab = true;

    // --- Hit-Test & Interaction Helpers ---
    public bool CheckInteractiveState(
        uint widgetId,
        Rect bounds,
        ZLayer layer,
        bool focusable,
        out bool hovered,
        out bool active,
        out bool focused,
        out bool clicked,
        bool recordHitTest = true,
        bool activateOnEnterOrSpace = true)
    {
        bool pointerInside = HitTests.TryGetPreviousRect(widgetId, out var prevRect, out var prevClip)
            ? (prevClip.Contains(Input.PointerPos.X, Input.PointerPos.Y) && prevRect.Contains(Input.PointerPos))
            : false;

        hovered = (HotId == widgetId) && (ActiveId == 0 || ActiveId == widgetId);
        if (ActiveId == widgetId)
        {
            hovered = pointerInside;
        }

        if (hovered && Input.IsMousePressed(MouseButton.Left))
        {
            ActiveId = widgetId;
            if (focusable)
            {
                FocusedId = widgetId;
            }
            NeedsRedraw = true;
        }

        active = ActiveId == widgetId;
        focused = focusable && FocusedId == widgetId;

        clicked = false;
        if (active && Input.IsMouseReleased(MouseButton.Left) && pointerInside)
        {
            clicked = true;
            ActivatedThisFrameId = widgetId;
            NeedsRedraw = true;
        }
        else if (activateOnEnterOrSpace && focused && !Input.ConsumedKey &&
                 (Input.IsKeyPressed(KeyCode.Enter) || Input.IsKeyPressed(KeyCode.Space)))
        {
            clicked = true;
            ActivatedThisFrameId = widgetId;
            Input.ConsumedKey = true;
            NeedsRedraw = true;
        }

        // Record for next frame's hit-testing when not already recorded by LayoutEngine at EndFrame
        if (recordHitTest)
        {
            HitTests.Record(new HitTestEntry
            {
                WidgetId = widgetId,
                Bounds = bounds,
                ClipRect = DrawList.Clips.CurrentRect,
                Layer = layer,
                IsInteractive = true,
                BlocksPointer = true,
                Focusable = focusable,
            });
        }

        return clicked;
    }

    public bool IsLayoutActive { get; private set; }
    internal void SetLayoutActive(bool active) => IsLayoutActive = active;

    // --- Zero-Allocation Formatting Scratch ---
    public void ClearScratch() => _scratchLen = 0;

    public void AppendScratch(ReadOnlySpan<char> text)
    {
        int avail = _scratchChars.Length - _scratchLen;
        int copy = Math.Min(avail, text.Length);
        text[..copy].CopyTo(_scratchChars.AsSpan(_scratchLen));
        _scratchLen += copy;
    }

    public void AppendScratch(int value, ReadOnlySpan<char> format = default)
    {
        if (value.TryFormat(_scratchChars.AsSpan(_scratchLen), out int written, format))
        {
            _scratchLen += written;
        }
    }

    public void AppendScratch(float value, ReadOnlySpan<char> format = default)
    {
        if (value.TryFormat(_scratchChars.AsSpan(_scratchLen), out int written, format))
        {
            _scratchLen += written;
        }
    }

    public ReadOnlySpan<char> ScratchSpan => _scratchChars.AsSpan(0, _scratchLen);

    public ReadOnlySpan<char> FormatInt(ReadOnlySpan<char> prefix, int value, ReadOnlySpan<char> suffix = default)
    {
        ClearScratch();
        AppendScratch(prefix);
        AppendScratch(value);
        AppendScratch(suffix);
        return ScratchSpan;
    }

    public ReadOnlySpan<char> FormatFloat(ReadOnlySpan<char> prefix, float value, ReadOnlySpan<char> format = default, ReadOnlySpan<char> suffix = default)
    {
        ClearScratch();
        AppendScratch(prefix);
        AppendScratch(value, format);
        AppendScratch(suffix);
        return ScratchSpan;
    }
}
