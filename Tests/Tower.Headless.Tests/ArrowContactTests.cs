using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed class ArrowContactTests
{
    private const int Scale = CoopWorld.Scale;
    private static readonly ArenaDefinition arena = new([
        new(ArenaPieceKind.SolidBlock, 0, 180, CoopWorld.Width, 10),
        new(ArenaPieceKind.Player1Spawn, 70, 180, 1, 1),
        new(ArenaPieceKind.Player2Spawn, 250, 180, 1, 1)
    ], wavesEnabled: false);

    [TestCase(50, 0, true, TestName = "ArrowContactInsideShaftReach")]
    [TestCase(52, 0, false, TestName = "ArrowContactOutsideShaftReach")]
    [TestCase(0, 9, true, TestName = "ArrowContactInsideShaftThickness")]
    [TestCase(0, 11, false, TestName = "ArrowContactOutsideShaftThickness")]
    public void PickupAndCatchUseTheResizedArrowBody(int quarterPixelsBeyondRight, int quarterPixelsAboveTop, bool overlaps)
    {
        foreach (bool dodge in new[] { false, true })
        {
            var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena);
            ref var player = ref world.FixtureActors[0];
            int padding = world.Tuning.Arrows.ArrowPickupPaddingPixels * Scale;
            int x = player.X, y = player.Y - world.ArrowOriginHeight(0, player) * Scale;
            if (quarterPixelsBeyondRight > 0)
                x += world.BodyWidth(0) * Scale / 2 + padding + quarterPixelsBeyondRight * Scale / 4;
            if (quarterPixelsAboveTop > 0)
                y = player.Y - world.BodyHeight(0, player) * Scale - padding - quarterPixelsAboveTop * Scale / 4;

            world.FixtureArrows[0] = new CoopWorld.Arrow
            {
                Mode = dodge ? 1 : 2, Owner = CoopWorld.GroundEnemy, X = x, Y = y, Rest = 11,
                Vx = dodge ? world.Tuning.Arrows.ArrowLaunchSpeed * Scale / 60 : 0
            };
            if (dodge)
            {
                player.Dash = world.Tuning.Player.DodgeTicks;
                player.Previous = (int)CoopInput.Dodge;
            }

            world.Step(dodge ? CoopInput.Dodge : 0, 0, seeking: false);
            Assert.That(dodge ? world.Stats.Catches : world.Stats.Pickups, Is.EqualTo(overlaps ? 1 : 0),
                dodge ? "Catch" : "Pickup");
        }
    }
}
