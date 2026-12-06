using System;

namespace NetWasm.IMGUI.Input;

[Flags]
public enum KeyModifiers : uint
{
    None = 0,
    Shift = 1 << 0,
    Ctrl = 1 << 1,
    Alt = 1 << 2,
    Meta = 1 << 3,
    Repeat = 1 << 4,
    Touch = 1 << 5,
}

public enum MouseButton : uint
{
    Left = 0,
    Middle = 1,
    Right = 2,
}

public enum CursorStyle : int
{
    Default = 0,
    Pointer = 1,
    Text = 2,
    ResizeEW = 3,
    ResizeNS = 4,
    Grab = 5,
    Grabbing = 6,
    NotAllowed = 7,
}

/// <summary>Platform-neutral virtual key codes packed into InputEvent.Code.</summary>
public enum KeyCode : uint
{
    None = 0,
    Backspace = 8,
    Tab = 9,
    Enter = 13,
    Shift = 16,
    Control = 17,
    Escape = 27,
    Space = 32,
    PageUp = 33,
    PageDown = 34,
    End = 35,
    Home = 36,
    Left = 37,
    Up = 38,
    Right = 39,
    Down = 40,
    Delete = 46,

    D0 = 48, D1 = 49, D2 = 50, D3 = 51, D4 = 52,
    D5 = 53, D6 = 54, D7 = 55, D8 = 56, D9 = 57,

    A = 65, B = 66, C = 67, D = 68, E = 69, F = 70, G = 71, H = 72, I = 73,
    J = 74, K = 75, L = 76, M = 77, N = 78, O = 79, P = 80, Q = 81, R = 82,
    S = 83, T = 84, U = 85, V = 86, W = 87, X = 88, Y = 89, Z = 90,

    F1 = 112, F2 = 113, F3 = 114, F4 = 115, F5 = 116, F6 = 117,
    F7 = 118, F8 = 119, F9 = 120, F10 = 121, F11 = 122, F12 = 123,
}
