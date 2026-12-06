using System;
using NetWasm.IMGUI.Context;
using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Input;
using NetWasm.IMGUI.Layout;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.LaserHockey;

public sealed class LaserHockeyApp
{
    private readonly LaserHockeyGame _game = new();
    private readonly ImGuiTextBuffer _playerName = new("YOU");
    private bool _settingsOpen;
    private Rect _lastRinkScreenRect;
    private float _lastScale = 1f;
    private float _lastOriginX;
    private float _lastOriginY;
    private bool _pointerControlling;

    public LaserHockeyGame Game => _game;

    public void RenderFrame(ImGuiContext ui)
    {
        var theme = ImGuiTheme.Dark();
        theme.CanvasBg = Color32.FromHex(0x05070E);
        theme.SurfaceBg = Color32.FromHex(0x0B1020);
        theme.SurfaceElevatedBg = Color32.FromHex(0x111933);
        theme.SurfaceBorder = Color32.FromHex(0x1E2B4A);
        theme.Accent = Color32.FromHex(0x06B6D4);
        theme.AccentHover = Color32.FromHex(0x22D3EE);
        theme.AccentActive = Color32.FromHex(0x0891B2);
        theme.TextOnAccent = Color32.FromHex(0x031117);
        ui.Theme = theme;

        HandleInput(ui);

        bool compact = ui.Input.ViewportWidth < 460f;
        float outerPad = compact ? 6f : 12f;

        using (ui.Column(new BoxStyle
        {
            Width = SizeSpec.Grow(),
            Height = SizeSpec.Grow(),
            Padding = outerPad,
            Gap = compact ? 6f : 10f,
            Background = theme.CanvasBg,
            AlignCross = Align.Center,
        }))
        {
            RenderHud(ui, compact);
            RenderRinkCanvas(ui);
        }

        RenderOverlays(ui);

        if (_game.State == HockeyState.Playing ||
            _game.State == HockeyState.GoalPause ||
            HasActiveSparks())
        {
            ui.RequestRedraw();
        }
    }

    private void HandleInput(ImGuiContext ui)
    {
        if (ui.Input.IsKeyPressed(KeyCode.Escape) && !_settingsOpen)
        {
            if (_game.State == HockeyState.Playing)
            {
                _game.State = HockeyState.Paused;
                _settingsOpen = true;
            }
            else if (_game.State == HockeyState.Paused)
            {
                _game.State = HockeyState.Playing;
            }
            ui.RequestRedraw();
        }

        if (!_settingsOpen &&
            (_game.State == HockeyState.Title || _game.State == HockeyState.MatchOver) &&
            (ui.Input.IsKeyPressed(KeyCode.Enter) || ui.Input.IsKeyPressed(KeyCode.Space)))
        {
            _game.StartNewMatch();
            ui.RequestRedraw();
            return;
        }

        HockeyInput hInput = default;
        bool blockedByOverlay = _settingsOpen || _game.State == HockeyState.Title || _game.State == HockeyState.Paused || _game.State == HockeyState.MatchOver;

        if (!blockedByOverlay && _lastRinkScreenRect.Width > 20f && _lastScale > 0.01f)
        {
            Vec2 ptr = ui.Input.PointerPos;
            bool insideCanvas = _lastRinkScreenRect.Contains(ptr);

            if (ui.Input.IsTouchPointer)
            {
                // On touchscreens, dragging anywhere on the canvas moves the bottom mallet directly
                if (ui.Input.IsMousePressed(MouseButton.Left) && insideCanvas && ui.ActiveId == 0)
                {
                    _pointerControlling = true;
                }
                if (!ui.Input.IsMouseDown(MouseButton.Left))
                {
                    _pointerControlling = false;
                }
                if (_pointerControlling)
                {
                    hInput.HasPointerTarget = true;
                    hInput.TargetX = (ptr.X - (_lastRinkScreenRect.X + _lastOriginX)) / _lastScale;
                    hInput.TargetY = (ptr.Y - (_lastRinkScreenRect.Y + _lastOriginY)) / _lastScale;
                }
            }
            else
            {
                // On desktop, hover or click-drag inside the rink moves the bottom mallet smoothly
                if (insideCanvas && ui.ActiveId == 0)
                {
                    hInput.HasPointerTarget = true;
                    hInput.TargetX = (ptr.X - (_lastRinkScreenRect.X + _lastOriginX)) / _lastScale;
                    hInput.TargetY = (ptr.Y - (_lastRinkScreenRect.Y + _lastOriginY)) / _lastScale;
                }
                _pointerControlling = ui.Input.IsMouseDown(MouseButton.Left) && insideCanvas;
            }

            if (!hInput.HasPointerTarget)
            {
                float kx = 0f;
                float ky = 0f;
                if (ui.Input.IsKeyDown(KeyCode.Left) || ui.Input.IsKeyDown(KeyCode.A)) kx -= 1f;
                if (ui.Input.IsKeyDown(KeyCode.Right) || ui.Input.IsKeyDown(KeyCode.D)) kx += 1f;
                if (ui.Input.IsKeyDown(KeyCode.Up) || ui.Input.IsKeyDown(KeyCode.W)) ky -= 1f;
                if (ui.Input.IsKeyDown(KeyCode.Down) || ui.Input.IsKeyDown(KeyCode.S)) ky += 1f;
                hInput.KeyMoveX = kx;
                hInput.KeyMoveY = ky;
            }
        }
        else
        {
            _pointerControlling = false;
        }

        _game.Update(ui.DeltaTime, in hInput);
    }

    private void RenderHud(ImGuiContext ui, bool compact)
    {
        var theme = ui.Theme;
        float maxBarW = MathF.Min(540f, ui.Input.ViewportWidth - (compact ? 12f : 24f));

        using (ui.Row(new BoxStyle
        {
            Width = SizeSpec.Grow(max: maxBarW),
            Height = SizeSpec.Fit(),
            Padding = compact ? new EdgeInsets(8f, 6f) : new EdgeInsets(12f, 8f),
            Gap = compact ? 6f : 10f,
            AlignCross = Align.Center,
            AlignMain = Align.SpaceBetween,
            Background = theme.SurfaceBg,
            BorderColor = theme.SurfaceBorder,
            BorderWidth = 1f,
            CornerRadii = 10,
        }))
        {
            // Scoreboard: CPU (top/magenta) vs Player (bottom/cyan)
            using (ui.Row(new BoxStyle
            {
                Width = SizeSpec.Fit(),
                Height = SizeSpec.Fit(),
                Gap = compact ? 6f : 10f,
                AlignCross = Align.Center,
            }))
            {
                ui.Label(ui.FormatInt("CPU ", _game.AiScore), compact ? 14f : 16f, Color32.FromHex(0xFB7185), FontFamily.Mono);
                ui.Label(":", compact ? 14f : 16f, theme.TextSecondary, FontFamily.Mono);
                ui.ClearScratch();
                if (_playerName.Length > 0)
                {
                    int maxName = Math.Min(_playerName.Length, 8);
                    ui.AppendScratch(_playerName.AsSpan()[..maxName]);
                    ui.AppendScratch(" ");
                }
                else
                {
                    ui.AppendScratch("YOU ");
                }
                ui.AppendScratch(_game.PlayerScore);
                ui.Label(ui.ScratchSpan, compact ? 14f : 16f, Color32.FromHex(0x22D3EE), FontFamily.Mono);
            }

            // Right compact action buttons
            using (ui.Row(new BoxStyle
            {
                Width = SizeSpec.Fit(),
                Height = SizeSpec.Fit(),
                Gap = 6f,
                AlignCross = Align.Center,
            }))
            {
                string diffLabel = _game.Difficulty switch
                {
                    AiDifficulty.Easy => "Easy",
                    AiDifficulty.Normal => "Norm",
                    _ => "Pro",
                };
                if (ui.Button(diffLabel, width: SizeSpec.Fixed(compact ? 52f : 62f), height: SizeSpec.Fixed(30f), fontSize: 13f, id: "diff-btn"))
                {
                    var next = _game.Difficulty switch
                    {
                        AiDifficulty.Easy => AiDifficulty.Normal,
                        AiDifficulty.Normal => AiDifficulty.Pro,
                        _ => AiDifficulty.Easy,
                    };
                    _game.SetDifficulty(next);
                }

                if (ui.Button(_settingsOpen ? "Play" : "Tune", width: SizeSpec.Fixed(compact ? 54f : 64f), height: SizeSpec.Fixed(30f), primary: _settingsOpen, fontSize: 13f, id: "tune-btn"))
                {
                    _settingsOpen = !_settingsOpen;
                    if (_settingsOpen && _game.State == HockeyState.Playing)
                    {
                        _game.State = HockeyState.Paused;
                    }
                    else if (!_settingsOpen && _game.State == HockeyState.Paused)
                    {
                        _game.State = HockeyState.Playing;
                    }
                    ui.RequestRedraw();
                }

                if (ui.Button("Reset", width: SizeSpec.Fixed(compact ? 54f : 64f), height: SizeSpec.Fixed(30f), fontSize: 13f, id: "reset-btn"))
                {
                    _settingsOpen = false;
                    _game.StartNewMatch();
                    ui.RequestRedraw();
                }
            }
        }
    }

    private void RenderRinkCanvas(ImGuiContext ui)
    {
        float maxW = MathF.Min(540f, ui.Input.ViewportWidth);

        using (var canvas = ui.Canvas("laser-rink", new BoxStyle
        {
            Width = SizeSpec.Grow(max: maxW),
            Height = SizeSpec.Grow(),
            Background = Color32.FromHex(0x04060D),
            BorderColor = Color32.FromHex(0x16223D),
            BorderWidth = 1f,
            CornerRadii = 14,
        }, out var rect))
        {
            _lastRinkScreenRect = rect;
            float availW = rect.Width > 20f ? rect.Width : LaserHockeyGame.RinkW;
            float availH = rect.Height > 20f ? rect.Height : LaserHockeyGame.RinkH;

            float pad = 12f;
            float scale = MathF.Min((availW - pad * 2f) / LaserHockeyGame.RinkW, (availH - pad * 2f) / LaserHockeyGame.RinkH);
            scale = MathF.Max(0.25f, scale);

            float shakeX = 0f;
            float shakeY = 0f;
            if (_game.ShakeTimer > 0f)
            {
                float mag = _game.ShakeIntensity * (_game.ShakeTimer / 0.24f) * scale;
                shakeX = MathF.Sin(_game.PulseTime * 95f) * mag;
                shakeY = MathF.Cos(_game.PulseTime * 110f) * mag;
            }

            float ox = (availW - LaserHockeyGame.RinkW * scale) * 0.5f + shakeX;
            float oy = (availH - LaserHockeyGame.RinkH * scale) * 0.5f + shakeY;
            _lastScale = scale;
            _lastOriginX = (availW - LaserHockeyGame.RinkW * scale) * 0.5f;
            _lastOriginY = (availH - LaserHockeyGame.RinkH * scale) * 0.5f;

            float rw = LaserHockeyGame.RinkW * scale;
            float rh = LaserHockeyGame.RinkH * scale;
            float cx = ox + LaserHockeyGame.CenterX * scale;
            float cy = oy + LaserHockeyGame.CenterY * scale;
            float gl = ox + LaserHockeyGame.GoalLeft * scale;
            float gr = ox + LaserHockeyGame.GoalRight * scale;
            float gw = LaserHockeyGame.GoalWidth * scale;

            // Table surface + subtle outer glow
            canvas.DropShadow(new Rect(ox, oy, rw, rh), Color32.FromHex(0x0EA5E9, 42), 20f, 18);
            canvas.RoundedRect(new Rect(ox, oy, rw, rh), Color32.FromHex(0x070C1B), 18);

            // Subtle cyber grid lines
            var gridCol = Color32.FromHex(0x162544, 100);
            for (int gx = 1; gx < 6; gx++)
            {
                float x = ox + (LaserHockeyGame.RinkW * gx / 6f) * scale;
                canvas.Line(new Vec2(x, oy + 6f * scale), new Vec2(x, oy + rh - 6f * scale), gridCol, 1f);
            }
            for (int gy = 1; gy < 10; gy++)
            {
                float y = oy + (LaserHockeyGame.RinkH * gy / 10f) * scale;
                canvas.Line(new Vec2(ox + 6f * scale, y), new Vec2(ox + rw - 6f * scale, y), gridCol, 1f);
            }

            // Goal pockets (recessed neon slots at top & bottom)
            float pocketH = 10f * scale;
            canvas.RoundedRect(new Rect(gl, oy - pocketH * 0.65f, gw, pocketH), Color32.FromHex(0xF43F5E, 55), 5, Color32.FromHex(0xFB7185, 160), 1.5f);
            canvas.RoundedRect(new Rect(gl, oy + rh - pocketH * 0.35f, gw, pocketH), Color32.FromHex(0x06B6D4, 55), 5, Color32.FromHex(0x22D3EE, 160), 1.5f);

            // Goal crease zones (subtle colored bands & arcs)
            float creaseR = gw * 0.50f;
            canvas.Circle(new Vec2(cx, oy), creaseR, Color32.FromHex(0xF43F5E, 22), Color32.FromHex(0xF43F5E, 110), 2f * scale);
            canvas.Circle(new Vec2(cx, oy + rh), creaseR, Color32.FromHex(0x06B6D4, 22), Color32.FromHex(0x22D3EE, 110), 2f * scale);

            // Center laser line & face-off circle
            canvas.Line(new Vec2(ox + 4f * scale, cy), new Vec2(ox + rw - 4f * scale, cy), Color32.FromHex(0x6366F1, 140), 2.5f * scale);
            canvas.Circle(new Vec2(cx, cy), 58f * scale, Color32.Transparent, Color32.FromHex(0x818CF8, 130), 2.5f * scale);
            canvas.Circle(new Vec2(cx, cy), 8f * scale, Color32.FromHex(0x818CF8, 170));

            // Half-court labels (subtle watermark: CPU TOP / YOU BOTTOM)
            canvas.Text(new Vec2(ox + 14f * scale, oy + 14f * scale), "CPU", Color32.FromHex(0xFB7185, 130), MathF.Max(10f, 12f * scale), FontFamily.Mono);
            canvas.Text(new Vec2(ox + 14f * scale, oy + rh - 28f * scale), "YOU", Color32.FromHex(0x22D3EE, 130), MathF.Max(10f, 12f * scale), FontFamily.Mono);

            // Glowing perimeter laser rails (flash brighter on impact)
            Color32 leftCol = Color32.Lerp(Color32.FromHex(0x38BDF8), Color32.White, Math.Clamp(_game.WallFlashLeft, 0f, 1f));
            Color32 rightCol = Color32.Lerp(Color32.FromHex(0x38BDF8), Color32.White, Math.Clamp(_game.WallFlashRight, 0f, 1f));
            Color32 topCol = Color32.Lerp(Color32.FromHex(0xF43F5E), Color32.White, Math.Clamp(_game.WallFlashTop, 0f, 1f));
            Color32 botCol = Color32.Lerp(Color32.FromHex(0x22D3EE), Color32.White, Math.Clamp(_game.WallFlashBottom, 0f, 1f));

            float railW = MathF.Max(2.5f, 4f * scale);
            float glowW = MathF.Max(6f, 10f * scale);

            // Left rail
            canvas.Line(new Vec2(ox, oy + 12f * scale), new Vec2(ox, oy + rh - 12f * scale), leftCol.WithAlpha(70), glowW);
            canvas.Line(new Vec2(ox, oy + 12f * scale), new Vec2(ox, oy + rh - 12f * scale), leftCol, railW);
            // Right rail
            canvas.Line(new Vec2(ox + rw, oy + 12f * scale), new Vec2(ox + rw, oy + rh - 12f * scale), rightCol.WithAlpha(70), glowW);
            canvas.Line(new Vec2(ox + rw, oy + 12f * scale), new Vec2(ox + rw, oy + rh - 12f * scale), rightCol, railW);

            // Top rails (left & right of AI goal)
            canvas.Line(new Vec2(ox + 10f * scale, oy), new Vec2(gl, oy), topCol.WithAlpha(70), glowW);
            canvas.Line(new Vec2(ox + 10f * scale, oy), new Vec2(gl, oy), topCol, railW);
            canvas.Line(new Vec2(gr, oy), new Vec2(ox + rw - 10f * scale, oy), topCol.WithAlpha(70), glowW);
            canvas.Line(new Vec2(gr, oy), new Vec2(ox + rw - 10f * scale, oy), topCol, railW);

            // Bottom rails (left & right of Player goal)
            canvas.Line(new Vec2(ox + 10f * scale, oy + rh), new Vec2(gl, oy + rh), botCol.WithAlpha(70), glowW);
            canvas.Line(new Vec2(ox + 10f * scale, oy + rh), new Vec2(gl, oy + rh), botCol, railW);
            canvas.Line(new Vec2(gr, oy + rh), new Vec2(ox + rw - 10f * scale, oy + rh), botCol.WithAlpha(70), glowW);
            canvas.Line(new Vec2(gr, oy + rh), new Vec2(ox + rw - 10f * scale, oy + rh), botCol, railW);

            // Goal posts
            float postR = LaserHockeyGame.PostRadius * scale;
            canvas.Circle(new Vec2(gl, oy), postR, Color32.FromHex(0xFDA4AF), Color32.White, 1.5f);
            canvas.Circle(new Vec2(gr, oy), postR, Color32.FromHex(0xFDA4AF), Color32.White, 1.5f);
            canvas.Circle(new Vec2(gl, oy + rh), postR, Color32.FromHex(0x67E8F9), Color32.White, 1.5f);
            canvas.Circle(new Vec2(gr, oy + rh), postR, Color32.FromHex(0x67E8F9), Color32.White, 1.5f);

            // Puck laser trail
            int trailLen = _game.Trail.Length;
            for (int i = 0; i < trailLen; i++)
            {
                int idx = (_game.TrailHead + i) % trailLen;
                ref readonly var tp = ref _game.Trail[idx];
                if (!tp.Active) continue;
                float ageT = (i + 1f) / trailLen;
                Color32 tCol = Color32.Lerp(Color32.FromHex(0x38BDF8), Color32.FromHex(0xFDE047), tp.SpeedNorm);
                byte alpha = (byte)Math.Clamp((int)(ageT * ageT * (90f + tp.SpeedNorm * 110f)), 0, 220);
                float tr = LaserHockeyGame.PuckRadius * (0.35f + ageT * 0.55f) * scale;
                canvas.Circle(new Vec2(ox + tp.X * scale, oy + tp.Y * scale), tr, tCol.WithAlpha(alpha));
            }

            // Puck (when not off-table during goal pause)
            if (_game.State != HockeyState.GoalPause)
            {
                float px = ox + _game.PuckX * scale;
                float py = oy + _game.PuckY * scale;
                float pr = LaserHockeyGame.PuckRadius * scale;
                float puckSpeed = MathF.Sqrt(_game.PuckVx * _game.PuckVx + _game.PuckVy * _game.PuckVy);
                float speedNorm = Math.Clamp(puckSpeed / 1100f, 0f, 1f);
                Color32 puckGlow = Color32.Lerp(Color32.FromHex(0xFACC15), Color32.FromHex(0xFB923C), speedNorm);

                canvas.Circle(new Vec2(px, py), pr * 1.55f, puckGlow.WithAlpha((byte)(48 + speedNorm * 64)));
                canvas.Circle(new Vec2(px, py), pr, Color32.FromHex(0xFEF08A), puckGlow, MathF.Max(2f, 3f * scale));
                canvas.Circle(new Vec2(px, py), pr * 0.48f, Color32.White);
            }

            // PC AI Mallet (Top - Hot Magenta)
            DrawMallet(
                canvas,
                ox + _game.AiX * scale,
                oy + _game.AiY * scale,
                LaserHockeyGame.MalletRadius * scale,
                Color32.FromHex(0xF43F5E),
                Color32.FromHex(0xFDA4AF),
                _game.HitFlashAi,
                showTouchHalo: false);

            // Player Mallet (Bottom - Electric Cyan)
            DrawMallet(
                canvas,
                ox + _game.PlayerX * scale,
                oy + _game.PlayerY * scale,
                LaserHockeyGame.MalletRadius * scale,
                Color32.FromHex(0x06B6D4),
                Color32.FromHex(0x67E8F9),
                _game.HitFlashPlayer,
                showTouchHalo: _pointerControlling);

            // Impact sparks
            for (int i = 0; i < _game.Sparks.Length; i++)
            {
                ref readonly var sp = ref _game.Sparks[i];
                if (!sp.Active) continue;
                float t = Math.Clamp(sp.Life / MathF.Max(0.01f, sp.MaxLife), 0f, 1f);
                byte a = (byte)(t * 255f);
                canvas.Circle(new Vec2(ox + sp.X * scale, oy + sp.Y * scale), sp.Radius * scale * (0.4f + 0.6f * t), sp.Color.WithAlpha(a));
            }

            // Floating Goal Banner during GoalPause
            if (_game.State == HockeyState.GoalPause)
            {
                Color32 bannerCol = _game.LastScorerIsPlayer ? Color32.FromHex(0x22D3EE) : Color32.FromHex(0xFB7185);
                float bw = MathF.Min(230f, rw * 0.72f);
                float bh = 52f;
                float bx = cx - bw * 0.5f;
                float by = cy - bh * 0.5f;
                canvas.DropShadow(new Rect(bx, by, bw, bh), bannerCol.WithAlpha(130), 18f, 12);
                canvas.RoundedRect(new Rect(bx, by, bw, bh), Color32.FromHex(0x0B1124, 235), 12, bannerCol, 2f);
                string msg = _game.LastScorerIsPlayer ? "GOAL! +1 YOU" : "CPU SCORES!";
                float fs = MathF.Max(15f, MathF.Min(20f, bw * 0.095f));
                float textW = msg.Length * fs * 0.60f;
                canvas.Text(new Vec2(cx - textW * 0.5f, cy - fs * 0.68f), msg, bannerCol, fs, FontFamily.Mono);
            }
        }
    }

    private static void DrawMallet(
        CanvasPainter canvas,
        float x,
        float y,
        float radius,
        Color32 baseColor,
        Color32 brightColor,
        float hitFlash,
        bool showTouchHalo)
    {
        Color32 mainCol = Color32.Lerp(baseColor, Color32.White, Math.Clamp(hitFlash * 0.65f, 0f, 1f));
        Color32 ringCol = Color32.Lerp(brightColor, Color32.White, Math.Clamp(hitFlash, 0f, 1f));

        // Outer neon halo (extra visible around fingertip during touch drags)
        if (showTouchHalo)
        {
            canvas.Circle(new Vec2(x, y), radius * 1.65f, mainCol.WithAlpha(36), brightColor.WithAlpha(120), 2f);
        }
        canvas.Circle(new Vec2(x, y), radius * 1.28f, mainCol.WithAlpha((byte)(44 + hitFlash * 70)));

        // Outer bumper body
        canvas.Circle(new Vec2(x, y), radius, Color32.FromHex(0x0B1224), ringCol, MathF.Max(2.5f, radius * 0.14f));
        // Inner neon ring
        canvas.Circle(new Vec2(x, y), radius * 0.72f, mainCol.WithAlpha(90), mainCol, MathF.Max(1.5f, radius * 0.08f));
        // Center striker knob
        canvas.Circle(new Vec2(x, y), radius * 0.36f, ringCol, Color32.White, 1.5f);
    }

    private void RenderOverlays(ImGuiContext ui)
    {
        bool showTitle = _game.State == HockeyState.Title && !_settingsOpen;
        bool showMatchOver = _game.State == HockeyState.MatchOver && !_settingsOpen;
        bool showSettings = _settingsOpen;

        if (!showTitle && !showMatchOver && !showSettings) return;

        float pw = MathF.Min(330f, ui.Input.ViewportWidth - 24f);
        float estH = showSettings ? 320f : 230f;
        float px = (ui.Input.ViewportWidth - pw) * 0.5f;
        float py = MathF.Max(56f, (ui.Input.ViewportHeight - estH) * 0.5f);

        using (ui.Box(new BoxStyle
        {
            Direction = LayoutDirection.Column,
            Position = PositionMode.Absolute,
            OffsetX = px,
            OffsetY = py,
            Width = pw,
            Height = SizeSpec.Fit(),
            Padding = 16,
            Gap = 10,
            AlignCross = Align.Center,
            Background = Color32.FromHex(0x0B1124, 244),
            BorderColor = showMatchOver && !_game.PlayerWon ? Color32.FromHex(0xF43F5E) : Color32.FromHex(0x22D3EE),
            BorderWidth = 1.5f,
            CornerRadii = 12,
            ShadowBlur = 24f,
            ShadowColor = new Color32(0, 0, 0, 190),
            ZLayer = ZLayer.Floating,
        }, blocksPointer: true))
        {
            if (showSettings)
            {
                ui.Label("MATCH SETTINGS", 17f, Color32.FromHex(0x22D3EE), FontFamily.Mono, TextAlign.Center);

                // Player Name TextInput (showcases mobile keyboard input)
                using (ui.Column(new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Fit(), Gap = 4 }))
                {
                    ui.Label("Player Tag (Tap to Type)", 12f, ui.Theme.TextSecondary);
                    ui.TextInput("player-name", _playerName, width: SizeSpec.Grow(), placeholder: "YOU");
                }

                // Touch-friendly sliders
                float skill = _game.AiSkill;
                if (ui.SliderFloat("AI Skill", ref skill, 0.25f, 1.0f))
                {
                    _game.AiSkill = skill;
                    _game.SyncDifficultyFromSkill();
                }

                float speed = _game.PuckSpeedScale;
                if (ui.SliderFloat("Puck Speed", ref speed, 0.70f, 1.40f))
                {
                    _game.PuckSpeedScale = speed;
                }

                using (ui.Row(new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Fit(), Gap = 8, AlignMain = Align.Center }))
                {
                    if (ui.Button("RESUME", width: SizeSpec.Grow(), height: SizeSpec.Fixed(36f), primary: true))
                    {
                        _settingsOpen = false;
                        if (_game.State == HockeyState.Paused) _game.State = HockeyState.Playing;
                        ui.RequestRedraw();
                    }
                    if (ui.Button("RESTART", width: SizeSpec.Grow(), height: SizeSpec.Fixed(36f)))
                    {
                        _settingsOpen = false;
                        _game.StartNewMatch();
                        ui.RequestRedraw();
                    }
                }
            }
            else if (showTitle)
            {
                ui.Label("LASER HOCKEY", 22f, Color32.FromHex(0x22D3EE), FontFamily.Mono, TextAlign.Center);
                ui.Label("Drag your finger on the bottom half to strike. First to 7 goals wins!", 13f, ui.Theme.TextSecondary, align: TextAlign.Center, wordWrap: true, width: SizeSpec.Grow());

                using (ui.Row(new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Fit(), Gap = 6 }))
                {
                    if (ui.Button("Easy", width: SizeSpec.Grow(), primary: _game.Difficulty == AiDifficulty.Easy))
                        _game.SetDifficulty(AiDifficulty.Easy);
                    if (ui.Button("Normal", width: SizeSpec.Grow(), primary: _game.Difficulty == AiDifficulty.Normal))
                        _game.SetDifficulty(AiDifficulty.Normal);
                    if (ui.Button("Pro", width: SizeSpec.Grow(), primary: _game.Difficulty == AiDifficulty.Pro))
                        _game.SetDifficulty(AiDifficulty.Pro);
                }

                if (ui.Button("PLAY MATCH", width: SizeSpec.Grow(), height: SizeSpec.Fixed(40f), primary: true, fontSize: 15f))
                {
                    _game.StartNewMatch();
                    ui.RequestRedraw();
                }
            }
            else if (showMatchOver)
            {
                bool won = _game.PlayerWon;
                ui.Label(won ? "YOU WIN!" : "CPU WINS!", 24f, won ? Color32.FromHex(0x22D3EE) : Color32.FromHex(0xFB7185), FontFamily.Mono, TextAlign.Center);

                ui.ClearScratch();
                ui.AppendScratch("CPU ");
                ui.AppendScratch(_game.AiScore);
                ui.AppendScratch("  -  ");
                ui.AppendScratch(_game.PlayerScore);
                ui.AppendScratch(" YOU");
                ui.Label(ui.ScratchSpan, 16f, Color32.White, FontFamily.Mono, TextAlign.Center);

                if (ui.Button("PLAY AGAIN", width: SizeSpec.Grow(), height: SizeSpec.Fixed(40f), primary: true, fontSize: 15f))
                {
                    _game.StartNewMatch();
                    ui.RequestRedraw();
                }
            }
        }
    }

    private bool HasActiveSparks()
    {
        for (int i = 0; i < _game.Sparks.Length; i++)
        {
            if (_game.Sparks[i].Active) return true;
        }
        return false;
    }
}
