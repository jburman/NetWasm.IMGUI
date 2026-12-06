using System;
using NetWasm.IMGUI;

namespace NetWasm.IMGUI.LaserHockey;

public enum HockeyState
{
    Title,
    Playing,
    GoalPause,
    Paused,
    MatchOver,
}

public enum AiDifficulty
{
    Easy,
    Normal,
    Pro,
}

public struct HockeyInput
{
    public bool HasPointerTarget;
    public float TargetX;
    public float TargetY;
    public float KeyMoveX;
    public float KeyMoveY;
}

public struct PuckTrailPoint
{
    public float X;
    public float Y;
    public float SpeedNorm;
    public bool Active;
}

public struct LaserSpark
{
    public float X;
    public float Y;
    public float Vx;
    public float Vy;
    public float Life;
    public float MaxLife;
    public float Radius;
    public Color32 Color;
    public bool Active;
}

/// <summary>
/// Pure-C# vertical Laser Hockey physics, AI opponent, and FX simulation.
/// Player guards the bottom goal; PC AI guards the top goal.
/// </summary>
public sealed class LaserHockeyGame
{
    public const float RinkW = 420f;
    public const float RinkH = 720f;
    public const float CenterX = RinkW * 0.5f;
    public const float CenterY = RinkH * 0.5f;
    public const float GoalWidth = 156f;
    public const float GoalLeft = (RinkW - GoalWidth) * 0.5f;
    public const float GoalRight = (RinkW + GoalWidth) * 0.5f;
    public const float MalletRadius = 30f;
    public const float PuckRadius = 18f;
    public const float PostRadius = 7f;
    public const int WinScore = 7;

    private const float BaseMaxPuckSpeed = 1280f;
    private const float MaxMalletSpeed = 1680f;
    private const float KeyboardMalletSpeed = 520f;
    private const int PhysicsSubSteps = 6;

    public HockeyState State { get; set; } = HockeyState.Title;
    public AiDifficulty Difficulty { get; private set; } = AiDifficulty.Normal;
    public float AiSkill { get; set; } = 0.68f;
    public float PuckSpeedScale { get; set; } = 1.0f;

    public int PlayerScore { get; private set; }
    public int AiScore { get; private set; }
    public bool LastScorerIsPlayer { get; private set; }
    public bool PlayerWon => PlayerScore >= WinScore;

    public float PlayerX { get; private set; } = CenterX;
    public float PlayerY { get; private set; } = RinkH * 0.80f;
    public float PlayerVx { get; private set; }
    public float PlayerVy { get; private set; }

    public float AiX { get; private set; } = CenterX;
    public float AiY { get; private set; } = RinkH * 0.20f;
    public float AiVx { get; private set; }
    public float AiVy { get; private set; }

    public float PuckX { get; private set; } = CenterX;
    public float PuckY { get; private set; } = CenterY;
    public float PuckVx { get; private set; }
    public float PuckVy { get; private set; }

    public float WallFlashLeft { get; private set; }
    public float WallFlashRight { get; private set; }
    public float WallFlashTop { get; private set; }
    public float WallFlashBottom { get; private set; }
    public float GoalPauseTimer { get; private set; }
    public float ShakeTimer { get; private set; }
    public float ShakeIntensity { get; private set; }
    public float HitFlashPlayer { get; private set; }
    public float HitFlashAi { get; private set; }
    public float PulseTime { get; private set; }

    public PuckTrailPoint[] Trail { get; } = new PuckTrailPoint[14];
    public int TrailHead { get; private set; }
    public LaserSpark[] Sparks { get; } = new LaserSpark[72];

    private float _trailSampleTimer;
    private float _aiRetreatTimer;
    private float _aiStuckTimer;
    private uint _rng = 0x51A7C39Du;

    public LaserHockeyGame()
    {
        ResetPositions(serveToPlayer: true);
    }

    public void SetDifficulty(AiDifficulty difficulty)
    {
        Difficulty = difficulty;
        AiSkill = difficulty switch
        {
            AiDifficulty.Easy => 0.38f,
            AiDifficulty.Normal => 0.68f,
            _ => 0.94f,
        };
    }

    public void SyncDifficultyFromSkill()
    {
        if (AiSkill < 0.50f) Difficulty = AiDifficulty.Easy;
        else if (AiSkill < 0.82f) Difficulty = AiDifficulty.Normal;
        else Difficulty = AiDifficulty.Pro;
    }

    public void StartNewMatch()
    {
        PlayerScore = 0;
        AiScore = 0;
        GoalPauseTimer = 0f;
        ShakeTimer = 0f;
        ClearEffects();
        ResetPositions(serveToPlayer: true);
        State = HockeyState.Playing;
    }

    public void ResetPositions(bool serveToPlayer)
    {
        PlayerX = CenterX;
        PlayerY = RinkH * 0.82f;
        PlayerVx = 0f;
        PlayerVy = 0f;

        AiX = CenterX;
        AiY = RinkH * 0.18f;
        AiVx = 0f;
        AiVy = 0f;

        PuckX = CenterX;
        PuckY = serveToPlayer ? CenterY + 46f : CenterY - 46f;
        PuckVx = 0f;
        PuckVy = 0f;

        _aiRetreatTimer = 0f;
        _aiStuckTimer = 0f;
        ClearTrail();
    }

    public void SetPuckStateForTest(float x, float y, float vx, float vy)
    {
        PuckX = x;
        PuckY = y;
        PuckVx = vx;
        PuckVy = vy;
    }

    public void Update(float dt, in HockeyInput input)
    {
        dt = Math.Clamp(dt, 0f, 0.05f);
        PulseTime += dt;

        WallFlashLeft = MathF.Max(0f, WallFlashLeft - dt * 3.2f);
        WallFlashRight = MathF.Max(0f, WallFlashRight - dt * 3.2f);
        WallFlashTop = MathF.Max(0f, WallFlashTop - dt * 3.2f);
        WallFlashBottom = MathF.Max(0f, WallFlashBottom - dt * 3.2f);
        HitFlashPlayer = MathF.Max(0f, HitFlashPlayer - dt * 4.5f);
        HitFlashAi = MathF.Max(0f, HitFlashAi - dt * 4.5f);
        ShakeTimer = MathF.Max(0f, ShakeTimer - dt);

        UpdateSparks(dt);

        if (State == HockeyState.GoalPause)
        {
            GoalPauseTimer -= dt;
            UpdatePlayerMallet(dt, in input);
            if (GoalPauseTimer <= 0f)
            {
                if (PlayerScore >= WinScore || AiScore >= WinScore)
                {
                    State = HockeyState.MatchOver;
                }
                else
                {
                    ResetPositions(serveToPlayer: !LastScorerIsPlayer);
                    State = HockeyState.Playing;
                }
            }
            return;
        }

        if (State != HockeyState.Playing)
        {
            return;
        }

        float subDt = dt / PhysicsSubSteps;
        float maxSpeed = BaseMaxPuckSpeed * Math.Clamp(PuckSpeedScale, 0.65f, 1.5f);
        float drag = MathF.Pow(0.992f, subDt * 60f);

        for (int step = 0; step < PhysicsSubSteps; step++)
        {
            UpdatePlayerMallet(subDt, in input);
            UpdateAiMallet(subDt);

            PuckX += PuckVx * subDt;
            PuckY += PuckVy * subDt;
            PuckVx *= drag;
            PuckVy *= drag;

            // Clamp max puck velocity
            float speedSq = PuckVx * PuckVx + PuckVy * PuckVy;
            if (speedSq > maxSpeed * maxSpeed)
            {
                float inv = maxSpeed / MathF.Sqrt(speedSq);
                PuckVx *= inv;
                PuckVy *= inv;
            }

            ResolveMalletCollision(PlayerX, PlayerY, PlayerVx, PlayerVy, isPlayer: true, maxSpeed);
            ResolveMalletCollision(AiX, AiY, AiVx, AiVy, isPlayer: false, maxSpeed);
            ResolveWallAndGoalCollisions();

            if (State != HockeyState.Playing)
            {
                break;
            }
        }

        // Record laser trail sample
        _trailSampleTimer += dt;
        if (_trailSampleTimer >= 0.012f)
        {
            _trailSampleTimer = 0f;
            float speed = MathF.Sqrt(PuckVx * PuckVx + PuckVy * PuckVy);
            Trail[TrailHead] = new PuckTrailPoint
            {
                X = PuckX,
                Y = PuckY,
                SpeedNorm = Math.Clamp(speed / MathF.Max(1f, maxSpeed), 0f, 1f),
                Active = true,
            };
            TrailHead = (TrailHead + 1) % Trail.Length;
        }
    }

    private void UpdatePlayerMallet(float dt, in HockeyInput input)
    {
        float prevX = PlayerX;
        float prevY = PlayerY;

        float minX = MalletRadius;
        float maxX = RinkW - MalletRadius;
        float minY = CenterY + MalletRadius;
        float maxY = RinkH - MalletRadius;

        if (input.HasPointerTarget)
        {
            float tx = Math.Clamp(input.TargetX, minX, maxX);
            float ty = Math.Clamp(input.TargetY, minY, maxY);

            // Fast, crisp follow with max-speed cap so finger swipes feel instant without tunneling
            float dx = tx - PlayerX;
            float dy = ty - PlayerY;
            float dist = MathF.Sqrt(dx * dx + dy * dy);
            float maxStep = MaxMalletSpeed * dt;
            if (dist > maxStep && dist > 0.0001f)
            {
                float s = maxStep / dist;
                PlayerX += dx * s;
                PlayerY += dy * s;
            }
            else
            {
                PlayerX = tx;
                PlayerY = ty;
            }
        }
        else if (MathF.Abs(input.KeyMoveX) > 0.01f || MathF.Abs(input.KeyMoveY) > 0.01f)
        {
            PlayerX = Math.Clamp(PlayerX + input.KeyMoveX * KeyboardMalletSpeed * dt, minX, maxX);
            PlayerY = Math.Clamp(PlayerY + input.KeyMoveY * KeyboardMalletSpeed * dt, minY, maxY);
        }

        if (dt > 0.00001f)
        {
            float rawVx = (PlayerX - prevX) / dt;
            float rawVy = (PlayerY - prevY) / dt;
            // Light velocity smoothing so discrete pointer frames still deliver clean impact velocity
            PlayerVx = PlayerVx * 0.35f + rawVx * 0.65f;
            PlayerVy = PlayerVy * 0.35f + rawVy * 0.65f;
        }
    }

    private void UpdateAiMallet(float dt)
    {
        float prevX = AiX;
        float prevY = AiY;
        float skill = Math.Clamp(AiSkill, 0.20f, 1.0f);

        float minX = MalletRadius;
        float maxX = RinkW - MalletRadius;
        float minY = MalletRadius;
        float maxY = CenterY - MalletRadius;

        // Detect stalled puck in top half so AI sweeps it cleanly instead of pinning it
        float puckSpeed = MathF.Sqrt(PuckVx * PuckVx + PuckVy * PuckVy);
        if (PuckY < CenterY && puckSpeed < 45f && (PuckX < 54f || PuckX > RinkW - 54f || PuckY < 54f))
        {
            _aiStuckTimer += dt;
            if (_aiStuckTimer > 0.55f)
            {
                _aiRetreatTimer = 0.28f;
                _aiStuckTimer = 0f;
            }
        }
        else
        {
            _aiStuckTimer = MathF.Max(0f, _aiStuckTimer - dt * 2f);
        }

        if (_aiRetreatTimer > 0f)
        {
            _aiRetreatTimer -= dt;
        }

        float targetX;
        float targetY;
        float aiMaxSpeed = (220f + skill * 560f) * Math.Clamp(PuckSpeedScale, 0.75f, 1.35f);

        bool puckInTopHalf = PuckY <= CenterY + PuckRadius * 0.5f;
        bool puckHeadingUp = PuckVy < -35f && PuckY < RinkH * 0.78f;

        if (_aiRetreatTimer > 0f)
        {
            // Step back toward center-top to release a corner-pinned puck
            targetX = CenterX;
            targetY = RinkH * 0.22f;
        }
        else if (puckInTopHalf)
        {
            // Avoid accidentally knocking puck backward into AI's own goal
            if (PuckY < AiY - 6f)
            {
                float evadeDir = PuckX < CenterX ? 1f : -1f;
                targetX = Math.Clamp(PuckX + evadeDir * (MalletRadius + PuckRadius + 16f), minX, maxX);
                targetY = MathF.Max(minY, PuckY - 26f);
            }
            else
            {
                // Aim slightly toward player's open goal corner
                float openCornerX = PlayerX < CenterX ? GoalRight - 24f : GoalLeft + 24f;
                float aimDx = openCornerX - PuckX;
                float aimDy = RinkH - PuckY;
                float aimLen = MathF.Max(1f, MathF.Sqrt(aimDx * aimDx + aimDy * aimDy));
                float aimOffset = (aimDx / aimLen) * (MalletRadius * 0.45f * skill);

                targetX = PuckX - aimOffset;
                targetY = PuckY - 8f;
                // Extra attack burst when striking forward
                aiMaxSpeed *= 1.15f;
            }
        }
        else if (puckHeadingUp)
        {
            // Predict where puck will cross AI defensive intercept line
            float interceptY = RinkH * (0.19f + 0.08f * skill);
            float timeToCross = Math.Clamp((interceptY - PuckY) / MathF.Min(-1f, PuckVy), 0f, 0.9f);
            float predX = ReflectX(PuckX + PuckVx * timeToCross);
            // Imperfection at lower skill levels
            float trackFactor = 0.55f + 0.45f * skill;
            targetX = CenterX + (predX - CenterX) * trackFactor;
            targetY = interceptY;
        }
        else
        {
            // Defensive guard posture tracking puck X gently
            targetX = CenterX + (PuckX - CenterX) * (0.32f + 0.16f * skill);
            targetY = RinkH * 0.155f;
            aiMaxSpeed *= 0.72f;
        }

        targetX = Math.Clamp(targetX, minX, maxX);
        targetY = Math.Clamp(targetY, minY, maxY);

        float dx = targetX - AiX;
        float dy = targetY - AiY;
        float dist = MathF.Sqrt(dx * dx + dy * dy);
        float maxStep = aiMaxSpeed * dt;
        if (dist > maxStep && dist > 0.0001f)
        {
            float s = maxStep / dist;
            AiX += dx * s;
            AiY += dy * s;
        }
        else
        {
            AiX = targetX;
            AiY = targetY;
        }

        if (dt > 0.00001f)
        {
            float rawVx = (AiX - prevX) / dt;
            float rawVy = (AiY - prevY) / dt;
            AiVx = AiVx * 0.35f + rawVx * 0.65f;
            AiVy = AiVy * 0.35f + rawVy * 0.65f;
        }
    }

    private static float ReflectX(float x)
    {
        float min = PuckRadius;
        float max = RinkW - PuckRadius;
        float span = max - min;
        if (span <= 1f) return CenterX;
        float shifted = x - min;
        float period = span * 2f;
        shifted %= period;
        if (shifted < 0f) shifted += period;
        return shifted <= span ? (min + shifted) : (max - (shifted - span));
    }

    private void ResolveMalletCollision(float mx, float my, float mvx, float mvy, bool isPlayer, float maxSpeed)
    {
        float dx = PuckX - mx;
        float dy = PuckY - my;
        float minDist = MalletRadius + PuckRadius;
        float distSq = dx * dx + dy * dy;

        if (distSq >= minDist * minDist) return;

        float dist = MathF.Sqrt(distSq);
        float nx;
        float ny;
        if (dist > 0.0001f)
        {
            nx = dx / dist;
            ny = dy / dist;
        }
        else
        {
            nx = 0f;
            ny = isPlayer ? -1f : 1f;
            dist = 0f;
        }

        // Push puck completely out of overlap
        float overlap = minDist - dist;
        PuckX += nx * (overlap + 0.4f);
        PuckY += ny * (overlap + 0.4f);

        // Elastic impulse with mallet strike velocity
        float rvx = PuckVx - mvx;
        float rvy = PuckVy - mvy;
        float relNormal = rvx * nx + rvy * ny;

        if (relNormal < 0f)
        {
            const float restitution = 0.94f;
            float impulse = -(1f + restitution) * relNormal;
            PuckVx += nx * impulse;
            PuckVy += ny * impulse;

            // Add subtle mallet tangential english + forward strike punch
            float malletSpeed = MathF.Sqrt(mvx * mvx + mvy * mvy);
            if (malletSpeed > 60f)
            {
                PuckVx += mvx * 0.16f;
                PuckVy += mvy * 0.16f;
            }
        }
        else
        {
            // Gently push away if overlapping with near-zero relative velocity
            PuckVx += nx * 160f;
            PuckVy += ny * 160f;
        }

        // Ensure crisp minimum exit speed on firm contact
        float newSpeed = MathF.Sqrt(PuckVx * PuckVx + PuckVy * PuckVy);
        float minBounce = 220f * Math.Clamp(PuckSpeedScale, 0.7f, 1.4f);
        if (newSpeed < minBounce && newSpeed > 0.001f)
        {
            float boost = minBounce / newSpeed;
            PuckVx *= boost;
            PuckVy *= boost;
            newSpeed = minBounce;
        }
        else if (newSpeed > maxSpeed)
        {
            float clamp = maxSpeed / newSpeed;
            PuckVx *= clamp;
            PuckVy *= clamp;
            newSpeed = maxSpeed;
        }

        float contactX = mx + nx * MalletRadius;
        float contactY = my + ny * MalletRadius;
        Color32 sparkCol = isPlayer ? Color32.FromHex(0x22D3EE) : Color32.FromHex(0xFB7185);
        int count = newSpeed > 780f ? 14 : 7;
        SpawnSparks(contactX, contactY, nx, ny, sparkCol, count, 180f + newSpeed * 0.25f);

        if (isPlayer) HitFlashPlayer = 1f;
        else HitFlashAi = 1f;

        if (newSpeed > 820f)
        {
            ShakeTimer = 0.09f;
            ShakeIntensity = 4.5f;
        }
    }

    private void ResolveWallAndGoalCollisions()
    {
        const float wallRestitution = 0.92f;

        // Left / Right side rails
        if (PuckX - PuckRadius < 0f)
        {
            PuckX = PuckRadius;
            if (PuckVx < 0f) PuckVx = -PuckVx * wallRestitution;
            WallFlashLeft = 1f;
            SpawnSparks(2f, PuckY, 1f, 0f, Color32.FromHex(0x38BDF8), 6, 220f);
        }
        else if (PuckX + PuckRadius > RinkW)
        {
            PuckX = RinkW - PuckRadius;
            if (PuckVx > 0f) PuckVx = -PuckVx * wallRestitution;
            WallFlashRight = 1f;
            SpawnSparks(RinkW - 2f, PuckY, -1f, 0f, Color32.FromHex(0x38BDF8), 6, 220f);
        }

        // Goal-post circle bumpers (4 posts)
        ResolvePostCollision(GoalLeft, 0f, Color32.FromHex(0xF43F5E));
        ResolvePostCollision(GoalRight, 0f, Color32.FromHex(0xF43F5E));
        ResolvePostCollision(GoalLeft, RinkH, Color32.FromHex(0x22D3EE));
        ResolvePostCollision(GoalRight, RinkH, Color32.FromHex(0x22D3EE));

        bool insideGoalSpan = PuckX > GoalLeft + PuckRadius * 0.20f && PuckX < GoalRight - PuckRadius * 0.20f;

        // Top wall / AI goal
        if (PuckY - PuckRadius < 0f)
        {
            if (insideGoalSpan)
            {
                if (PuckY < -PuckRadius * 0.45f)
                {
                    TriggerGoal(scoredByPlayer: true);
                    return;
                }
            }
            else
            {
                PuckY = PuckRadius;
                if (PuckVy < 0f) PuckVy = -PuckVy * wallRestitution;
                WallFlashTop = 1f;
                SpawnSparks(PuckX, 2f, 0f, 1f, Color32.FromHex(0xFB7185), 6, 220f);
            }
        }

        // Bottom wall / Player goal
        if (PuckY + PuckRadius > RinkH)
        {
            if (insideGoalSpan)
            {
                if (PuckY > RinkH + PuckRadius * 0.45f)
                {
                    TriggerGoal(scoredByPlayer: false);
                    return;
                }
            }
            else
            {
                PuckY = RinkH - PuckRadius;
                if (PuckVy > 0f) PuckVy = -PuckVy * wallRestitution;
                WallFlashBottom = 1f;
                SpawnSparks(PuckX, RinkH - 2f, 0f, -1f, Color32.FromHex(0x22D3EE), 6, 220f);
            }
        }
    }

    private void ResolvePostCollision(float px, float py, Color32 col)
    {
        float dx = PuckX - px;
        float dy = PuckY - py;
        float minDist = PuckRadius + PostRadius;
        float distSq = dx * dx + dy * dy;
        if (distSq >= minDist * minDist || distSq < 0.0001f) return;

        float dist = MathF.Sqrt(distSq);
        float nx = dx / dist;
        float ny = dy / dist;
        PuckX = px + nx * (minDist + 0.3f);
        PuckY = py + ny * (minDist + 0.3f);

        float vn = PuckVx * nx + PuckVy * ny;
        if (vn < 0f)
        {
            PuckVx -= 1.9f * vn * nx;
            PuckVy -= 1.9f * vn * ny;
            SpawnSparks(px + nx * PostRadius, py + ny * PostRadius, nx, ny, col, 8, 250f);
        }
    }

    private void TriggerGoal(bool scoredByPlayer)
    {
        LastScorerIsPlayer = scoredByPlayer;
        if (scoredByPlayer)
        {
            PlayerScore++;
            WallFlashTop = 1.4f;
            SpawnSparks(Math.Clamp(PuckX, GoalLeft + 12f, GoalRight - 12f), 10f, 0f, 1f, Color32.FromHex(0x22D3EE), 34, 420f);
            SpawnSparks(Math.Clamp(PuckX, GoalLeft + 12f, GoalRight - 12f), 10f, 0f, 1f, Color32.FromHex(0xFDE047), 16, 360f);
        }
        else
        {
            AiScore++;
            WallFlashBottom = 1.4f;
            SpawnSparks(Math.Clamp(PuckX, GoalLeft + 12f, GoalRight - 12f), RinkH - 10f, 0f, -1f, Color32.FromHex(0xF43F5E), 34, 420f);
            SpawnSparks(Math.Clamp(PuckX, GoalLeft + 12f, GoalRight - 12f), RinkH - 10f, 0f, -1f, Color32.FromHex(0xFDE047), 16, 360f);
        }

        ShakeTimer = 0.24f;
        ShakeIntensity = 8f;
        GoalPauseTimer = 1.15f;
        State = HockeyState.GoalPause;
        ClearTrail();
    }

    private void SpawnSparks(float x, float y, float nx, float ny, Color32 color, int count, float speed)
    {
        float baseAngle = MathF.Atan2(ny, nx);
        int spawned = 0;
        for (int i = 0; i < Sparks.Length && spawned < count; i++)
        {
            if (Sparks[i].Active) continue;
            float spread = (NextRand01() - 0.5f) * 2.2f;
            float spd = speed * (0.35f + NextRand01() * 0.85f);
            float ang = baseAngle + spread;
            float life = 0.22f + NextRand01() * 0.34f;
            Sparks[i] = new LaserSpark
            {
                X = x,
                Y = y,
                Vx = MathF.Cos(ang) * spd,
                Vy = MathF.Sin(ang) * spd,
                Life = life,
                MaxLife = life,
                Radius = 1.8f + NextRand01() * 2.8f,
                Color = color,
                Active = true,
            };
            spawned++;
        }
    }

    private void UpdateSparks(float dt)
    {
        float drag = MathF.Pow(0.92f, dt * 60f);
        for (int i = 0; i < Sparks.Length; i++)
        {
            if (!Sparks[i].Active) continue;
            ref var s = ref Sparks[i];
            s.X += s.Vx * dt;
            s.Y += s.Vy * dt;
            s.Vx *= drag;
            s.Vy *= drag;
            s.Life -= dt;
            if (s.Life <= 0f)
            {
                s.Active = false;
            }
        }
    }

    private void ClearEffects()
    {
        ClearTrail();
        for (int i = 0; i < Sparks.Length; i++) Sparks[i].Active = false;
        WallFlashLeft = WallFlashRight = WallFlashTop = WallFlashBottom = 0f;
        HitFlashPlayer = HitFlashAi = 0f;
    }

    private void ClearTrail()
    {
        for (int i = 0; i < Trail.Length; i++) Trail[i].Active = false;
        TrailHead = 0;
    }

    private float NextRand01()
    {
        uint x = _rng;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _rng = x;
        return (x & 0x00FFFFFFu) / 16777216f;
    }
}
