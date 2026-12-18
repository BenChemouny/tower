using System;

namespace Tower.Simulation;

public readonly record struct ShotAssistMode(bool Launch, bool Flight)
{
    public static ShotAssistMode Both => new(true, true);
}

[Flags]
public enum CoopInput : ushort
{
    Left = 1,
    Right = 2,
    Up = 4,
    Down = 8,
    Jump = 16,
    Shoot = 32,
    Dodge = 64,
    ShootAlt = 128,
    DodgeAlt = 256,
    SpawnArcher = 512,
    SpawnFlyingEye = 1024,
    SpawnBellEye = 2048,
    DodgeLeftTrigger = 4096,
    DodgeRightTrigger = 8192,
    DodgeFace = 16384,
    DodgeRightShift = 32768
}
