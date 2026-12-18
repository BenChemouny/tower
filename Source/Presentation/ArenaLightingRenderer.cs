using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Presentation;

internal enum LightingView { Original, LightingOnly, Final }

internal sealed class ArenaLightingRenderer : IDisposable
{
    private const int Width = CoopWorld.Width, Height = CoopWorld.Height;
    private readonly Texture2D overlay, lightMap;
    public GroundLighting Ground { get; }
    private readonly Vector4[] ambientBake = new Vector4[Width * Height];
    private readonly Color[] directionalMap = new Color[Width * Height];
    private readonly bool[] walls = new bool[Width * Height];
    private readonly Color[] tint = new Color[Width * Height], illumination = new Color[Width * Height];
    private ArenaRect[] bakedSolids;
    private LightingScene scene;
    private sealed class Emitter(LocalLight light)
    {
        public readonly LocalLight Definition = light;
        public readonly Color Color = ParseColor(light.Color);
        public Point Center;
        public byte[] Mask;
        public bool Active;
        public ArenaRect[] Blockers = [];
    }
    private Emitter[] emitters;

    public ArenaLightingRenderer(GraphicsDevice device)
    {
        Ground = new GroundLighting(device);
        overlay = new Texture2D(device, Width, Height);
        lightMap = new Texture2D(device, Width, Height);
    }

    private static Color ParseColor(string text)
    {
        int rgb = LightingScene.Rgb(text);
        return new Color(rgb >> 16, (rgb >> 8) & 255, rgb & 255);
    }

    public void Prepare(LightingScene settings, ReadOnlySpan<ArenaRect> solids, CoopWorld world = null, ReadOnlySpan<ArenaRect> previewBlockers = default)
    {
        bool geometryChanged = bakedSolids == null || !solids.SequenceEqual(bakedSolids);
        bool sceneChanged = !ReferenceEquals(scene, settings);
        bool lightsChanged = sceneChanged && !ReferenceEquals(settings.Lights, scene?.Lights);
        bool baseChanged = geometryChanged || settings.Directional != scene?.Directional ||
            settings.Ambient != scene?.Ambient || settings.AmbientIntensity != scene?.AmbientIntensity;
        if (geometryChanged || sceneChanged)
        {
            scene = settings;
            if (geometryChanged) bakedSolids = solids.ToArray();
            if (baseChanged) BakeDirectional();
            if (lightsChanged || emitters == null)
            {
                var lights = scene.Lights ?? [];
                var updated = new Emitter[lights.Length];
                for (int i = 0; i < lights.Length; i++)
                    updated[i] = emitters != null && i < emitters.Length && emitters[i].Definition == lights[i]
                        ? emitters[i] : new Emitter(lights[i]);
                emitters = updated;
            }
        }
        Ground.Prepare(settings, walls);
        Span<ArenaRect> moving = stackalloc ArenaRect[ArenaDefinition.DynamicCapacity];
        int movingCount = 0;
        if (world != null)
            for (int i = 0; i < world.Arena.Dynamic.Length; i++)
                if (world.Tiles[i].Mode != 3)
                    moving[movingCount++] = world.TileRect(i);
        ReadOnlySpan<ArenaRect> blockers = world == null ? previewBlockers : moving[..movingCount];
        Span<ArenaRect> nearby = blockers.Length <= ArenaDefinition.DynamicCapacity
            ? stackalloc ArenaRect[ArenaDefinition.DynamicCapacity] : new ArenaRect[blockers.Length];
        bool changed = baseChanged || lightsChanged;
        foreach (var emitter in emitters)
        {
            var light = emitter.Definition;
            var center = new Point(light.X, light.Y);
            bool active = true;
            if (world != null && light.OwnerPiece is int owner)
                active = FollowOwner(world, owner, ref center);
            else if (world != null && light.PlatformSlot is int slot)
                active = FollowPlatform(world, slot, ref center);
            int count = 0;
            if (light.CastsShadows)
                foreach (var block in blockers)
                    if (InRange(center.X, block.X, block.Width, light.Radius + light.Width / 2, Width) &&
                        InRange(center.Y, block.Y, block.Height, light.Radius + light.Height / 2, Height))
                        nearby[count++] = block;
            if (!geometryChanged && (emitter.Mask != null || !active) && emitter.Center == center && emitter.Active == active &&
                nearby[..count].SequenceEqual(emitter.Blockers)) continue;
            emitter.Blockers = nearby[..count].ToArray();
            emitter.Center = center;
            emitter.Active = active;
            if (active)
            {
                ArenaRect[] occluders = count == 0 ? bakedSolids : [.. bakedSolids, .. emitter.Blockers];
                emitter.Mask = LightCutouts.Bake(light, center, occluders);
            }
            changed = true;
        }
        if (changed) Compose();
    }

    private static bool InRange(int center, int start, int length, int reach, int period)
    {
        for (int offset = -period; offset <= period; offset += period)
            if (center + reach >= start + offset && center - reach < start + length + offset)
                return true;
        return false;
    }

    private void BakeDirectional()
    {
        Array.Clear(walls);
        foreach (var r in bakedSolids)
            for (int y = r.Top; y < r.Bottom; y++)
                Array.Fill(walls, true, y * Width + r.Left, r.Width);
        var ambient = ParseColor(scene.Ambient);
        var key = scene.Directional;
        var color = key == null ? Color.Black : ParseColor(key.Color);
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            int i = y * Width + x;
            float light = key == null ? 0 : DirectionalVisibility(walls, x, y, key.TowardX, key.TowardY) * key.Intensity / 100f;
            var baseTint = Vector4.Lerp(Color.Black.ToVector4(), ambient.ToVector4() * (walls[i] ? .65f : .23f),
                scene.AmbientIntensity / 100f);
            ambientBake[i] = Vector4.Lerp(baseTint, color.ToVector4(), light * (walls[i] ? .37f : .038f));
            directionalMap[i] = Color.Lerp(Color.Lerp(Color.Black, ambient, scene.AmbientIntensity / 100f), color, light);
        }
    }

    private void Compose()
    {
        for (int i = 0; i < tint.Length; i++)
        {
            float sum = 0;
            var rgb = Vector3.Zero;
            foreach (var emitter in emitters)
            {
                if (!emitter.Active) continue;
                float weight = emitter.Mask[i] / 255f * emitter.Definition.Intensity / 100f;
                sum += weight;
                rgb += emitter.Color.ToVector3() * weight;
            }
            var color = sum > 0 ? new Color(rgb / sum) : Color.Black;
            float strength = MathF.Round(Math.Min(1, sum) * 12) / 12;
            tint[i] = new Color(Vector4.Lerp(ambientBake[i], color.ToVector4(), strength * (walls[i] ? .70f : .16f)));
            illumination[i] = Color.Lerp(directionalMap[i], color, strength);
        }
        overlay.SetData(tint);
        lightMap.SetData(illumination);
    }

    internal static float DirectionalVisibility(bool[] walls, int x, int y, int dx, int dy)
    {
        int ax = Math.Abs(dx), ay = Math.Abs(dy), sx = Math.Sign(dx), sy = Math.Sign(dy);
        int error = ax - ay, steps = Math.Max(ax, ay);
        bool inside = walls[y * Width + x];
        int depth = 0;
        for (int n = 0; n < steps; n++)
        {
            int twice = 2 * error;
            if (twice > -ay) { error -= ay; x = (x + sx + Width) % Width; }
            if (twice < ax) { error += ax; y = (y + sy + Height) % Height; }
            if (!walls[y * Width + x])
                inside = false;
            else if (!inside)
            {
                // Short overhangs cast a strong contact shadow. Distant silhouettes
                // fade back into the ambient light in discrete native-pixel bands.
                return Math.Clamp((n - 19) / 5, 0, 8) / 8f * (1f - depth / 10f);
            }
            else if (++depth >= 10)
                return 0;
        }
        return inside ? 0 : 1f - depth / 10f;
    }

    internal static bool FollowPlatform(CoopWorld world, int slot, ref Point center)
    {
        if ((uint)slot >= world.Arena.Dynamic.Length || world.Tiles[slot].Mode == 3) return false;
        var start = world.Arena.Dynamic[slot].StartBounds;
        var now = world.TileRect(slot);
        center.X = (center.X + now.X - start.X + Width) % Width;
        center.Y = (center.Y + now.Y - start.Y + Height) % Height;
        return true;
    }

    private static bool FollowOwner(CoopWorld world, int index, ref Point center)
    {
        var pieces = world.Arena.Pieces;
        if ((uint)index >= pieces.Length) return false;
        var p = pieces[index];
        if (p.MountSlot is int mount) return FollowPlatform(world, mount, ref center);
        if (ArenaDefinition.IsDynamic(p.Kind) || p.Kind is ArenaPieceKind.JumpPad or ArenaPieceKind.Feather or ArenaPieceKind.Barrier)
        {
            bool dynamic = ArenaDefinition.IsDynamic(p.Kind);
            int slot = 0;
            for (int i = 0; i < index; i++)
                if (dynamic ? ArenaDefinition.IsDynamic(pieces[i].Kind) : pieces[i].Kind == p.Kind) slot++;
            if (dynamic) return FollowPlatform(world, slot, ref center);
            return p.Kind switch
            {
                ArenaPieceKind.Barrier => world.HasBarrier(slot),
                ArenaPieceKind.Feather => world.HasFeather(slot),
                _ => world.HasJumpPad(slot)
            };
        }
        if (!ArenaDefinition.IsSpawn(p.Kind)) return true;
        int player = ArenaDefinition.PlayerSpawnSlot(p.Kind);
        for (int i = player < 0 ? CoopWorld.PlayerCapacity : player; i < (player < 0 ? world.Actors.Length : Math.Min(player + 1, world.PlayerCount)); i++)
        {
            var a = world.Actors[i];
            if (a.Respawn != 0 || world.Tick < a.SpawnStart) continue;
            if (player < 0 && (a.SpawnWave != p.Wave + 1 || a.Kind != p.Kind ||
                a.PatrolX != p.Bounds.X * CoopWorld.Scale || a.PatrolY != p.Bounds.Y * CoopWorld.Scale)) continue;
            center.X = (center.X + a.X / CoopWorld.Scale - p.Bounds.X + Width) % Width;
            center.Y = (center.Y + a.Y / CoopWorld.Scale - p.Bounds.Y + Height) % Height;
            return true;
        }
        return false;
    }

    public Color EntityTint(Vector2 position, int heightOffset = 0)
    {
        if (scene.AmbientIntensity == 0 && scene.Directional == null && emitters.Length == 0 &&
            (scene.GroundRim != null || scene.BackdropShadows != null)) return Color.White;
        int x = ((int)MathF.Floor(position.X) % Width + Width) % Width;
        int y = (((int)MathF.Floor(position.Y) - heightOffset) % Height + Height) % Height;
        var light = illumination[y * Width + x].ToVector3();
        // Preserve silhouettes in deep shadow. In bright light the original palette is the ceiling.
        return new Color(Vector3.Min(Vector3.One, new Vector3(.62f) + light * .82f));
    }

    public void Draw(SpriteBatch batch, LightingView view)
    {
        if (view == LightingView.Original) return;
        batch.Draw(view == LightingView.LightingOnly ? lightMap : overlay, Vector2.Zero, Color.White);
        if (view == LightingView.LightingOnly) Ground.DrawShadows(batch);
        Ground.DrawRim(batch);
    }

    public void Dispose()
    {
        Ground.Dispose();
        overlay.Dispose();
        lightMap.Dispose();
    }
}
