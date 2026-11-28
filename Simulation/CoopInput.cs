using System;

namespace Tower.Simulation;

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
    SpawnFlyer = 1024,
    SpawnBellEye = 2048
}
