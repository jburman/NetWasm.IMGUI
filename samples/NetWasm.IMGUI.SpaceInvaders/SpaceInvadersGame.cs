using System;

namespace NetWasm.IMGUI.SpaceInvaders;

public enum GameState : byte
{
    Title = 0,
    Playing = 1,
    Paused = 2,
    WaveClear = 3,
    GameOver = 4,
}

public enum AlienKind : byte
{
    Squid = 0,   // Top row: 30 pts
    Crab = 1,    // Rows 1-2: 20 pts
    Octopus = 2, // Rows 3-4: 10 pts
}

public struct AlienEntity
{
    public float X;
    public float Y;
    public AlienKind Kind;
    public bool Alive;
}

public struct Projectile
{
    public float X;
    public float Y;
    public float Vy;
    public bool IsPlayer;
    public bool Active;
}

public struct Particle
{
    public float X;
    public float Y;
    public float Vx;
    public float Vy;
    public float Life;
    public float MaxLife;
    public float Size;
    public Color32 Color;
    public bool Active;
}

public struct StarPoint
{
    public float X;
    public float Y;
    public float Speed;
    public float Radius;
    public byte Alpha;
}

public struct GameInput
{
    public bool MoveLeft;
    public bool MoveRight;
    public bool Fire;
}

/// <summary>
/// Pure, deterministic, zero-allocation Space Invaders simulation engine.
/// </summary>
public sealed class SpaceInvadersGame
{
    public const float PlayfieldW = 640f;
    public const float PlayfieldH = 480f;
    public const int AlienRows = 5;
    public const int AlienCols = 11;
    public const int TotalAliens = AlienRows * AlienCols;
    public const float AlienW = 28f;
    public const float AlienH = 20f;

    public const int ShieldCount = 4;
    public const int ShieldCols = 12;
    public const int ShieldRows = 8;
    public const float ShieldCellSize = 4f;
    public const float ShieldY = 382f;

    public const float PlayerW = 36f;
    public const float PlayerH = 18f;
    public const float PlayerY = 434f;
    public const float GroundY = 462f;

    public readonly AlienEntity[] Aliens = new AlienEntity[TotalAliens];
    public readonly bool[,] ShieldCells = new bool[ShieldCount, ShieldCols * ShieldRows];
    public readonly float[] ShieldOriginX = new float[ShieldCount];
    public readonly Projectile[] Projectiles = new Projectile[32];
    public readonly Particle[] Particles = new Particle[128];
    public readonly StarPoint[] Stars = new StarPoint[80];

    public GameState State { get; set; } = GameState.Title;
    public int Score { get; private set; }
    public int HighScore { get; private set; }
    public int Wave { get; private set; } = 1;
    public int Lives { get; private set; } = 3;
    public int AliveAliens { get; private set; }
    public int AnimFrame { get; private set; }

    public float PlayerX { get; set; } = (PlayfieldW - PlayerW) * 0.5f;
    public float PlayerInvulnTimer { get; private set; }

    public bool UfoActive { get; private set; }
    public float UfoX { get; private set; }
    public float UfoY => 26f;
    public float UfoDir { get; private set; } = 1f;
    public int LastUfoBonus { get; private set; }
    public float UfoPopupTimer { get; private set; }
    public float UfoPopupX { get; private set; }

    private uint _rng = 0x12345678u;
    private float _marchDir = 1f;
    private float _marchTimer;
    private float _fireCooldown;
    private float _alienFireTimer = 1.1f;
    private float _ufoSpawnTimer = 12f;
    private float _waveClearTimer;

    public SpaceInvadersGame()
    {
        InitStars();
        ResetMatch();
        State = GameState.Title;
    }

    public void StartNewGame()
    {
        ResetMatch();
        State = GameState.Playing;
    }

    public void ResetMatch()
    {
        Score = 0;
        Wave = 1;
        Lives = 3;
        PlayerX = (PlayfieldW - PlayerW) * 0.5f;
        PlayerInvulnTimer = 0f;
        _fireCooldown = 0f;
        UfoActive = false;
        UfoPopupTimer = 0f;
        _ufoSpawnTimer = 12f;
        InitShields();
        SpawnWave(1);
    }

    public void SpawnWave(int wave)
    {
        Wave = wave;
        AliveAliens = TotalAliens;
        AnimFrame = 0;
        _marchDir = 1f;
        _marchTimer = 0.4f;
        _alienFireTimer = MathF.Max(0.45f, 1.2f - (wave - 1) * 0.1f);
        Array.Clear(Projectiles, 0, Projectiles.Length);

        float startX = 68f;
        float startY = 66f + MathF.Min(4, wave - 1) * 14f;
        float spacingX = 44f;
        float spacingY = 34f;

        int idx = 0;
        for (int r = 0; r < AlienRows; r++)
        {
            var kind = r == 0 ? AlienKind.Squid : (r <= 2 ? AlienKind.Crab : AlienKind.Octopus);
            for (int c = 0; c < AlienCols; c++)
            {
                Aliens[idx++] = new AlienEntity
                {
                    X = startX + c * spacingX,
                    Y = startY + r * spacingY,
                    Kind = kind,
                    Alive = true,
                };
            }
        }
    }

    public void InitShields()
    {
        float shieldW = ShieldCols * ShieldCellSize;
        float span = (PlayfieldW - 120f) / (ShieldCount - 1);
        for (int s = 0; s < ShieldCount; s++)
        {
            ShieldOriginX[s] = 60f - shieldW * 0.5f + s * span;
            for (int r = 0; r < ShieldRows; r++)
            {
                for (int c = 0; c < ShieldCols; c++)
                {
                    bool solid = true;
                    // Chamfer top corners
                    if (r == 0 && (c == 0 || c == ShieldCols - 1)) solid = false;
                    // Arch cutout at bottom center
                    if (r >= ShieldRows - 2 && c >= 4 && c <= 7) solid = false;
                    if (r == ShieldRows - 3 && c >= 5 && c <= 6) solid = false;
                    ShieldCells[s, r * ShieldCols + c] = solid;
                }
            }
        }
    }

    public void Update(float dt, GameInput input)
    {
        dt = Math.Clamp(dt, 0f, 0.05f);

        UpdateStars(dt);
        UpdateParticles(dt);

        if (UfoPopupTimer > 0f)
        {
            UfoPopupTimer = MathF.Max(0f, UfoPopupTimer - dt);
        }

        if (State == GameState.WaveClear)
        {
            _waveClearTimer -= dt;
            if (_waveClearTimer <= 0f)
            {
                SpawnWave(Wave + 1);
                State = GameState.Playing;
            }
            return;
        }

        if (State != GameState.Playing) return;

        if (PlayerInvulnTimer > 0f) PlayerInvulnTimer = MathF.Max(0f, PlayerInvulnTimer - dt);
        if (_fireCooldown > 0f) _fireCooldown = MathF.Max(0f, _fireCooldown - dt);

        // Player movement
        const float playerSpeed = 270f;
        if (input.MoveLeft && !input.MoveRight) PlayerX -= playerSpeed * dt;
        if (input.MoveRight && !input.MoveLeft) PlayerX += playerSpeed * dt;
        PlayerX = Math.Clamp(PlayerX, 16f, PlayfieldW - PlayerW - 16f);

        // Player fire (max 2 active player bolts for classic feel)
        if (input.Fire && _fireCooldown <= 0f && CountPlayerProjectiles() < 2)
        {
            SpawnProjectile(PlayerX + PlayerW * 0.5f, PlayerY - 4f, -490f, isPlayer: true);
            _fireCooldown = 0.28f;
        }

        UpdateUfo(dt);
        UpdateAliensMarch(dt);
        UpdateAlienFiring(dt);
        UpdateProjectiles(dt);
    }

    public void StepAlienFormation()
    {
        AnimFrame ^= 1;
        bool hitEdge = false;
        float stepX = 10f * _marchDir;

        for (int i = 0; i < TotalAliens; i++)
        {
            if (!Aliens[i].Alive) continue;
            float nx = Aliens[i].X + stepX;
            if (nx <= 14f || nx + AlienW >= PlayfieldW - 14f)
            {
                hitEdge = true;
                break;
            }
        }

        if (hitEdge)
        {
            _marchDir = -_marchDir;
            for (int i = 0; i < TotalAliens; i++)
            {
                if (!Aliens[i].Alive) continue;
                Aliens[i].Y += 16f;
                if (Aliens[i].Y + AlienH >= ShieldY)
                {
                    Lives = 0;
                    State = GameState.GameOver;
                }
            }
        }
        else
        {
            for (int i = 0; i < TotalAliens; i++)
            {
                if (Aliens[i].Alive)
                {
                    Aliens[i].X += stepX;
                }
            }
        }
    }

    public void SpawnProjectile(float x, float y, float vy, bool isPlayer)
    {
        for (int i = 0; i < Projectiles.Length; i++)
        {
            if (!Projectiles[i].Active)
            {
                Projectiles[i] = new Projectile
                {
                    X = x,
                    Y = y,
                    Vy = vy,
                    IsPlayer = isPlayer,
                    Active = true,
                };
                return;
            }
        }
    }

    private void UpdateAliensMarch(float dt)
    {
        float ratio = AliveAliens / (float)TotalAliens;
        float baseInterval = MathF.Max(0.16f, 0.58f - (Wave - 1) * 0.045f);
        float interval = 0.055f + (baseInterval - 0.055f) * ratio;
        _marchTimer -= dt;
        if (_marchTimer <= 0f)
        {
            _marchTimer = interval;
            StepAlienFormation();
        }
    }

    private void UpdateAlienFiring(float dt)
    {
        _alienFireTimer -= dt;
        if (_alienFireTimer > 0f || AliveAliens <= 0) return;

        float minCd = MathF.Max(0.32f, 1.05f - (Wave - 1) * 0.08f);
        _alienFireTimer = minCd + NextFloat() * 0.55f;

        // Collect bottom-most alive alien per column without heap allocation
        Span<int> bottomInCol = stackalloc int[AlienCols];
        int activeCols = 0;
        for (int c = 0; c < AlienCols; c++)
        {
            int found = -1;
            for (int r = AlienRows - 1; r >= 0; r--)
            {
                int idx = r * AlienCols + c;
                if (Aliens[idx].Alive)
                {
                    found = idx;
                    break;
                }
            }
            if (found >= 0)
            {
                bottomInCol[activeCols++] = found;
            }
        }

        if (activeCols > 0)
        {
            int shooter = bottomInCol[(int)(NextUInt() % (uint)activeCols)];
            ref readonly var a = ref Aliens[shooter];
            SpawnProjectile(a.X + AlienW * 0.5f, a.Y + AlienH + 2f, 215f + (Wave - 1) * 18f, isPlayer: false);
        }
    }

    private void UpdateUfo(float dt)
    {
        if (!UfoActive)
        {
            _ufoSpawnTimer -= dt;
            if (_ufoSpawnTimer <= 0f)
            {
                UfoActive = true;
                UfoDir = (NextUInt() & 1) == 0 ? 1f : -1f;
                UfoX = UfoDir > 0f ? -46f : PlayfieldW + 10f;
                _ufoSpawnTimer = 14f + NextFloat() * 6f;
            }
        }
        else
        {
            UfoX += UfoDir * 125f * dt;
            if ((UfoDir > 0f && UfoX > PlayfieldW + 50f) || (UfoDir < 0f && UfoX < -56f))
            {
                UfoActive = false;
            }
        }
    }

    private void UpdateProjectiles(float dt)
    {
        for (int i = 0; i < Projectiles.Length; i++)
        {
            ref var p = ref Projectiles[i];
            if (!p.Active) continue;

            p.Y += p.Vy * dt;
            if (p.Y < 8f || p.Y > GroundY)
            {
                p.Active = false;
                continue;
            }

            // Shield collision
            if (HitTestShields(p.X, p.Y))
            {
                SpawnBurst(p.X, p.Y, Color32.FromHex(0x4ADE80), 6);
                p.Active = false;
                continue;
            }

            if (p.IsPlayer)
            {
                // Projectile-vs-projectile clash
                bool clashed = false;
                for (int j = 0; j < Projectiles.Length; j++)
                {
                    if (i == j || !Projectiles[j].Active || Projectiles[j].IsPlayer) continue;
                    if (MathF.Abs(Projectiles[j].X - p.X) <= 5f && MathF.Abs(Projectiles[j].Y - p.Y) <= 10f)
                    {
                        Projectiles[j].Active = false;
                        p.Active = false;
                        SpawnBurst(p.X, p.Y, Color32.White, 8);
                        clashed = true;
                        break;
                    }
                }
                if (clashed) continue;

                // UFO hit
                if (UfoActive && p.X >= UfoX && p.X <= UfoX + 42f && p.Y >= UfoY && p.Y <= UfoY + 18f)
                {
                    UfoActive = false;
                    p.Active = false;
                    int[] bonuses = { 50, 100, 150, 300 };
                    int bonus = bonuses[NextUInt() % 4];
                    AddScore(bonus);
                    LastUfoBonus = bonus;
                    UfoPopupX = Math.Clamp(UfoX + 10f, 30f, PlayfieldW - 60f);
                    UfoPopupTimer = 1.2f;
                    SpawnBurst(UfoX + 21f, UfoY + 9f, Color32.Magenta, 20);
                    continue;
                }

                // Alien hit
                for (int aIdx = 0; aIdx < TotalAliens; aIdx++)
                {
                    ref var alien = ref Aliens[aIdx];
                    if (!alien.Alive) continue;
                    if (p.X >= alien.X - 2f && p.X <= alien.X + AlienW + 2f &&
                        p.Y >= alien.Y - 2f && p.Y <= alien.Y + AlienH + 2f)
                    {
                        alien.Alive = false;
                        AliveAliens--;
                        p.Active = false;

                        int pts = alien.Kind switch
                        {
                            AlienKind.Squid => 30,
                            AlienKind.Crab => 20,
                            _ => 10,
                        };
                        AddScore(pts);

                        Color32 burstCol = alien.Kind switch
                        {
                            AlienKind.Squid => Color32.Cyan,
                            AlienKind.Crab => Color32.Green,
                            _ => Color32.Yellow,
                        };
                        SpawnBurst(alien.X + AlienW * 0.5f, alien.Y + AlienH * 0.5f, burstCol, 14);

                        if (AliveAliens <= 0)
                        {
                            State = GameState.WaveClear;
                            _waveClearTimer = 1.6f;
                        }
                        break;
                    }
                }
            }
            else
            {
                // Alien bolt hits player
                if (PlayerInvulnTimer <= 0f &&
                    p.X >= PlayerX && p.X <= PlayerX + PlayerW &&
                    p.Y >= PlayerY && p.Y <= PlayerY + PlayerH)
                {
                    p.Active = false;
                    Lives--;
                    SpawnBurst(PlayerX + PlayerW * 0.5f, PlayerY + PlayerH * 0.5f, Color32.Red, 22);
                    if (Lives <= 0)
                    {
                        Lives = 0;
                        State = GameState.GameOver;
                    }
                    else
                    {
                        PlayerInvulnTimer = 1.8f;
                    }
                }
            }
        }
    }

    private bool HitTestShields(float px, float py)
    {
        float shieldW = ShieldCols * ShieldCellSize;
        float shieldH = ShieldRows * ShieldCellSize;
        if (py < ShieldY || py > ShieldY + shieldH) return false;

        for (int s = 0; s < ShieldCount; s++)
        {
            float sx = ShieldOriginX[s];
            if (px < sx || px >= sx + shieldW) continue;

            int col = Math.Clamp((int)((px - sx) / ShieldCellSize), 0, ShieldCols - 1);
            int row = Math.Clamp((int)((py - ShieldY) / ShieldCellSize), 0, ShieldRows - 1);
            if (!ShieldCells[s, row * ShieldCols + col]) continue;

            // Erode hit cell + small crater around it
            for (int dr = -1; dr <= 1; dr++)
            {
                for (int dc = -1; dc <= 1; dc++)
                {
                    int nr = row + dr;
                    int nc = col + dc;
                    if (nr >= 0 && nr < ShieldRows && nc >= 0 && nc < ShieldCols)
                    {
                        if (dr == 0 && dc == 0 || (Math.Abs(dr) + Math.Abs(dc) == 1 && (NextUInt() & 1) == 0))
                        {
                            ShieldCells[s, nr * ShieldCols + nc] = false;
                        }
                    }
                }
            }
            return true;
        }
        return false;
    }

    private void AddScore(int pts)
    {
        Score += pts;
        if (Score > HighScore) HighScore = Score;
    }

    private int CountPlayerProjectiles()
    {
        int n = 0;
        for (int i = 0; i < Projectiles.Length; i++)
        {
            if (Projectiles[i].Active && Projectiles[i].IsPlayer) n++;
        }
        return n;
    }

    private void SpawnBurst(float x, float y, Color32 color, int count)
    {
        int spawned = 0;
        for (int i = 0; i < Particles.Length && spawned < count; i++)
        {
            if (Particles[i].Active) continue;
            float angle = NextFloat() * MathF.PI * 2f;
            float speed = 40f + NextFloat() * 140f;
            float life = 0.25f + NextFloat() * 0.35f;
            Particles[i] = new Particle
            {
                X = x,
                Y = y,
                Vx = MathF.Cos(angle) * speed,
                Vy = MathF.Sin(angle) * speed,
                Life = life,
                MaxLife = life,
                Size = 1.8f + NextFloat() * 2.4f,
                Color = color,
                Active = true,
            };
            spawned++;
        }
    }

    private void UpdateParticles(float dt)
    {
        for (int i = 0; i < Particles.Length; i++)
        {
            ref var pt = ref Particles[i];
            if (!pt.Active) continue;
            pt.Life -= dt;
            if (pt.Life <= 0f)
            {
                pt.Active = false;
                continue;
            }
            pt.X += pt.Vx * dt;
            pt.Y += pt.Vy * dt;
        }
    }

    private void InitStars()
    {
        for (int i = 0; i < Stars.Length; i++)
        {
            Stars[i] = new StarPoint
            {
                X = NextFloat() * PlayfieldW,
                Y = NextFloat() * GroundY,
                Speed = 12f + NextFloat() * 34f,
                Radius = 0.8f + NextFloat() * 1.4f,
                Alpha = (byte)(70 + (NextUInt() % 140)),
            };
        }
    }

    private void UpdateStars(float dt)
    {
        for (int i = 0; i < Stars.Length; i++)
        {
            Stars[i].Y += Stars[i].Speed * dt;
            if (Stars[i].Y > GroundY)
            {
                Stars[i].Y = 4f;
                Stars[i].X = NextFloat() * PlayfieldW;
            }
        }
    }

    private uint NextUInt()
    {
        uint x = _rng;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _rng = x;
        return x;
    }

    private float NextFloat() => (NextUInt() & 0xFFFFFFu) / (float)0x1000000u;
}
