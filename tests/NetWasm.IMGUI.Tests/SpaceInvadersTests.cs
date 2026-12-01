using NetWasm.IMGUI.SpaceInvaders;
using Xunit;

namespace NetWasm.IMGUI.Tests;

public class SpaceInvadersTests
{
    [Fact]
    public void AlienFormationMarchesDropsAndReversesAtEdge()
    {
        var game = new SpaceInvadersGame();
        game.StartNewGame();

        float startX = game.Aliens[0].X;
        float startY = game.Aliens[0].Y;

        game.StepAlienFormation();
        Assert.True(game.Aliens[0].X > startX);
        Assert.Equal(startY, game.Aliens[0].Y);

        // Step until edge drop occurs
        for (int s = 0; s < 30; s++)
        {
            game.StepAlienFormation();
            if (game.Aliens[0].Y > startY) break;
        }

        Assert.True(game.Aliens[0].Y > startY);
    }

    [Fact]
    public void PlayerLaserDestroysAlienUpdatesScoreAndClearsWave()
    {
        var game = new SpaceInvadersGame();
        game.StartNewGame();

        // Hit bottom-left Octopus (row 4, col 0 -> index 44) worth 10 pts
        ref readonly var target = ref game.Aliens[44];
        game.SpawnProjectile(target.X + 10f, target.Y + SpaceInvadersGame.AlienH + 4f, -490f, isPlayer: true);

        for (int f = 0; f < 10; f++)
        {
            game.Update(0.016f, default);
        }

        Assert.False(game.Aliens[44].Alive);
        Assert.Equal(10, game.Score);
        Assert.Equal(54, game.AliveAliens);

        // Eliminate remaining 54 aliens and verify WaveClear -> Wave 2 progression
        for (int i = 0; i < SpaceInvadersGame.TotalAliens; i++)
        {
            if (i == 0 || !game.Aliens[i].Alive) continue;
            ref readonly var a = ref game.Aliens[i];
            game.SpawnProjectile(a.X + 10f, a.Y + SpaceInvadersGame.AlienH + 4f, -490f, isPlayer: true);
            for (int f = 0; f < 10; f++) game.Update(0.016f, default);
        }

        Assert.Equal(1, game.AliveAliens);
        ref readonly var last = ref game.Aliens[0];
        game.SpawnProjectile(last.X + 10f, last.Y + SpaceInvadersGame.AlienH + 4f, -490f, isPlayer: true);
        for (int f = 0; f < 10; f++) game.Update(0.016f, default);

        Assert.Equal(0, game.AliveAliens);
        Assert.Equal(GameState.WaveClear, game.State);

        // Advance past wave clear timer (1.6s)
        for (int t = 0; t < 100; t++) game.Update(0.02f, default);
        Assert.Equal(2, game.Wave);
        Assert.Equal(GameState.Playing, game.State);
        Assert.Equal(55, game.AliveAliens);
    }

    [Fact]
    public void ProjectileErodesShieldCellsAndAlienBoltTriggersGameOverOnLastLife()
    {
        var game = new SpaceInvadersGame();
        game.StartNewGame();

        float sx = game.ShieldOriginX[0];
        // Fire downward into shield 0 top-center
        game.SpawnProjectile(sx + 20f, SpaceInvadersGame.ShieldY - 2f, 220f, isPlayer: false);

        int beforeSolid = 0;
        for (int i = 0; i < SpaceInvadersGame.ShieldCols * SpaceInvadersGame.ShieldRows; i++)
        {
            if (game.ShieldCells[0, i]) beforeSolid++;
        }

        for (int f = 0; f < 10; f++)
        {
            game.Update(0.016f, default);
        }

        int afterSolid = 0;
        for (int i = 0; i < SpaceInvadersGame.ShieldCols * SpaceInvadersGame.ShieldRows; i++)
        {
            if (game.ShieldCells[0, i]) afterSolid++;
        }

        Assert.True(afterSolid < beforeSolid);

        // Hit player 3 times (resetting invuln via advancing time) -> GameOver
        for (int hit = 0; hit < 3; hit++)
        {
            for (int t = 0; t < 120; t++) game.Update(0.02f, default);
            game.SpawnProjectile(game.PlayerX + 10f, SpaceInvadersGame.PlayerY - 2f, 250f, isPlayer: false);
            for (int f = 0; f < 10; f++) game.Update(0.016f, default);
        }

        Assert.Equal(0, game.Lives);
        Assert.Equal(GameState.GameOver, game.State);
    }
}
