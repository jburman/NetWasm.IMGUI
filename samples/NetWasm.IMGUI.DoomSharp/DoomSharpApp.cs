using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using DoomSharp;
using NetWasm.IMGUI.Browser.Interop;
using NetWasm.IMGUI.Context;
using NetWasm.IMGUI.Input;
using NetWasm.IMGUI.Layout;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.DoomSharp;

public sealed class DoomSharpApp
{
    private const uint FramebufferTextureId = 1;
    private const double TickDuration = 1.0 / 35.0;

    private static readonly (int Width, int Height, string Label)[] ResolutionPresets =
    {
        (640, 400, "640x400"),
        (480, 300, "480x300"),
        (320, 200, "320x200"),
    };

    private int _resIndex;
    private int _frameWidth = 640;
    private int _frameHeight = 400;
    private Renderer _renderer = new(640, 400);
    private Renderer _benchmarkRenderer = new(640, 400);
    private readonly global::DoomSharp.Input _doomInput = new();
    private readonly byte[] _rgba = new byte[640 * 400 * 4];
    private readonly Dictionary<string, byte[]?> _soundCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]?> _musicCache = new(StringComparer.Ordinal);

    private Wad? _wad;
    private Game? _game;
    private Game? _benchmarkGame;
    private int _mapIndex;
    private double _accumulator;
    private bool _muted;
    private bool _showFps = true;
    private bool _isLoading = true;
    private string _statusMessage = "Loading Freedoom WAD...";
    private string _canvasSelector = "#canvas";
    private Action? _requestRedraw;

    // FPS & render-time metrics
    private float _fpsSmoothed = 60f;
    private float _frameMsSmoothed = 16.6f;
    private float _doomRenderMsSmoothed;
    private bool _textureInitialized;

    public void Attach(string canvasSelector, Action requestRedraw)
    {
        _canvasSelector = canvasSelector;
        _requestRedraw = requestRedraw;
    }

    public async Task LoadFreedoomAsync()
    {
        _isLoading = true;
        _statusMessage = "Downloading Freedoom WAD (~27.5 MB)...";
        _requestRedraw?.Invoke();

        try
        {
            byte[] bytes = await DoomHostInterop.FetchWad("./assets/freedoom/freedoom1.wad");
            LoadWadBytes(bytes, preferredMap: null);
        }
        catch (Exception ex)
        {
            _isLoading = false;
            _statusMessage = $"Failed to load WAD: {ex.Message}";
            _requestRedraw?.Invoke();
        }
    }

    private async Task PickAndLoadWadAsync()
    {
        try
        {
            byte[] bytes = await DoomHostInterop.PickWadFile();
            if (bytes.Length == 0) return;
            LoadWadBytes(bytes, preferredMap: null);
        }
        catch (Exception ex)
        {
            _statusMessage = $"Cannot load WAD: {ex.Message}";
            _requestRedraw?.Invoke();
        }
    }

    private void LoadWadBytes(byte[] bytes, string? preferredMap)
    {
        var wad = new Wad(bytes);
        if (wad.Maps.Count == 0)
        {
            _statusMessage = "Selected WAD contains no classic maps.";
            _isLoading = false;
            _requestRedraw?.Invoke();
            return;
        }

        _wad = wad;
        _mapIndex = 0;
        if (!string.IsNullOrWhiteSpace(preferredMap))
        {
            string target = preferredMap.Trim().ToUpperInvariant();
            for (int i = 0; i < wad.Maps.Count; i++)
            {
                if (string.Equals(wad.Maps[i], target, StringComparison.OrdinalIgnoreCase))
                {
                    _mapIndex = i;
                    break;
                }
            }
        }

        StartMap(_wad.Maps[_mapIndex]);
    }

    private void StartMap(string mapName)
    {
        if (_wad is null) return;

        DoomHostInterop.StopMusic();
        _soundCache.Clear();
        _musicCache.Clear();

        var next = new Game(_wad, mapName);
        next.PlaySound = PlaySoundEffect;
        next.PlayMusic = PlayMusicTrack;
        next.SaveGame = DoomHostInterop.SaveGame;
        next.LoadGame = DoomHostInterop.LoadGame;

        _game = next;
        _benchmarkGame = new Game(_wad, mapName);
        _accumulator = 0;
        _doomInput.Held = Buttons.None;
        _doomInput.MouseX = 0;
        _isLoading = false;
        _statusMessage = $"Playing {mapName} — Click the game viewport to lock mouse & enable audio.";

        next.StartMusic();
        RenderDoomToFramebuffer(next);
        _requestRedraw?.Invoke();
    }

    private void PlaySoundEffect(string name)
    {
        if (_muted || _game is null) return;
        if (!_soundCache.TryGetValue(name, out byte[]? pcm))
        {
            short[]? samples = _game.Assets.Sound(name);
            pcm = samples is null ? null : ConvertPcm16(samples);
            _soundCache[name] = pcm;
        }
        if (pcm is not null && pcm.Length > 0)
        {
            DoomHostInterop.PlaySound(pcm, Assets.SoundSampleRate);
        }
    }

    private void PlayMusicTrack(string? name)
    {
        if (_muted || _game is null) return;
        if (string.IsNullOrEmpty(name))
        {
            DoomHostInterop.StopMusic();
            return;
        }
        if (!_musicCache.TryGetValue(name, out byte[]? pcm))
        {
            short[]? samples = _game.Assets.Music(name);
            pcm = samples is null ? null : ConvertPcm16(samples);
            _musicCache[name] = pcm;
        }
        if (pcm is not null && pcm.Length > 0)
        {
            DoomHostInterop.PlayMusic(name, pcm, Assets.SoundSampleRate);
        }
    }

    private static byte[] ConvertPcm16(short[] samples)
    {
        byte[] bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2), samples[i]);
        }
        return bytes;
    }

    public void Dispose()
    {
        DoomHostInterop.StopMusic();
        DoomHostInterop.ExitPointerLock();
        if (_textureInitialized)
        {
            ImGuiInterop.DestroyImageTexture((int)FramebufferTextureId);
            _textureInitialized = false;
        }
    }

    public void RenderFrame(ImGuiContext ui)
    {
        if (ui.DeltaTime > 0.0001f)
        {
            float instFps = 1f / ui.DeltaTime;
            float instMs = ui.DeltaTime * 1000f;
            _fpsSmoothed = _fpsSmoothed * 0.9f + instFps * 0.1f;
            _frameMsSmoothed = _frameMsSmoothed * 0.9f + instMs * 0.1f;
        }

        var theme = ImGuiTheme.Dark();
        theme.CanvasBg = Color32.FromHex(0x090B10);
        theme.SurfaceBg = Color32.FromHex(0x11151E);
        theme.SurfaceBorder = Color32.FromHex(0x232A3B);
        ui.Theme = theme;

        if (_game is not null)
        {
            ui.SuppressTabFocusCycle();
            TickDoom(ui);
        }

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
            RenderViewport(ui);
            RenderStatusBar(ui);
        }

        if (_game is not null || _isLoading)
        {
            ui.RequestRedraw();
        }
    }

    private void TickDoom(ImGuiContext ui)
    {
        var game = _game!;
        UpdateInputFromImGui(ui);

        if (ui.Input.FocusLostThisFrame)
        {
            _doomInput.Held = Buttons.None;
            _doomInput.MouseX = 0;
        }

        _doomInput.MouseX += DoomHostInterop.ConsumeMouseDeltaX();
        _accumulator += Math.Clamp(ui.DeltaTime, 0f, 0.25f);

        bool ticked = false;
        while (_accumulator >= TickDuration)
        {
            game.Tick(_doomInput, TickDuration);
            _accumulator -= TickDuration;
            ticked = true;
        }

        if (ticked || !_textureInitialized)
        {
            long t0 = Stopwatch.GetTimestamp();
            RenderDoomToFramebuffer(game);
            long t1 = Stopwatch.GetTimestamp();
            float renderMs = (float)((t1 - t0) * 1000.0 / Stopwatch.Frequency);
            _doomRenderMsSmoothed = _doomRenderMsSmoothed == 0f
                ? renderMs
                : _doomRenderMsSmoothed * 0.85f + renderMs * 0.15f;
        }
    }

    private void UpdateInputFromImGui(ImGuiContext ui)
    {
        var inp = ui.Input;
        Buttons held = Buttons.None;

        if (inp.IsKeyDown(KeyCode.W) || inp.IsKeyDown(KeyCode.Up)) held |= Buttons.Forward;
        if (inp.IsKeyDown(KeyCode.S) || inp.IsKeyDown(KeyCode.Down)) held |= Buttons.Back;
        if (inp.IsKeyDown(KeyCode.A)) held |= Buttons.Left;
        if (inp.IsKeyDown(KeyCode.D)) held |= Buttons.Right;
        if (inp.IsKeyDown(KeyCode.Left)) held |= Buttons.TurnLeft;
        if (inp.IsKeyDown(KeyCode.Right)) held |= Buttons.TurnRight;
        if (inp.IsKeyDown(KeyCode.E) || inp.IsKeyDown(KeyCode.Space)) held |= Buttons.Use;
        if (inp.IsKeyDown(KeyCode.Shift)) held |= Buttons.Run;
        if (inp.IsKeyDown(KeyCode.Control) || DoomHostInterop.IsMouseFireDown()) held |= Buttons.Fire;
        if (inp.IsKeyDown(KeyCode.D1)) held |= Buttons.Pistol;
        if (inp.IsKeyDown(KeyCode.D2)) held |= Buttons.Shotgun;
        if (inp.IsKeyDown(KeyCode.D3)) held |= Buttons.Chainsaw;
        if (inp.IsKeyDown(KeyCode.D4)) held |= Buttons.Chaingun;
        if (inp.IsKeyDown(KeyCode.D5)) held |= Buttons.RocketLauncher;
        if (inp.IsKeyDown(KeyCode.D6)) held |= Buttons.PlasmaRifle;
        if (inp.IsKeyDown(KeyCode.D7)) held |= Buttons.BFG9000;
        if (inp.IsKeyDown(KeyCode.Tab)) held |= Buttons.Map;
        if (inp.IsKeyDown(KeyCode.R)) held |= Buttons.Restart;
        if (inp.IsKeyDown(KeyCode.F1)) held |= Buttons.Menu;
        if (inp.IsKeyDown(KeyCode.F5)) held |= Buttons.Save;
        if (inp.IsKeyDown(KeyCode.F9)) held |= Buttons.Load;

        _doomInput.Held = held;
    }

    private void RenderDoomToFramebuffer(Game game)
    {
        _renderer.Render(game);
        int[] pixels = _renderer.Pixels;
        int count = pixels.Length;
        Span<uint> dst = MemoryMarshal.Cast<byte, uint>(_rgba.AsSpan(0, count * 4));
        for (int i = 0; i < count; i++)
        {
            uint c = (uint)pixels[i];
            dst[i] = 0xFF000000u | (c & 0x0000FF00u) | ((c & 0x00FF0000u) >> 16) | ((c & 0x000000FFu) << 16);
        }
        ImGuiInterop.UploadImageTexture((int)FramebufferTextureId, _rgba.AsSpan(0, count * 4), _frameWidth, _frameHeight);
        _textureInitialized = true;
    }

    private void CycleResolution()
    {
        _resIndex = (_resIndex + 1) % ResolutionPresets.Length;
        var preset = ResolutionPresets[_resIndex];
        _frameWidth = preset.Width;
        _frameHeight = preset.Height;
        _renderer = new Renderer(_frameWidth, _frameHeight);
        _benchmarkRenderer = new Renderer(_frameWidth, _frameHeight);
        _textureInitialized = false;
        if (_game is not null)
        {
            RenderDoomToFramebuffer(_game);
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
            Gap = 8,
            AlignCross = Align.Center,
            AlignMain = Align.SpaceBetween,
            Background = theme.SurfaceBg,
            BorderColor = theme.SurfaceBorder,
            BorderWidth = 1f,
            CornerRadii = 8,
        }))
        {
            using (ui.Row(new BoxStyle { Width = SizeSpec.Fit(), Height = SizeSpec.Fit(), Gap = 8, AlignCross = Align.Center }))
            {
                ui.Label("DOOMSHARP", 15f, Color32.FromHex(0xF97316), FontFamily.Mono);
                if (_wad is not null && _mapIndex < _wad.Maps.Count)
                {
                    ui.Label(_wad.Maps[_mapIndex], 13f, Color32.Yellow, FontFamily.Mono);
                }

                if (ui.Button("Restart") && _wad is not null)
                {
                    StartMap(_wad.Maps[_mapIndex]);
                }

                if (ui.Button("Next Map") && _wad is not null && _wad.Maps.Count > 0)
                {
                    _mapIndex = (_mapIndex + 1) % _wad.Maps.Count;
                    StartMap(_wad.Maps[_mapIndex]);
                }

                if (ui.Button("Load WAD"))
                {
                    _ = PickAndLoadWadAsync();
                }

                if (ui.Button("Save (F5)") && _game is not null)
                {
                    DoomHostInterop.SaveGame(_game.Save());
                    _statusMessage = $"Saved {_game.Map.Name} to localStorage.";
                }

                if (ui.Button("Load (F9)") && _game is not null)
                {
                    string? json = DoomHostInterop.LoadGame();
                    string? loadErr = null;
                    if (!string.IsNullOrEmpty(json) && _game.TryLoad(json, out loadErr))
                    {
                        _statusMessage = $"Loaded saved {_game.Map.Name} state.";
                    }
                    else
                    {
                        _statusMessage = loadErr ?? "No compatible saved state found.";
                    }
                }

                if (ui.Button("Bench 120f") && _benchmarkGame is not null)
                {
                    long b0 = Stopwatch.GetTimestamp();
                    int checksum = 0;
                    for (int i = 0; i < 120; i++)
                    {
                        _benchmarkRenderer.Render(_benchmarkGame);
                        checksum = unchecked(checksum * 31 + _benchmarkRenderer.Pixels[(i * 7919) % _benchmarkRenderer.Pixels.Length]);
                    }
                    long b1 = Stopwatch.GetTimestamp();
                    double ms = (b1 - b0) * 1000.0 / Stopwatch.Frequency;
                    _statusMessage = $"120 software renders: {ms:0.0} ms (checksum {checksum})";
                }
            }

            using (ui.Row(new BoxStyle { Width = SizeSpec.Fit(), Height = SizeSpec.Fit(), Gap = 12, AlignCross = Align.Center }))
            {
                if (ui.Button(ResolutionPresets[_resIndex].Label, id: "res-btn"))
                {
                    CycleResolution();
                }

                if (ui.Checkbox("Mute", ref _muted))
                {
                    if (_muted)
                    {
                        DoomHostInterop.StopMusic();
                    }
                    else if (_game is not null)
                    {
                        _musicCache.Clear();
                        _game.StartMusic();
                    }
                }

                ui.Checkbox("FPS", ref _showFps);
            }
        }
    }

    private void RenderViewport(ImGuiContext ui)
    {
        var theme = ui.Theme;
        using (var canvas = ui.Canvas("doom-viewport", new BoxStyle
        {
            Width = SizeSpec.Grow(),
            Height = SizeSpec.Grow(),
            Background = Color32.Black,
            BorderColor = theme.SurfaceBorder,
            BorderWidth = 1f,
            CornerRadii = 8,
        }, out var rect))
        {
            float availW = rect.Width > 16f ? rect.Width : _frameWidth;
            float availH = rect.Height > 16f ? rect.Height : _frameHeight;
            float scale = MathF.Min(availW / _frameWidth, availH / _frameHeight);
            float drawW = _frameWidth * scale;
            float drawH = _frameHeight * scale;
            float ox = (availW - drawW) * 0.5f;
            float oy = (availH - drawH) * 0.5f;

            DoomHostInterop.ConfigureViewportInput(_canvasSelector, rect.X + ox, rect.Y + oy, drawW, drawH);

            if (_textureInitialized)
            {
                canvas.Image(new Rect(ox, oy, drawW, drawH), FramebufferTextureId, Color32.White);
            }
            else
            {
                canvas.RoundedRect(new Rect(ox, oy, drawW, drawH), Color32.FromHex(0x0D1117), 6);
                canvas.Text(new Vec2(ox + 24f, oy + drawH * 0.5f - 10f), _statusMessage.AsSpan(), Color32.White, 16f, FontFamily.Mono);
            }

            if (_showFps)
            {
                int fpsInt = (int)MathF.Round(_fpsSmoothed);
                Color32 fpsCol = fpsInt >= 50
                    ? Color32.FromHex(0x4ADE80)
                    : (fpsInt >= 30 ? Color32.Yellow : Color32.Red);

                ui.ClearScratch();
                ui.AppendScratch(fpsInt);
                ui.AppendScratch(" FPS | ");
                ui.AppendScratch(_frameMsSmoothed, "0.0");
                ui.AppendScratch(" ms (sw ");
                ui.AppendScratch(_doomRenderMsSmoothed, "0.0");
                ui.AppendScratch(" ms)");

                float pillW = 222f;
                float pillH = 26f;
                float px = MathF.Max(8f, availW - pillW - 10f);
                float py = 10f;
                canvas.RoundedRect(
                    new Rect(px, py, pillW, pillH),
                    new Color32(10, 14, 22, 205),
                    6,
                    Color32.FromHex(0x334155),
                    1f);
                canvas.Text(new Vec2(px + 10f, py + 5f), ui.ScratchSpan, fpsCol, 12f, FontFamily.Mono);
            }
        }
    }

    private void RenderStatusBar(ImGuiContext ui)
    {
        var theme = ui.Theme;
        bool locked = DoomHostInterop.IsPointerLocked();

        using (ui.Row(new BoxStyle
        {
            Width = SizeSpec.Grow(),
            Height = SizeSpec.Fit(),
            Padding = new EdgeInsets(10, 5),
            Gap = 12,
            AlignCross = Align.Center,
            AlignMain = Align.SpaceBetween,
            Background = theme.SurfaceBg,
            BorderColor = theme.SurfaceBorder,
            BorderWidth = 1f,
            CornerRadii = 8,
        }))
        {
            ui.Label(_statusMessage.AsSpan(), 12f, locked ? Color32.FromHex(0x4ADE80) : theme.TextPrimary, FontFamily.Mono, ellipsis: true, width: SizeSpec.Grow());
            ui.Label("WASD/Arrows: Move  Ctrl/Click: Fire  E/Space: Use  Shift: Run  1-7: Weapons  Tab: Map  Esc: Unlock", 11f, theme.TextSecondary, FontFamily.Mono);
        }
    }
}
