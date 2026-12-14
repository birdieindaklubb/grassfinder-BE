using System;
using System.Numerics;

internal static class BedrockOffsets
{
    private const ulong GoldenRatio = 0x9E3779B97F4A7C15;
    private const ulong SilverRatio = 0x6A09E667F3BCC909;
    private const uint PositionHashSalt = 0x9E3779B9;
    private const ulong FnvBasis = 0xCBF29CE484222325;
    private const ulong FnvPrime = 0x100000001B3;

    public static Offset Sample(int x, int z)
    {
        unchecked
        {
            long hash = (long)x * 3129871 ^ (long)z * 116129781;
            int seed = (int)((hash * (hash * 42317861 + 11)) >> 16);
            ulong key = (ulong)(long)seed ^ SilverRatio;
            ulong low = MixSeed(key);
            ulong high = MixSeed(key + GoldenRatio);
            if ((low | high) == 0)
            {
                low = GoldenRatio;
                high = SilverRatio;
            }

            sbyte stepX = SampleAxis(low, high);
            Next(ref low, ref high);
            sbyte stepY = SampleAxis(low, high);
            Next(ref low, ref high);
            return new Offset(stepX, stepY, SampleAxis(low, high));
        }
    }

    public static int GrassDrop(Position position, Offset offset)
    {
        // The extra cross-quad drop hashes the floored position after the base translation.
        int x = (int)MathF.Floor(position.X + Axis(offset.X, -0.25f, 0.25f));
        int y = (int)MathF.Floor(position.Y + Axis(offset.Y, -0.2f, 0));
        int z = (int)MathF.Floor(position.Z + Axis(offset.Z, -0.25f, 0.25f));

        unchecked
        {
            ulong xHash = HashCoordinate(x) + PositionHashSalt;
            uint xyHash = (uint)(xHash ^ ((xHash >> 2) + HashCoordinate(y) + PositionHashSalt));
            uint xyzHash = xyHash ^ ((xyHash >> 2) + (uint)HashCoordinate(z) + PositionHashSalt);
            return (int)(xyzHash & 3);
        }
    }

    private static sbyte SampleAxis(ulong low, ulong high)
    {
        // The high four bits index the 16 positions in Bedrock's discrete offset range.
        ulong output = unchecked(BitOperations.RotateLeft(low + high, 17) + low);
        return (sbyte)(output >> 60);
    }

    private static void Next(ref ulong low, ref ulong high)
    {
        ulong mixed = low ^ high;
        low = BitOperations.RotateLeft(low, 49) ^ (mixed << 21) ^ mixed;
        high = BitOperations.RotateLeft(mixed, 28);
    }

    private static ulong MixSeed(ulong value)
    {
        unchecked
        {
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EB;
            return value ^ (value >> 31);
        }
    }

    private static float Axis(int index, float minimum, float maximum)
        => minimum + ((maximum - minimum) / 15f) * index;

    private static ulong HashCoordinate(int coordinate)
    {
        uint bits = unchecked((uint)coordinate);
        ulong hash = FnvBasis;
        for (int shift = 0; shift < 32; shift += 8)
        {
            hash = unchecked((hash ^ (bits >> shift)) * FnvPrime);
        }
        return hash;
    }
}
