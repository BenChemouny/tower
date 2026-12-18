using System.Collections.Generic;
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
    private static void CheckChakramColor()
    {
        var arena = new ArenaDefinition([
            new(ArenaPieceKind.Player1Spawn, 100, 180, 1, 1),
            new(ArenaPieceKind.Player2Spawn, 180, 180, 1, 1),
            new(ArenaPieceKind.SolidBlock, 0, 180, 420, 60)
        ], wavesEnabled: false);
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, peltastMask: 1, chakramMask: 2);
        ref var ring = ref world.FixtureChakrams[1];
        ring = new CoopWorld.Chakram
        {
            Mode = CoopWorld.ChakramMode.Flying, Controller = 1, Cleared = 1, Energy = 3,
            X = 114 * CoopWorld.Scale, Y = 171 * CoopWorld.Scale, Vx = -4 * CoopWorld.Scale
        };
        var before = world.InitialSnapshot();
        world.Step(CoopInput.Shoot | CoopInput.Right, 0);
        if (!world.Sounds.HasFlag(WorldSound.PerfectBlock) || ArenaView.ChakramColor(world, 1) != ArenaView.ActorColor(0))
            throw new InvalidOperationException("The active Chakram must show the Perfect Block defender's color.");
        ring.Mode = CoopWorld.ChakramMode.Exhausted;
        if (ArenaView.ChakramColor(world, 1) != ArenaView.ActorColor(1))
            throw new InvalidOperationException("An exhausted Chakram must show its recovery owner's color.");
        world.Load(before);
        if (ArenaView.ChakramColor(world, 1) != ArenaView.ActorColor(1))
            throw new InvalidOperationException("Restoring a pre-block snapshot must restore the thrower's color.");
    }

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

    private static void CheckDashTrails()
    {
        var trail = new ArenaView.DashTrail();
        var look = new PlayerAppearance(3, 0);
        var takeoff = new ArenaView.TrailPose(40, new Point(418, 130), 14, 1, false, Color.White);
        var slide = takeoff with { Tick = 41, Feet = new Point(4, 130) };
        trail.Track(takeoff, look, null);
        trail.Track(slide, look, 41);
        for (int i = 0; i < 40; i++) trail.Track(slide, look, 41);
        if (trail.Origin != takeoff.Feet || !trail.TrySample(40, out var sample) || sample != takeoff ||
            !trail.TrySample(42, out sample) || sample != slide)
            throw new InvalidOperationException("Dash poses must survive wrapping, repeat draws and skipped draws.");
        trail.Track(takeoff, look, null);
        if (trail.Start.HasValue || trail.TrySample(41, out sample) && sample == slide)
            throw new InvalidOperationException("A backwards seek must discard future dash poses.");
        trail.Track(slide, look, 41);
        trail.Track(slide with { Tick = 42 }, look with { Weapon = 1 }, null);
        if (trail.Start.HasValue || trail.TrySample(41, out _))
            throw new InvalidOperationException("Changing equipment must clear the previous trail.");
        trail.Reset();
        if (trail.TrySample(42, out _))
            throw new InvalidOperationException("Resetting effects must clear the pose history.");
    }

    private static void CheckArenaPresentation()
    {
        CheckDashTrails();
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
        var art = new Color[SolidTerrainArt.AtlasWidth * SolidTerrainArt.AtlasHeight];
        // Encode adjacency and material into a synthetic atlas so changes to art colors
        // don't invalidate the tests. Check every normalized mask for aliasing.
        var cells = new HashSet<Rectangle>();
        for (int mask = 0; mask < 256; mask++)
        {
            var cell = SolidTerrainArt.Cell(default, mask, 0);
            if (!cells.Add(cell)) continue;
            foreach (var style in Enum.GetValues<GroundStyle>())
                for (int variant = 0; variant < 4; variant++)
                {
                    var source = SolidTerrainArt.Cell(style, mask, variant);
                    for (int y = 0; y < tile; y++)
                        art.AsSpan((source.Y + 5 + y) * SolidTerrainArt.AtlasWidth + source.X, tile)
                            .Fill(new Color(mask, (int)style, y));
                }
        }
        if (cells.Count != 47) throw new InvalidOperationException("Expected 47 ground shapes.");
        static ArenaPiece Solid(int x, int y, int w, int h) => new(ArenaPieceKind.SolidBlock, x, y, w, h);
        var block = SolidTerrainArt.Bake([Solid(30, 30, 23, 24)], art);
        var joined = SolidTerrainArt.Bake([Solid(30, 30, 10, 24), Solid(40, 30, 13, 10),
            Solid(40, 40, 13, 14), Solid(35, 45, 8, 5)], art);
        if (!block.AsSpan().SequenceEqual(joined) || block[30 * width + 40].B != 0 ||
            block[53 * width + 40].B != 9 || block[30 * width + 53] != Color.Transparent)
            throw new InvalidOperationException("An internal edge appeared in joined or partial ground.");

        var ledge = SolidTerrainArt.Bake([Solid(145, 155, 40, 10)], art);
        for (int i = 0; i < 40; i++)
        {
            int expected = i < 10 ? 2 : i >= 30 ? 8 : 10;
            if (ledge[159 * width + 145 + i].R != expected)
                throw new InvalidOperationException("The off-grid ledge did not get two intact end caps.");
        }

        var wrapped = SolidTerrainArt.Bake([Solid(width - 10, 30, 10, 20),
            Solid(0, 30, 10, 10) with { GroundStyle = GroundStyle.BriarKeep },
            Solid(30, height - 10, 20, 10), Solid(30, 0, 20, 10),
            new ArenaPiece(ArenaPieceKind.BreakableBlock, 0, 40, 10, 10)], art);
        if (wrapped[30 * width + width - 1].R != 6 || wrapped[30 * width] != new Color(8, 2, 0) ||
            wrapped[40].R != 137 || wrapped[40 * width] != Color.Transparent)
            throw new InvalidOperationException("Mixed styles, inside corners or wrap seams failed.");
        CheckGroundLighting();
        Console.WriteLine("Solid terrain passed 47 shapes, mixed materials, partial tiles and both wrap seams.");
    }

    private static void CheckGroundLighting()
    {
        const int w = CoopWorld.Width, h = CoopWorld.Height;
        var colors = new Color[w * h];
        var coverage = new int[colors.Length];
        var walls = new bool[colors.Length];
        var materials = new byte[colors.Length];
        var art = new Color[colors.Length];
        void Block(int x, int y, GroundStyle material)
        {
            int i = y * w + x;
            walls[i] = true;
            materials[i] = (byte)(1 + (int)material);
            art[i] = Color.White;
        }
        for (int y = 0; y < 8; y++)
        {
            Block(0, y, GroundStyle.Moonstone);
            Block(w - 1, y, GroundStyle.BriarKeep);
        }
        var sun = new DirectionalLight("#7597BF", 0, -60, 30);
        GroundLighting.BakeRim(colors, walls, materials, art, sun, new GroundRim(true));
        if (colors[0].A is 0 or > 128 || colors[0].A <= colors[w].A || colors[w].A == 0 ||
            colors[2 * w].A != 0 || colors[1].A != 0 || colors[0] == colors[w - 1])
            throw new InvalidOperationException("Material tint, inner rim width or strength failed.");
        GroundLighting.BakeRim(colors, walls, materials, art, sun with { TowardX = -60, TowardY = 0 }, new GroundRim(true, Width: 1));
        if (colors[4 * w].A != 0 || colors[5 * w - 1].A == 0)
            throw new InvalidOperationException("A wrap seam or change of material created a false rim.");

        var depth = new BackdropShadows(true, Reach: 8, Steps: 4, ContactStrength: 0);
        GroundLighting.BakeShadows(colors, coverage, walls, sun with { TowardY = 60 }, depth);
        int edge = (h - 1) * w;
        if (colors[0].A != 0 || colors[edge].A == 0 || colors[edge].A != colors[edge - w].A ||
            colors[edge].A <= colors[edge - 2 * w].A || colors[edge - 8 * w].A != 0)
            throw new InvalidOperationException("Projected shadow steps, reach or vertical wrap failed.");
        GroundLighting.BakeShadows(colors, coverage, walls, sun, depth with { Strength = 0, ContactStrength = 20 });
        if (colors[1].A == 0 || colors[1].A != colors[w - 2].A || colors[7].A != 0 || colors[0].A != 0)
            throw new InvalidOperationException("Backdrop contact shading crossed the wrong boundary.");
        Console.WriteLine("Ground lighting passed material, rim, projection, contact and wrap checks.");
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
