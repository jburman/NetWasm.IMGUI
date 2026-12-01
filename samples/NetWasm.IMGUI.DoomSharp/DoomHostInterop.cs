using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;

namespace NetWasm.IMGUI.DoomSharp;

internal static class DoomHostInterop
{
    [JSImport("fetchWad", "doom.host")]
    internal static extern Task<byte[]> FetchWad(string url);

    [JSImport("pickWadFile", "doom.host")]
    internal static extern Task<byte[]> PickWadFile();

    [JSImport("saveGame", "doom.host")]
    internal static extern void SaveGame(string json);

    [JSImport("loadGame", "doom.host")]
    internal static extern string? LoadGame();

    [JSImport("configureViewportInput", "doom.host")]
    internal static extern void ConfigureViewportInput(string canvasSelector, float x, float y, float w, float h);

    [JSImport("isPointerLocked", "doom.host")]
    internal static extern bool IsPointerLocked();

    [JSImport("exitPointerLock", "doom.host")]
    internal static extern void ExitPointerLock();

    [JSImport("consumeMouseDeltaX", "doom.host")]
    internal static extern double ConsumeMouseDeltaX();

    [JSImport("isMouseFireDown", "doom.host")]
    internal static extern bool IsMouseFireDown();

    [JSImport("playSound", "doom.host")]
    internal static extern void PlaySound(ReadOnlySpan<byte> pcmBytes, int sampleRate);

    [JSImport("playMusic", "doom.host")]
    internal static extern void PlayMusic(string name, ReadOnlySpan<byte> pcmBytes, int sampleRate);

    [JSImport("stopMusic", "doom.host")]
    internal static extern void StopMusic();
}
