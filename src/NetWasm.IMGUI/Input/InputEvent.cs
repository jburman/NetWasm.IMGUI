using System.Runtime.InteropServices;

namespace NetWasm.IMGUI.Input;

public enum InputEventType : uint
{
    None = 0,
    PointerMove = 1,
    PointerDown = 2,
    PointerUp = 3,
    Wheel = 4,
    KeyDown = 5,
    KeyUp = 6,
    TextInputChar = 7,
    Resize = 8,
    DprChange = 9,
    ClipboardPaste = 10,
    ImeCommit = 11,
    FocusLost = 12,
}

/// <summary>24-byte input event record packed identically in JS DataView and C#.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct InputEvent
{
    public uint Type;      // InputEventType
    public uint Modifiers; // Bitmask: Shift=1, Ctrl=2, Alt=4, Meta=8, Repeat=16
    public uint Code;      // MouseButton, KeyCode enum, or UTF-32 codepoint
    public uint Extra;     // PointerId or payload length
    public float X;        // Pointer X, Wheel dX, or Viewport Width
    public float Y;        // Pointer Y, Wheel dY, or Viewport Height
}
