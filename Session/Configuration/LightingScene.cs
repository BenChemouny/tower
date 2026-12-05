using System;
using System.Globalization;
using System.Text.Json.Serialization;
using Tower.Simulation;

namespace Tower.Session.Configuration;

internal sealed record DirectionalLight(string Color, int TowardX, int TowardY, int Intensity = 100);
internal sealed record LocalLight(string Color, int X, int Y, int Radius, int Width = 1, int Height = 1,
    bool CastsShadows = true, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string Fixture = null, int? PlatformSlot = null, int Intensity = 100,
    [property: JsonIgnore] int? OwnerPiece = null);

internal sealed record LightingScene(string Ambient, DirectionalLight Directional = null, LocalLight[] Lights = null, int AmbientIntensity = 100)
{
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
