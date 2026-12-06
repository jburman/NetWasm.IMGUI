using System;

namespace NetWasm.IMGUI.Input;

/// <summary>
/// Zero-allocation per-frame input state consumed from the InputEvent ring buffer.
/// </summary>
public sealed class InputState
{
    private const int KeyBitsetWords = 8; // 256 key codes
    private readonly uint[] _keysDown = new uint[KeyBitsetWords];
    private readonly uint[] _keysPressed = new uint[KeyBitsetWords];
    private readonly uint[] _keysReleased = new uint[KeyBitsetWords];
    private readonly uint[] _keysRepeated = new uint[KeyBitsetWords];

    private uint[] _typedChars = new uint[64];
    private int _typedCharCount;

    private char[] _textPayload = new char[256];
    private int _textPayloadLength;
    private bool _hasPastePayload;
    private bool _hasImeCommit;

    private bool[] _mouseDown = new bool[5];
    private bool[] _mousePressed = new bool[5];
    private bool[] _mouseReleased = new bool[5];

    private double _lastClickTime = -10.0;
    private Vec2 _lastClickPos;
    private bool _doubleClicked;

    public Vec2 PointerPos { get; private set; }
    public Vec2 PointerDelta { get; private set; }
    public Vec2 WheelDelta { get; private set; }
    public KeyModifiers Modifiers { get; private set; }
    public float ViewportWidth { get; private set; } = 800f;
    public float ViewportHeight { get; private set; } = 600f;
    public float Dpr { get; private set; } = 1f;

    public bool ResizedThisFrame { get; private set; }
    public bool DprChangedThisFrame { get; private set; }
    public bool FocusLostThisFrame { get; private set; }
    public bool HasAnyInputThisFrame { get; private set; }
    public bool DoubleClicked => _doubleClicked;
    public bool IsTouchPointer { get; private set; }

    public bool ConsumedPointer { get; set; }
    public bool ConsumedWheel { get; set; }
    public bool ConsumedKey { get; set; }

    public ReadOnlySpan<uint> TypedChars => _typedChars.AsSpan(0, _typedCharCount);
    public ReadOnlySpan<char> PasteText => _hasPastePayload ? _textPayload.AsSpan(0, _textPayloadLength) : ReadOnlySpan<char>.Empty;
    public ReadOnlySpan<char> ImeCommitText => _hasImeCommit ? _textPayload.AsSpan(0, _textPayloadLength) : ReadOnlySpan<char>.Empty;

    public void SetInitialViewport(float width, float height, float dpr)
    {
        ViewportWidth = MathF.Max(1f, width);
        ViewportHeight = MathF.Max(1f, height);
        Dpr = MathF.Max(0.5f, dpr);
    }

    public void SetTextPayload(ReadOnlySpan<char> text, bool isPaste, bool isImeCommit)
    {
        if (text.Length > _textPayload.Length)
        {
            int newCap = _textPayload.Length;
            while (newCap < text.Length) newCap *= 2;
            _textPayload = new char[newCap];
        }
        text.CopyTo(_textPayload);
        _textPayloadLength = text.Length;
        _hasPastePayload = isPaste;
        _hasImeCommit = isImeCommit;
    }

    public void BeginFrame(ReadOnlySpan<InputEvent> events, double totalTimeSeconds)
    {
        PointerDelta = Vec2.Zero;
        WheelDelta = Vec2.Zero;
        _typedCharCount = 0;
        _hasPastePayload = false;
        _hasImeCommit = false;
        _textPayloadLength = 0;
        ResizedThisFrame = false;
        DprChangedThisFrame = false;
        FocusLostThisFrame = false;
        _doubleClicked = false;
        ConsumedPointer = false;
        ConsumedWheel = false;
        ConsumedKey = false;
        HasAnyInputThisFrame = events.Length > 0;

        for (int i = 0; i < _mousePressed.Length; i++)
        {
            _mousePressed[i] = false;
            _mouseReleased[i] = false;
        }
        Array.Clear(_keysPressed, 0, KeyBitsetWords);
        Array.Clear(_keysReleased, 0, KeyBitsetWords);
        Array.Clear(_keysRepeated, 0, KeyBitsetWords);

        Vec2 prevPointer = PointerPos;

        for (int i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            Modifiers = (KeyModifiers)ev.Modifiers;

            switch ((InputEventType)ev.Type)
            {
                case InputEventType.PointerMove:
                    PointerPos = new Vec2(ev.X, ev.Y);
                    IsTouchPointer = (ev.Modifiers & (uint)KeyModifiers.Touch) != 0;
                    break;

                case InputEventType.PointerDown:
                    PointerPos = new Vec2(ev.X, ev.Y);
                    IsTouchPointer = (ev.Modifiers & (uint)KeyModifiers.Touch) != 0;
                    if (ev.Code < (uint)_mouseDown.Length)
                    {
                        if (!_mouseDown[ev.Code])
                        {
                            _mousePressed[ev.Code] = true;
                        }
                        _mouseDown[ev.Code] = true;
                        if (ev.Code == (uint)MouseButton.Left)
                        {
                            float dx = PointerPos.X - _lastClickPos.X;
                            float dy = PointerPos.Y - _lastClickPos.Y;
                            float dblRadiusSq = IsTouchPointer ? 400f : 36f;
                            if (totalTimeSeconds - _lastClickTime <= 0.35 && (dx * dx + dy * dy) <= dblRadiusSq)
                            {
                                _doubleClicked = true;
                                _lastClickTime = -10.0;
                            }
                            else
                            {
                                _lastClickTime = totalTimeSeconds;
                                _lastClickPos = PointerPos;
                            }
                        }
                    }
                    break;

                case InputEventType.PointerUp:
                    PointerPos = new Vec2(ev.X, ev.Y);
                    IsTouchPointer = (ev.Modifiers & (uint)KeyModifiers.Touch) != 0;
                    if (ev.Code < (uint)_mouseDown.Length)
                    {
                        _mouseDown[ev.Code] = false;
                        _mouseReleased[ev.Code] = true;
                    }
                    break;

                case InputEventType.Wheel:
                    WheelDelta = new Vec2(WheelDelta.X + ev.X, WheelDelta.Y + ev.Y);
                    break;

                case InputEventType.KeyDown:
                    if (ev.Code < 256)
                    {
                        uint word = ev.Code >> 5;
                        uint bit = 1u << (int)(ev.Code & 31);
                        if ((_keysDown[word] & bit) == 0)
                        {
                            _keysPressed[word] |= bit;
                        }
                        _keysDown[word] |= bit;
                        if ((ev.Modifiers & (uint)KeyModifiers.Repeat) != 0)
                        {
                            _keysRepeated[word] |= bit;
                        }
                    }
                    break;

                case InputEventType.KeyUp:
                    if (ev.Code < 256)
                    {
                        uint word = ev.Code >> 5;
                        uint bit = 1u << (int)(ev.Code & 31);
                        _keysDown[word] &= ~bit;
                        _keysReleased[word] |= bit;
                    }
                    break;

                case InputEventType.TextInputChar:
                    if (ev.Code >= 32)
                    {
                        if (_typedCharCount == _typedChars.Length)
                        {
                            Array.Resize(ref _typedChars, _typedChars.Length * 2);
                        }
                        _typedChars[_typedCharCount++] = ev.Code;
                    }
                    break;

                case InputEventType.Resize:
                    ViewportWidth = MathF.Max(1f, ev.X);
                    ViewportHeight = MathF.Max(1f, ev.Y);
                    ResizedThisFrame = true;
                    break;

                case InputEventType.DprChange:
                    Dpr = MathF.Max(0.5f, ev.X);
                    DprChangedThisFrame = true;
                    break;

                case InputEventType.FocusLost:
                    FocusLostThisFrame = true;
                    Array.Clear(_mouseDown, 0, _mouseDown.Length);
                    Array.Clear(_keysDown, 0, KeyBitsetWords);
                    Modifiers = KeyModifiers.None;
                    break;
            }
        }

        PointerDelta = PointerPos - prevPointer;
    }

    public bool IsMouseDown(MouseButton button = MouseButton.Left) =>
        (uint)button < (uint)_mouseDown.Length && _mouseDown[(int)button];

    public bool IsMousePressed(MouseButton button = MouseButton.Left) =>
        (uint)button < (uint)_mousePressed.Length && _mousePressed[(int)button];

    public bool IsMouseReleased(MouseButton button = MouseButton.Left) =>
        (uint)button < (uint)_mouseReleased.Length && _mouseReleased[(int)button];

    public bool IsKeyDown(KeyCode key) => GetBit(_keysDown, (uint)key);
    public bool IsKeyPressed(KeyCode key, bool allowRepeat = false) =>
        GetBit(_keysPressed, (uint)key) || (allowRepeat && GetBit(_keysRepeated, (uint)key));
    public bool IsKeyReleased(KeyCode key) => GetBit(_keysReleased, (uint)key);

    public bool HasShift => (Modifiers & KeyModifiers.Shift) != 0;
    public bool HasCtrl => (Modifiers & KeyModifiers.Ctrl) != 0;
    public bool HasAlt => (Modifiers & KeyModifiers.Alt) != 0;
    public bool HasMeta => (Modifiers & KeyModifiers.Meta) != 0;
    public bool HasCtrlOrMeta => (Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Meta)) != 0;

    private static bool GetBit(uint[] words, uint code)
    {
        if (code >= 256) return false;
        return (words[code >> 5] & (1u << (int)(code & 31))) != 0;
    }
}
