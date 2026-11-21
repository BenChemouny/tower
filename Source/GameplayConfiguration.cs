using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Tower;

internal static class GameplayConfiguration
{
    public static GameplayTuning Current { get; } = Load();
    public static string Fingerprint { get; } =
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(Current)));

    private static GameplayTuning Load()
    {
        const string name = "gameplay.json";
        string path = File.Exists(name) ? name : Path.Combine(AppContext.BaseDirectory, name);
        var settings = JsonSerializer.Deserialize<GameplayTuning>(File.ReadAllText(path),
            new JsonSerializerOptions { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow });
        if (settings == null || settings.ActorWidthPixels is < 3 or > 20 ||
            settings.ActorHeightPixels is < 3 or > 32 || settings.ActorCrouchHeightPixels < 3 ||
            settings.ActorCrouchHeightPixels > settings.ActorHeightPixels ||
            settings.ArrowPickupPaddingPixels is < 0 or > 8 || settings.ArrowDamageInsetPixels is < 0 or > 4 ||
            2 * settings.ArrowDamageInsetPixels >= Math.Min(settings.ActorWidthPixels, settings.ActorCrouchHeightPixels) ||
            settings.ArrowLaunchSpeed is < 60 or > 420 || settings.ArrowLethalSpeed < 15 ||
            settings.ArrowLethalSpeed >= settings.ArrowLaunchSpeed ||
            settings.ArrowLengthPixels is < 1 or > 24 || settings.ArrowThicknessPixels is < 1 or > 12 ||
            settings.ArrowBurstTicks is < 1 or > 60 || settings.ArrowGravity is < 60 or > 900 ||
            settings.ArrowTerminalSpeed is < 60 or > 420 || settings.ShooterGraceTicks is < 1 or > 60 ||
            settings.ArrowSeekingRange is < 1 or > 120 || settings.DeflectedFallDistance is < 1 or > 120 ||
            settings.ArrowInventoryCapacity is < 1 or > 12 || settings.StartingArrows < 0 ||
            settings.StartingArrows > settings.ArrowInventoryCapacity ||
            settings.ArrowSeekTurn is < 0 or > 24 || settings.ArrowTinkRadiusPixels is < 1 or > 8 ||
            settings.ArrowTinkBounceSpeed is < 15 or > 240 || settings.ArrowShieldBounceSpeed is < 15 or > 240 ||
            settings.ArrowBounceHorizontalDragPercent is < 0 or > 100 ||
            settings.ArrowDeflectionGraceTicks is < 1 or > 60 ||
            settings.ArrowDeflectionLethalFallSpeed < 1 || settings.ArrowDeflectionLethalFallSpeed > settings.ArrowTerminalSpeed ||
            settings.ShieldProtectionTicks is < 0 or > 60 ||
            settings.CatchStopTicks is < 1 or > 30 ||
            settings.JumpBufferTicks is < 1 or > 60 || settings.CoyoteTicks is < 1 or > 60 ||
            settings.DodgeCoyoteTicks < settings.CoyoteTicks || settings.DodgeCoyoteTicks > 60 ||
            settings.DodgeTicks is < 2 or > 60 || settings.DodgeHoldTicks is < 0 or > 30 ||
            settings.DodgeCooldownTicks is < 1 or > 120 || settings.HitGraceTicks is < 1 or > 12 ||
            settings.JumpHoldTicks is < 1 or > 60 || settings.WingJumpHoldTicks is < 1 or > 60 ||
            settings.JumpSpeed is < 1 or > 2048 || settings.PadJumpSpeed is < 1 or > 2048 ||
            settings.WingJumpSpeed is < 1 or > 2048 || settings.WallJumpSpeed is < 1 or > 2048 ||
            settings.DodgeSpeed is < 1 or > 2048 || settings.SlideSpeed is < 1 or > 2048 ||
            settings.BoostTicks is < 1 or > 120 || settings.GroundBoostDrag is < 1 or > 256 ||
            settings.AirBoostDrag is < 1 or > 256 || settings.MiracleBoostPercent is < 0 or > 100 ||
            settings.WallForceTicks is < 1 or > 60 || settings.TapBoostPercent is < 100 or > 150 ||
            settings.SlideTapBoostPercent < settings.TapBoostPercent || settings.SlideTapBoostPercent > 160)
            throw new InvalidDataException("Missing or out-of-range value in gameplay.json.");
        return settings;
    }
}
