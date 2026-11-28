namespace Tower.Simulation;

public static class IntegerValueNoise
{
    private const int FractionBits = 10;
    public const int Scale = 1 << FractionBits;

    // Returns a Q10 value in [0, Scale]. Wavelength is measured in simulation ticks.
    public static int Sample(ulong tick, uint wavelength, uint entityId, uint seed)
    {
        ulong cell = tick / wavelength;
        int t = (int)(((tick % wavelength) << FractionBits) / wavelength);
        int tSquared = (t * t) >> FractionBits;
        int blend = (tSquared * (3 * Scale - 2 * t)) >> FractionBits;
        int a = GridValue(cell, entityId, seed);
        int b = GridValue(cell + 1, entityId, seed);
        return a + (((b - a) * blend) >> FractionBits);
    }

    private static int GridValue(ulong cell, uint entityId, uint seed)
    {
        unchecked
        {
            uint value = (uint)cell ^ ((uint)(cell >> 32) * 0x9E3779B9u);
            value ^= entityId * 0x85EBCA6Bu;
            value ^= seed * 0xC2B2AE35u;
            value ^= value >> 16;
            value *= 0x7FEB352Du;
            value ^= value >> 15;
            value *= 0x846CA68Bu;
            value ^= value >> 16;
            return (int)(value % (Scale + 1u));
        }
    }
}
