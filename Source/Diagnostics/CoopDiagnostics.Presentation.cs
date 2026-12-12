using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    private static void CheckContactShadows()
    {
        var arena = new ArenaDefinition([
            new(ArenaPieceKind.Player1Spawn, 100, 100, 1, 1), new(ArenaPieceKind.Player2Spawn, 200, 100, 1, 1),
            new(ArenaPieceKind.SolidBlock, 417, 1, 3, 4), new(ArenaPieceKind.SolidBlock, 0, 1, 3, 4),
            new(ArenaPieceKind.SolidBlock, 0, 5, 3, 10), new(ArenaPieceKind.OneWayPlatform, 1, 235, 2, 5),
            new(ArenaPieceKind.Glass, 40, 80, 10, 4), new(ArenaPieceKind.HorizontalPlatform, 40, 70, 10, 3, 20)
        ]);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena);
        int reach = new GameFeelTuning().ContactShadowReachPixels;
        var strip = new ArenaView.ShadowColumn[8];
        ArenaView.FindShadowSurfaces(world, -4, 233, reach, strip);
        ArenaView.ShadowColumn[] expected = [default, new(8, 4), new(8, 4), new(8, 4), new(8, 14),
            new(2, 2), new(2, 2), default];
        if (!strip.SequenceEqual(expected))
            throw new InvalidOperationException("Contact shadow did not respect both seams, receiver depth, or ledge clipping.");
        ArenaView.FindShadowSurfaces(world, CoopWorld.Width - 4, 233 - CoopWorld.Height, reach, strip);
        if (!strip.SequenceEqual(expected))
            throw new InvalidOperationException("Unwrapped draw coordinates changed a contact shadow.");
        ArenaView.FindShadowSurfaces(world, 0, 5, reach, strip);
        if (strip[0] != default)
            throw new InvalidOperationException("A buried tile edge received a contact shadow.");
        ArenaView.FindShadowSurfaces(world, 40, 70 - reach, reach, strip);
        if (strip[0] != default)
            throw new InvalidOperationException("A distant platform still received a contact shadow.");
        ArenaView.FindShadowSurfaces(world, 40, 70 - reach, reach + 1, strip);
        if (strip[0] != new ArenaView.ShadowColumn(reach, 3))
            throw new InvalidOperationException("Increasing shadow reach did not include the newly reachable platform.");
        world.FixtureTiles[0].X = 45 * CoopWorld.Scale;
        ArenaView.FindShadowSurfaces(world, 40, 60, reach, strip);
        if (strip[0].Gap != 20 || strip[5].Gap != 10)
            throw new InvalidOperationException("Contact shadow did not follow the moving platform above glass.");
        world.FixtureTiles[0].Mode = 3;
        ArenaView.FindShadowSurfaces(world, 40, 60, reach, strip);
        if (strip[5].Gap != 20)
            throw new InvalidOperationException("A removed platform still received a contact shadow.");
    }

    private static void CheckArenaLightWrap()
    {
        const int width = CoopWorld.Width, height = CoopWorld.Height;
        var source = new Point(3, 3);
        var light = new LocalLight("#FFFFFF", 3, 3, 88);
        var open = LightCutouts.Bake(light, source, []);
        int ordinary = open[3 * width + 11];
        if (ordinary <= 0 || open[3 * width + width - 5] != ordinary || open[(height - 5) * width + 3] != ordinary)
            throw new InvalidOperationException("An open seam changed point light falloff.");

        ArenaRect[] blockers = [new(0, 3, 1, 1), new(3, 0, 1, 1), new(0, 0, 1, 1)];
        var cut = LightCutouts.Bake(light, source, blockers);
        if (cut[3 * width + width - 5] != 0 || cut[(height - 5) * width + 3] != 0 ||
            cut[(height - 5) * width + width - 5] != 0 || cut[3 * width + 11] != ordinary)
            throw new InvalidOperationException("Projected shadows did not cross an arena seam.");
        var area = LightCutouts.Bake(light with { Width = 7, Height = 3 }, source, []);
        if (area[3 * width + 6] != 255 || area[3 * width + 11] <= ordinary)
            throw new InvalidOperationException("Area falloff must start at the edge of the emitter.");
    }

    private static void CheckPlaygroundTools()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true);
        var tools = new PlaygroundTools();
        if (tools.Predict(world, CoopInput.Right, seeking: false) != null || tools.ApplyDelay(CoopInput.Jump) != CoopInput.Jump)
            throw new InvalidOperationException("Playground tools should be off by default.");

        tools.AdjustDelay(2);
        tools.AdjustForecast(3);
        if (tools.ApplyDelay(CoopInput.Right) != 0 || tools.ApplyDelay(CoopInput.Jump) != 0)
            throw new InvalidOperationException("Playground input arrived before its delay expired.");

        byte[] initial = world.InitialSnapshot();
        var predicted = tools.Predict(world, CoopInput.Left, seeking: false);
        var expected = new CoopWorld(world.Tuning, solo: true);
        expected.Load(initial);
        expected.Step(CoopInput.Right, 0, seeking: false);
        expected.Step(CoopInput.Jump, 0, seeking: false);
        expected.Step(CoopInput.Left, 0, seeking: false);
        if (!predicted.InitialSnapshot().AsSpan().SequenceEqual(expected.InitialSnapshot()) ||
            !world.InitialSnapshot().AsSpan().SequenceEqual(initial))
            throw new InvalidOperationException("Playground forecast did not match delayed controls or changed live state.");

        if (tools.ApplyDelay(CoopInput.Left) != CoopInput.Right || tools.ApplyDelay(0) != CoopInput.Jump)
            throw new InvalidOperationException("Playground forecasting consumed queued controls.");
        tools.ResetInputs();
        if (tools.ApplyDelay(CoopInput.Down) != 0 || tools.ApplyDelay(0) != 0 ||
            tools.ApplyDelay(0) != CoopInput.Down)
            throw new InvalidOperationException("Playground reset retained stale controls.");
    }

    private static void CheckArenaPresentation()
    {
        var layout = ArenaLayout.Fit(1296, 720, ArenaScaling.Integer);
        if (ArenaLayout.Arena(layout, docked: false) != new Rectangle(18, 0, 1260, 720))
            throw new InvalidOperationException("The live arena must use the full three-times pixel scale.");
        foreach (var size in new[] { new Point(1296, 720), new Point(1024, 768), new Point(1680, 900), new Point(640, 360) })
        {
            layout = ArenaLayout.Fit(size.X, size.Y, ArenaScaling.AspectFit);
            var preview = ArenaLayout.Arena(layout, docked: true);
            if (!layout.Contains(preview) || preview.X <= layout.X || preview.Y <= layout.Y ||
                Math.Abs(preview.Width - preview.Height * (CoopWorld.Width / (float)CoopWorld.Height)) > 3)
                throw new InvalidOperationException("The tool preview must fit between the side controls at the arena aspect ratio.");
        }
        Console.WriteLine("Live and tool-docked layouts fit the 420×240 arena at desktop and resized windows.");

        const int tile = CoopWorld.TileSize, width = CoopWorld.Width, height = CoopWorld.Height;
        var swatches = Enumerable.Range(0, tile).Select(row => new Color(25 * row, 0, 0)).ToArray();
        var art = swatches.SelectMany(color => Enumerable.Repeat(color, tile)).ToArray();
        var block = SolidTerrainArt.Bake(new[] { new ArenaRect(30, 30, 23, 24) }, art);
        var joined = SolidTerrainArt.Bake(new[]
        {
            new ArenaRect(30, 30, 10, 24), new ArenaRect(40, 30, 13, 10),
            new ArenaRect(40, 40, 13, 14), new ArenaRect(35, 45, 8, 5)
        }, art);
        if (!block.AsSpan().SequenceEqual(joined) ||
            block[30 * width + 40] != swatches[0] || block[40 * width + 40].R < swatches[4].R ||
            block[53 * width + 40] != swatches[5] || block[30 * width + 53] != Color.Transparent)
            throw new InvalidOperationException("Joined, stacked, or partial solid tiles gained an interior edge.");

        var wrapped = SolidTerrainArt.Bake(new[]
        {
            new ArenaRect(width - 10, 30, 10, 20), new ArenaRect(0, 30, 10, 20),
            new ArenaRect(30, height - 10, 20, 10), new ArenaRect(30, 0, 20, 10)
        }, art);
        if (wrapped[30 * width + width - 1] != swatches[0] || wrapped[30 * width] != swatches[0] ||
            wrapped[40] != swatches[4])
            throw new InvalidOperationException("The solid terrain wrap seam gained a false edge.");
        Console.WriteLine("Solid terrain autotiling passed joined blocks, partial tiles, and both wrap seams.");
    }

    private static void CheckRemoteView()
    {
        var view = new RemoteArcherView();
        var actor = new CoopWorld.Actor { X = (CoopWorld.Width - 1) * CoopWorld.Scale, Y = 239 * CoopWorld.Scale };
        view.Update(actor);
        var corrected = new CoopWorld.Actor { X = CoopWorld.Scale, Y = CoopWorld.Scale };
        actor.X = actor.Y = 2 * CoopWorld.Scale;
        view.Update(actor, (new CoopWorld.Actor { X = (CoopWorld.Width - 1) * CoopWorld.Scale, Y = 239 * CoopWorld.Scale }, corrected));
        if (view.Position.X != 0 || view.Position.Y != 0)
            throw new InvalidOperationException("Remote smoothing did not preserve movement across the wrap seam.");
        actor.X = 5 * CoopWorld.Scale;
        view.Update(actor);
        if (Math.Abs(view.Position.X - 3.6f) > .001f)
            throw new InvalidOperationException("Ordinary movement was smoothed along with the correction.");
        for (int i = 0; i < 30; i++)
            view.Update(actor);
        if (view.Position.X != 5)
            throw new InvalidOperationException("Remote smoothing did not converge after a correction.");
        actor.X = 50 * CoopWorld.Scale;
        view.Update(actor);
        if (view.Position.X != 50)
            throw new InvalidOperationException("Remote view lagged behind ordinary movement.");
        actor.Respawn = 1;
        view.Update(actor);
        actor.Respawn = 0;
        actor.X = 150 * CoopWorld.Scale;
        view.Update(actor);
        if (view.Position.X != 150)
            throw new InvalidOperationException("Remote respawn reused the old display position.");
        Console.WriteLine("Remote smoothing follows wrap seams, converges after corrections, and resets on respawn.");
    }
}
