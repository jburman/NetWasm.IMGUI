using System;
using NetWasm.IMGUI.LaserHockey;
using Xunit;

namespace NetWasm.IMGUI.Tests;

public class LaserHockeyTests
{
    [Fact]
    public void PlayerMalletIsClampedToBottomHalfAndAiToTopHalf()
    {
        var game = new LaserHockeyGame();
        game.StartNewMatch();

        // Try dragging player mallet all the way to the top of the rink
        var input = new HockeyInput
        {
            HasPointerTarget = true,
            TargetX = LaserHockeyGame.CenterX,
            TargetY = 20f,
        };

        for (int i = 0; i < 60; i++)
        {
            game.Update(1f / 60f, in input);
        }

        Assert.True(game.PlayerY >= LaserHockeyGame.CenterY + LaserHockeyGame.MalletRadius - 0.1f);
        Assert.True(game.AiY <= LaserHockeyGame.CenterY - LaserHockeyGame.MalletRadius + 0.1f);
    }

    [Fact]
    public void PuckBouncesOffSideRailsAndScoresInTopAndBottomGoals()
    {
        var game = new LaserHockeyGame();
        game.StartNewMatch();

        // Launch puck horizontally into left wall
        game.SetPuckStateForTest(30f, LaserHockeyGame.CenterY, -500f, 0f);
        for (int i = 0; i < 15; i++)
        {
            game.Update(1f / 60f, default);
        }
        Assert.True(game.PuckVx > 0f);
        Assert.True(game.WallFlashLeft > 0f);

        // Shoot puck cleanly into AI's top goal -> Player scores
        game.SetPuckStateForTest(LaserHockeyGame.CenterX, 40f, 0f, -700f);
        for (int i = 0; i < 20; i++)
        {
            game.Update(1f / 60f, default);
        }
        Assert.Equal(1, game.PlayerScore);
        Assert.Equal(HockeyState.GoalPause, game.State);
        Assert.True(game.LastScorerIsPlayer);

        // Wait out goal pause so play resumes
        for (int i = 0; i < 90; i++)
        {
            game.Update(1f / 60f, default);
        }
        Assert.Equal(HockeyState.Playing, game.State);

        // Shoot puck into Player's bottom goal -> AI scores
        game.SetPuckStateForTest(LaserHockeyGame.CenterX, LaserHockeyGame.RinkH - 40f, 0f, 700f);
        for (int i = 0; i < 20; i++)
        {
            game.Update(1f / 60f, default);
        }
        Assert.Equal(1, game.AiScore);
        Assert.False(game.LastScorerIsPlayer);
    }

    [Fact]
    public void PlayerStrikeLaunchesPuckUpwardAndAiMovesToIntercept()
    {
        var game = new LaserHockeyGame();
        game.StartNewMatch();

        // Place puck just above player mallet and swipe upward
        game.SetPuckStateForTest(LaserHockeyGame.CenterX, game.PlayerY - 56f, 0f, 0f);
        var swipeUp = new HockeyInput
        {
            HasPointerTarget = true,
            TargetX = LaserHockeyGame.CenterX,
            TargetY = LaserHockeyGame.CenterY + LaserHockeyGame.MalletRadius,
        };

        float minPuckVy = 0f;
        for (int i = 0; i < 6; i++)
        {
            game.Update(1f / 60f, in swipeUp);
            if (game.PuckVy < minPuckVy) minPuckVy = game.PuckVy;
        }

        Assert.True(minPuckVy < -200f);

        // Offset puck heading into top-right of AI half and verify AI moves right to intercept and return it
        float startAiX = game.AiX;
        float maxAiX = startAiX;
        game.SetPuckStateForTest(LaserHockeyGame.RinkW - 70f, LaserHockeyGame.CenterY - 40f, 0f, -260f);
        for (int i = 0; i < 30; i++)
        {
            game.Update(1f / 60f, default);
            if (game.AiX > maxAiX) maxAiX = game.AiX;
        }

        Assert.True(maxAiX > startAiX + 60f);
        Assert.True(game.PuckVy > 0f);
    }
}
