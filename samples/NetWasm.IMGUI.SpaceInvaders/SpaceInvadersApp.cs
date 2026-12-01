using System;
using NetWasm.IMGUI.Browser.Interop;
using NetWasm.IMGUI.Context;
using NetWasm.IMGUI.Input;
using NetWasm.IMGUI.Layout;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.SpaceInvaders;

public sealed class SpaceInvadersApp
{
    private static readonly ushort[] SquidFrame0 = { 0x18, 0x3C, 0x7E, 0xDB, 0xFF, 0x24, 0x5A, 0xA5 };
    private static readonly ushort[] SquidFrame1 = { 0x18, 0x3C, 0x7E, 0xDB, 0xFF, 0x5A, 0x81, 0x42 };
    private static readonly ushort[] CrabFrame0  = { 0x208, 0x110, 0x3F8, 0x6EC, 0xFFF, 0xBFE, 0xA0A, 0x1B0 };
    private static readonly ushort[] CrabFrame1  = { 0x208, 0x912, 0xBF9, 0xEEF, 0xFFF, 0x7FC, 0x208, 0x404 };
    private static readonly ushort[] OctoFrame0  = { 0x0F0, 0x7FE, 0xFFF, 0xE67, 0xFFF, 0x198, 0x36C, 0xC03 };
    private static readonly ushort[] OctoFrame1  = { 0x0F0, 0x7FE, 0xFFF, 0xE67, 0xFFF, 0x39C, 0x606, 0x30C };

    private readonly SpaceInvadersGame _game = new();
    private bool _badgeUploaded;

    public void UploadAssets()
    {
        if (_badgeUploaded) return;
        // Procedural 16x16 retro neon badge texture (TextureId = 1) exercising DrawBatch switching
        const int sz = 16;
        byte[] rgba = new byte[sz * sz * 4];
        for (int y = 0; y < sz; y++)
        {
            ushort rowMask = SquidFrame0[y / 2];
            for (int x = 0; x < sz; x++)
            {
                int i = (y * sz + x) * 4;
                int bit = 7 - (x / 2);
                bool on = (rowMask & (1 << bit)) != 0;
                if (on)
                {
                    rgba[i + 0] = 34;
                    rgba[i + 1] = 211;
                    rgba[i + 2] = 238;
                    rgba[i + 3] = 255;
                }
                else
                {
                    rgba[i + 0] = 18;
                    rgba[i + 1] = 24;
                    rgba[i + 2] = 38;
                    rgba[i + 3] = 255;
                }
            }
        }
        ImGuiInterop.UploadImageTexture(1, rgba, sz, sz);
        _badgeUploaded = true;
    }

    public void DisposeAssets()
    {
        if (_badgeUploaded)
        {
            ImGuiInterop.DestroyImageTexture(1);
            _badgeUploaded = false;
        }
    }

    public void RenderFrame(ImGuiContext ui)
    {
        var theme = ImGuiTheme.Dark();
        theme.CanvasBg = Color32.FromHex(0x070910);
        theme.SurfaceBg = Color32.FromHex(0x0E1320);
        theme.SurfaceBorder = Color32.FromHex(0x1E293B);
        ui.Theme = theme;

        HandleInput(ui);

        using (ui.Column(new BoxStyle
        {
            Width = SizeSpec.Grow(),
            Height = SizeSpec.Grow(),
            Padding = 10,
            Gap = 10,
            Background = theme.CanvasBg,
            AlignCross = Align.Center,
        }))
        {
            RenderHud(ui);
            RenderPlayfield(ui);
        }

        RenderOverlays(ui);

        if (_game.State == GameState.Playing || _game.State == GameState.WaveClear)
        {
            ui.RequestRedraw();
        }
    }

    private void HandleInput(ImGuiContext ui)
    {
        if (ui.Input.IsKeyPressed(KeyCode.P) || ui.Input.IsKeyPressed(KeyCode.Escape))
        {
            if (_game.State == GameState.Playing) _game.State = GameState.Paused;
            else if (_game.State == GameState.Paused) _game.State = GameState.Playing;
            ui.RequestRedraw();
        }

        if ((_game.State == GameState.Title || _game.State == GameState.GameOver) &&
            (ui.Input.IsKeyPressed(KeyCode.Enter) || ui.Input.IsKeyPressed(KeyCode.Space)))
        {
            _game.StartNewGame();
            ui.RequestRedraw();
            return;
        }

        var input = new GameInput
        {
            MoveLeft = ui.Input.IsKeyDown(KeyCode.Left) || ui.Input.IsKeyDown(KeyCode.A),
            MoveRight = ui.Input.IsKeyDown(KeyCode.Right) || ui.Input.IsKeyDown(KeyCode.D),
            Fire = ui.Input.IsKeyDown(KeyCode.Space) || ui.Input.IsKeyDown(KeyCode.Up) || ui.Input.IsKeyDown(KeyCode.W),
        };
        _game.Update(ui.DeltaTime, input);
    }

    private void RenderHud(ImGuiContext ui)
    {
        var theme = ui.Theme;
        using (ui.Row(new BoxStyle
        {
            Width = SizeSpec.Grow(max: 760f),
            Height = SizeSpec.Fit(),
            Padding = new EdgeInsets(14, 8),
            Gap = 12,
            AlignCross = Align.Center,
            AlignMain = Align.SpaceBetween,
            Background = theme.SurfaceBg,
            BorderColor = theme.SurfaceBorder,
            BorderWidth = 1f,
            CornerRadii = 8,
        }))
        {
            using (ui.Row(new BoxStyle { Width = SizeSpec.Fit(), Height = SizeSpec.Fit(), Gap = 10, AlignCross = Align.Center }))
            {
                if (_badgeUploaded)
                {
                    ui.Image(1u, 24f, 24f, radii: 4);
                }
                ui.Label("SPACE INVADERS", 15f, Color32.Cyan, FontFamily.Mono);
            }

            using (ui.Row(new BoxStyle { Width = SizeSpec.Fit(), Height = SizeSpec.Fit(), Gap = 18, AlignCross = Align.Center }))
            {
                ui.Label(ui.FormatInt("SCORE ", _game.Score), 14f, Color32.White, FontFamily.Mono);
                ui.Label(ui.FormatInt("HI ", _game.HighScore), 14f, Color32.Yellow, FontFamily.Mono);
                ui.Label(ui.FormatInt("WAVE ", _game.Wave), 14f, Color32.Green, FontFamily.Mono);
                ui.Label(ui.FormatInt("LIVES ", _game.Lives), 14f, _game.Lives > 1 ? Color32.Cyan : Color32.Red, FontFamily.Mono);
            }

            using (ui.Row(new BoxStyle { Width = SizeSpec.Fit(), Height = SizeSpec.Fit(), Gap = 6 }))
            {
                if (_game.State == GameState.Playing || _game.State == GameState.Paused)
                {
                    if (ui.Button(_game.State == GameState.Paused ? "Resume" : "Pause", id: "pause-btn"))
                    {
                        _game.State = _game.State == GameState.Paused ? GameState.Playing : GameState.Paused;
                    }
                }
                if (ui.Button("Restart"))
                {
                    _game.StartNewGame();
                }
            }
        }
    }

    private void RenderPlayfield(ImGuiContext ui)
    {
        var theme = ui.Theme;
        using (var canvas = ui.Canvas("playfield", new BoxStyle
        {
            Width = SizeSpec.Grow(max: 860f),
            Height = SizeSpec.Grow(),
            Background = Color32.FromHex(0x05070D),
            BorderColor = Color32.FromHex(0x1E293B),
            BorderWidth = 1.5f,
            CornerRadii = 10,
        }, out var rect))
        {
            float availW = rect.Width > 20f ? rect.Width : SpaceInvadersGame.PlayfieldW;
            float availH = rect.Height > 20f ? rect.Height : SpaceInvadersGame.PlayfieldH;
            float scale = MathF.Min(availW / SpaceInvadersGame.PlayfieldW, availH / SpaceInvadersGame.PlayfieldH);
            float ox = (availW - SpaceInvadersGame.PlayfieldW * scale) * 0.5f;
            float oy = (availH - SpaceInvadersGame.PlayfieldH * scale) * 0.5f;

            // Stars
            for (int i = 0; i < _game.Stars.Length; i++)
            {
                ref readonly var st = ref _game.Stars[i];
                canvas.Circle(new Vec2(ox + st.X * scale, oy + st.Y * scale), st.Radius * scale, Color32.White.WithAlpha(st.Alpha));
            }

            // Ground line
            canvas.Line(
                new Vec2(ox + 12f * scale, oy + SpaceInvadersGame.GroundY * scale),
                new Vec2(ox + (SpaceInvadersGame.PlayfieldW - 12f) * scale, oy + SpaceInvadersGame.GroundY * scale),
                Color32.FromHex(0x22C55E),
                2f * scale);

            // Shields
            var shieldCol = Color32.FromHex(0x4ADE80);
            float cs = SpaceInvadersGame.ShieldCellSize * scale;
            for (int s = 0; s < SpaceInvadersGame.ShieldCount; s++)
            {
                float sx = _game.ShieldOriginX[s];
                for (int r = 0; r < SpaceInvadersGame.ShieldRows; r++)
                {
                    for (int c = 0; c < SpaceInvadersGame.ShieldCols; c++)
                    {
                        if (!_game.ShieldCells[s, r * SpaceInvadersGame.ShieldCols + c]) continue;
                        canvas.RoundedRect(
                            new Rect(ox + (sx + c * SpaceInvadersGame.ShieldCellSize) * scale, oy + (SpaceInvadersGame.ShieldY + r * SpaceInvadersGame.ShieldCellSize) * scale, cs + 0.3f, cs + 0.3f),
                            shieldCol);
                    }
                }
            }

            // Aliens
            for (int i = 0; i < SpaceInvadersGame.TotalAliens; i++)
            {
                ref readonly var a = ref _game.Aliens[i];
                if (!a.Alive) continue;

                Color32 col = a.Kind switch
                {
                    AlienKind.Squid => Color32.Cyan,
                    AlienKind.Crab => Color32.FromHex(0x4ADE80),
                    _ => Color32.Yellow,
                };
                ushort[] rows = a.Kind switch
                {
                    AlienKind.Squid => _game.AnimFrame == 0 ? SquidFrame0 : SquidFrame1,
                    AlienKind.Crab => _game.AnimFrame == 0 ? CrabFrame0 : CrabFrame1,
                    _ => _game.AnimFrame == 0 ? OctoFrame0 : OctoFrame1,
                };
                int cols = a.Kind == AlienKind.Squid ? 8 : 12;
                DrawPixelSprite(canvas, rows, cols, ox + a.X * scale, oy + a.Y * scale, SpaceInvadersGame.AlienW * scale / cols, SpaceInvadersGame.AlienH * scale / 8f, col);
            }

            // Mystery UFO
            if (_game.UfoActive)
            {
                float ux = ox + _game.UfoX * scale;
                float uy = oy + _game.UfoY * scale;
                canvas.DropShadow(new Rect(ux, uy, 42f * scale, 16f * scale), Color32.Magenta.WithAlpha(140), 10f, 6);
                canvas.RoundedRect(new Rect(ux, uy + 5f * scale, 42f * scale, 11f * scale), Color32.Magenta, 6);
                canvas.RoundedRect(new Rect(ux + 11f * scale, uy, 20f * scale, 9f * scale), Color32.FromHex(0xF5D0FE), 5);
            }

            if (_game.UfoPopupTimer > 0f)
            {
                canvas.Text(new Vec2(ox + _game.UfoPopupX * scale, oy + 24f * scale), ui.FormatInt("+", _game.LastUfoBonus), Color32.Magenta, 14f * scale, FontFamily.Mono);
            }

            // Player cannon
            if (_game.Lives > 0)
            {
                bool blinkOff = _game.PlayerInvulnTimer > 0f && (((int)(_game.PlayerInvulnTimer * 14f)) & 1) == 1;
                if (!blinkOff)
                {
                    float px = ox + _game.PlayerX * scale;
                    float py = oy + SpaceInvadersGame.PlayerY * scale;
                    float pw = SpaceInvadersGame.PlayerW * scale;
                    float ph = SpaceInvadersGame.PlayerH * scale;
                    canvas.DropShadow(new Rect(px, py + 6f * scale, pw, ph - 6f * scale), Color32.Cyan.WithAlpha(100), 8f, 3);
                    canvas.RoundedRect(new Rect(px, py + 6f * scale, pw, ph - 6f * scale), Color32.FromHex(0x38BDF8), 3);
                    canvas.RoundedRect(new Rect(px + pw * 0.38f, py, pw * 0.24f, ph * 0.5f), Color32.FromHex(0xBAE6FD), 2);
                }
            }

            // Projectiles
            for (int i = 0; i < _game.Projectiles.Length; i++)
            {
                ref readonly var p = ref _game.Projectiles[i];
                if (!p.Active) continue;
                Color32 pCol = p.IsPlayer ? Color32.Cyan : Color32.Red;
                canvas.Line(
                    new Vec2(ox + p.X * scale, oy + p.Y * scale),
                    new Vec2(ox + p.X * scale, oy + (p.Y + (p.IsPlayer ? -11f : 10f)) * scale),
                    pCol,
                    2.6f * scale);
            }

            // Explosion particles
            for (int i = 0; i < _game.Particles.Length; i++)
            {
                ref readonly var pt = ref _game.Particles[i];
                if (!pt.Active) continue;
                byte alpha = (byte)Math.Clamp((int)(255f * (pt.Life / pt.MaxLife)), 0, 255);
                canvas.Circle(new Vec2(ox + pt.X * scale, oy + pt.Y * scale), pt.Size * scale, pt.Color.WithAlpha(alpha));
            }
        }
    }

    private void RenderOverlays(ImGuiContext ui)
    {
        if (_game.State == GameState.Playing) return;

        float pw = 340f;
        float ph = 180f;
        float px = (ui.Input.ViewportWidth - pw) * 0.5f;
        float py = (ui.Input.ViewportHeight - ph) * 0.5f;

        using (ui.Box(new BoxStyle
        {
            Direction = LayoutDirection.Column,
            Position = PositionMode.Absolute,
            OffsetX = px,
            OffsetY = py,
            Width = pw,
            Height = SizeSpec.Fit(),
            Padding = 18,
            Gap = 10,
            AlignCross = Align.Center,
            Background = Color32.FromHex(0x0F172A, 235),
            BorderColor = Color32.Cyan,
            BorderWidth = 1.5f,
            CornerRadii = 10,
            ShadowBlur = 24f,
            ShadowColor = new Color32(0, 0, 0, 180),
            ZLayer = Drawing.ZLayer.Floating,
        }, blocksPointer: true))
        {
            if (_game.State == GameState.Title)
            {
                ui.Label("NETWASM SPACE INVADERS", 18f, Color32.Cyan, FontFamily.Mono, TextAlign.Center);
                ui.Label("Move: Left/Right or A/D   Fire: Space/Up   Pause: P", 12f, ui.Theme.TextSecondary, align: TextAlign.Center, wordWrap: true);
                if (ui.Button("START GAME (ENTER)", width: 200, primary: true))
                {
                    _game.StartNewGame();
                    ui.RequestRedraw();
                }
            }
            else if (_game.State == GameState.Paused)
            {
                ui.Label("PAUSED", 20f, Color32.Yellow, FontFamily.Mono, TextAlign.Center);
                using (ui.Row(new BoxStyle { Width = SizeSpec.Fit(), Height = SizeSpec.Fit(), Gap = 10 }))
                {
                    if (ui.Button("RESUME", width: 120, primary: true))
                    {
                        _game.State = GameState.Playing;
                        ui.RequestRedraw();
                    }
                    if (ui.Button("RESTART", width: 120))
                    {
                        _game.StartNewGame();
                        ui.RequestRedraw();
                    }
                }
            }
            else if (_game.State == GameState.WaveClear)
            {
                ui.Label(ui.FormatInt("WAVE ", _game.Wave, " CLEARED!"), 20f, Color32.Green, FontFamily.Mono, TextAlign.Center);
                ui.Label("Preparing next formation...", 13f, ui.Theme.TextSecondary, align: TextAlign.Center);
            }
            else if (_game.State == GameState.GameOver)
            {
                ui.Label("GAME OVER", 22f, Color32.Red, FontFamily.Mono, TextAlign.Center);
                ui.Label(ui.FormatInt("FINAL SCORE: ", _game.Score), 15f, Color32.White, FontFamily.Mono, TextAlign.Center);
                if (ui.Button("PLAY AGAIN (ENTER)", width: 200, primary: true))
                {
                    _game.StartNewGame();
                    ui.RequestRedraw();
                }
            }
        }
    }

    private static void DrawPixelSprite(CanvasPainter canvas, ushort[] rows, int cols, float x, float y, float cellW, float cellH, Color32 color)
    {
        for (int r = 0; r < rows.Length; r++)
        {
            ushort mask = rows[r];
            for (int c = 0; c < cols; c++)
            {
                int bit = cols - 1 - c;
                if ((mask & (1 << bit)) != 0)
                {
                    canvas.RoundedRect(new Rect(x + c * cellW, y + r * cellH, cellW + 0.3f, cellH + 0.3f), color);
                }
            }
        }
    }
}
