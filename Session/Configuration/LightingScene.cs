using System;
using System.Globalization;
using System.Text.Json.Serialization;
using Tower.Simulation;

namespace Tower.Session.Configuration;

internal sealed record DirectionalLight(string Color, int TowardX, int TowardY, int Intensity = 100);
internal sealed record LocalLight(string Color, int X, int Y, int Radius, int Width = 1, int Height = 1,
    bool CastsShadows = true, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string Fixture = null, int? PlatformSlot = null, int Intensity = 100,
    [property: JsonIgnore] int? OwnerPiece = null);

internal sealed record GroundRim(bool Enabled = false, int Strength = 50, int Width = 2);
internal sealed record BackdropShadows(bool Enabled = false, int Strength = 63, int Reach = 16, int Steps = 5,
    int ContactStrength = 20, int ContactRadius = 6);

internal sealed record LightingScene(string Ambient, DirectionalLight Directional = null, LocalLight[] Lights = null, int AmbientIntensity = 100,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GroundRim GroundRim = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BackdropShadows BackdropShadows = null)
{
    // Adding ground effects to an unlit room must preserve the original palette.
    public static readonly LightingScene Unlit = new("#101020", AmbientIntensity: 0);

    internal static int Rgb(string color)
    {
        if (color?.Length == 7 && color[0] == '#' && int.TryParse(color.AsSpan(1),
            NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
            return rgb;
        throw new ArgumentException("Lighting colors must use #RRGGBB.");
    }

    public void Validate(ArenaDefinition arena)
    {
        Rgb(Ambient);
        if (AmbientIntensity is < 0 or > 100) throw new ArgumentException("Ambient intensity must be 0–100%.");
        if (GroundRim is { } rim && (rim.Strength is < 0 or > 100 || rim.Width is < 1 or > 3))
            throw new ArgumentException("Rim strength must be 0–100% and width 1–3 pixels.");
        if (BackdropShadows is { } shadow && (shadow.Strength is < 0 or > 100 || shadow.Reach is < 1 or > 48 ||
            shadow.Steps is < 1 or > 12 || shadow.ContactStrength is < 0 or > 100 || shadow.ContactRadius is < 1 or > 16))
            throw new ArgumentException("Backdrop shadows need 0–100% strengths, 1–48 px reach, 1–12 steps and 1–16 px contact radius.");
        if (Directional is { } sun)
        {
            Rgb(sun.Color);
            if (sun.Intensity is < 0 or > 100 || sun.TowardX is < -420 or > 420 || sun.TowardY is < -240 or > 240 ||
                sun.TowardX == 0 && sun.TowardY == 0)
                throw new ArgumentException("Invalid directional light vector.");
        }
        foreach (var light in Lights ?? Array.Empty<LocalLight>())
        {
            if (light == null || light.Intensity is < 0 or > 100 || light.X is < 0 or >= CoopWorld.Width || light.Y is < 0 or >= CoopWorld.Height ||
                light.Radius is < 1 or > 120 || light.Width is < 1 or > 420 || light.Height is < 1 or > 240 ||
                light.Fixture is not (null or "GateLantern") ||
                light.OwnerPiece is int owner && (owner < 0 || owner >= arena.Pieces.Length || light.PlatformSlot.HasValue) ||
                light.PlatformSlot is int slot && (slot < 0 || slot >= arena.Dynamic.Length))
                throw new ArgumentException("Invalid local light bounds, fixture or platform slot.");
            Rgb(light.Color);
        }
    }
}
