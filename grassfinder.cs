using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

public enum Version
{
    PostB1_5,
    Post1_8,
    Bedrock
}

public enum Rotation
{
    None_0,
    Clockwise_90,
    Rotate_180,
    Clockwise_270,
    All
}

public readonly struct Position
{
    public readonly int X;
    public readonly int Y;
    public readonly int Z;

    public Position(int x, int y, int z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public Position Rotate(Rotation rotation)
    {
        return rotation switch
        {
            Rotation.None_0 => this,
            Rotation.Clockwise_90 => new Position(-Z, Y, X),
            Rotation.Rotate_180 => new Position(-X, Y, -Z),
            Rotation.Clockwise_270 => new Position(Z, Y, -X),
            _ => this
        };
    }

    public static Position operator +(Position a, Position b)
        => new Position(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static Position operator -(Position a, Position b)
        => new Position(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
}

public readonly struct Offset
{
    public readonly sbyte X;
    public readonly sbyte Y;
    public readonly sbyte Z;

    public Offset(sbyte x, sbyte y, sbyte z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public Offset Rotate(Rotation rotation)
    {
        return rotation switch
        {
            Rotation.None_0 => this,
            Rotation.Clockwise_90 => new Offset((sbyte)(15 - Z), Y, (sbyte)X),
            Rotation.Rotate_180 => new Offset((sbyte)(15 - X), Y, (sbyte)(15 - Z)),
            Rotation.Clockwise_270 => new Offset((sbyte)Z, Y, (sbyte)(15 - X)),
            _ => this
        };
    }

    public int Abs() => Math.Abs(X) + Math.Abs(Y) + Math.Abs(Z);

    public static Offset operator -(Offset a, Offset b)
        => new Offset((sbyte)(a.X - b.X), (sbyte)(a.Y - b.Y), (sbyte)(a.Z - b.Z));

    public static bool operator ==(Offset a, Offset b)
        => a.X == b.X && a.Y == b.Y && a.Z == b.Z;

    public static bool operator !=(Offset a, Offset b)
        => !(a == b);

    public override bool Equals(object? obj)
        => obj is Offset other && this == other;

    public override int GetHashCode()
        => HashCode.Combine(X, Y, Z);
}

internal readonly record struct Observation(Position Position, Offset Offset, int? Drop);

internal static class Grassfinder
{
    private const int XMult = 0x2fc20f;
    private const int ZMult = 0x6ebfff5;
    private const long LcgMult = 0x285b825;
    private const long LcgAddend = 11;

    private static readonly Rotation[] Rotations = {
        Rotation.None_0, Rotation.Clockwise_90, Rotation.Rotate_180, Rotation.Clockwise_270
    };

    public static int Main(string[] args)
    {
        if (Array.Exists(args, arg => arg is "--help" or "-h"))
        {
            Console.WriteLine("""
                grassfinder [--bedrock | --post-1.8 | --post-b1.5]
                  --input=PATH          Input file. Defaults to offsets.txt.
                  --radius=N           Search a circle of radius N from --center.
                  --center=X,Z         Horizontal search center. Defaults to 0,0.
                  --y-min=N --y-max=N  Inclusive heights for the legacy Java hash or grass drop.
                  --rot=MODE           None_0, Clockwise_90, Rotate_180, Clockwise_270, All.
                  --exact              Require an exact match. Default in Bedrock mode.
                  --max-avg-delta=N    Require an average error below N. Zero means exact.
                  --bedrock-y          Match the base Y step from the fifth column.
                  --bedrock-drop       Match seventh-column grass drops and search height.
                """);
            return 0;
        }

        try
        {
            SearchOptions settings = SearchOptions.Parse(args);
            List<Observation> rows = LoadObservations(settings.Input);
            if (rows.Count == 0)
                throw new ArgumentException("The input has no offset rows.");
            if (settings.MatchBedrockDrop && !rows.Exists(row => row.Drop.HasValue))
                throw new ArgumentException("--bedrock-drop requires at least one seventh-column grass drop.");

            Console.WriteLine($"Running with version: {settings.Version}");
            Console.WriteLine($"Rotation mode: {settings.Rotation}");
            Console.WriteLine($"Thread count: {Environment.ProcessorCount}");
            if (settings.Version == Version.Bedrock)
            {
                string axes = settings.MatchBedrockY ? "X/Y/Z" : "X/Z";
                string height = settings.MatchBedrockDrop ? $"Y {settings.MinY} through {settings.MaxY}"
                    : "world Y undetermined";
                Console.WriteLine($"Matching Bedrock base steps {axes}, {height}");
            }

            Position origin = rows[0].Position;
            Rotation[] rotations = settings.Rotation == Rotation.All ? Rotations : new[] { settings.Rotation };
            foreach (Rotation rotation in rotations)
            {
                Console.WriteLine();
                SearchRotation(settings, ApplyRotation(rows, origin, rotation), origin, rotation);
            }

            return 0;
        }
        catch (Exception failure) when (failure is ArgumentException or IOException or UnauthorizedAccessException or OverflowException)
        {
            Console.Error.WriteLine(failure.Message);
            return 1;
        }
    }

    private static void SearchRotation(SearchOptions settings, Observation[] rows, Position origin, Rotation rotation)
    {
        var (minX, endX, minZ, endZ) = settings.Bounds();
        bool bedrock = settings.Version == Version.Bedrock;
        bool useBaseY = !bedrock || settings.MatchBedrockY;
        bool exact = settings.MaxAverageDelta == 0;
        double limit = exact ? 1 : settings.MaxAverageDelta * rows.Length;
        object consoleLock = new();
        long matchCount = 0;
        var label = rotation.ToString();
        string padding = new(' ', 14 - label.Length);

        Parallel.For(minX, endX, x =>
        {
            int firstZ = minZ, stopZ = endZ;
            if (settings.Radius is int radius)
            {
                long dx = (long)x - settings.CenterX;
                int span = (int)Math.Sqrt((long)radius * radius - dx * dx);
                firstZ = settings.CenterZ - span;
                stopZ = settings.CenterZ + span + 1;
            }

            for (int z = firstZ; z < stopZ; z++)
            {
                if (settings.Version == Version.PostB1_5)
                {
                    for (long y = settings.MinY; y <= settings.MaxY; y++)
                    {
                        Position candidate = new(x, (int)y, z);
                        int delta = BaseDelta(candidate, rows, settings.Version, useBaseY, limit);
                        if (delta < limit)
                            PrintMatch(candidate, delta, heightKnown: true);
                    }
                    continue;
                }

                Position column = new(x, 0, z);
                int baseDelta = BaseDelta(column, rows, settings.Version, useBaseY, limit);
                if (baseDelta >= limit)
                    continue;

                if (!settings.MatchBedrockDrop)
                {
                    // Keep the numeric Y placeholder in the historical Java 1.8+ output.
                    PrintMatch(column, baseDelta, heightKnown: !bedrock);
                    continue;
                }

                for (long y = settings.MinY; y <= settings.MaxY; y++)
                {
                    Position candidate = new(x, (int)y, z);
                    int delta = baseDelta + DropDelta(candidate, rows, limit - baseDelta);
                    if (delta < limit)
                        PrintMatch(candidate, delta, heightKnown: true);
                }
            }
        });

        if (bedrock)
            Console.WriteLine($"Matches for {rotation}: {matchCount}");

        void PrintMatch(Position candidate, int error, bool heightKnown)
        {
            Position delta = candidate - origin;
            string y = heightKnown ? candidate.Y.ToString() : "?";
            string dy = heightKnown ? delta.Y.ToString() : "?";
            double average = (double)error / rows.Length;
            lock (consoleLock)
            {
                matchCount++;
                Console.WriteLine($"[{label}]{padding} {candidate.X,6} {y,6} {candidate.Z,6}    avg delta: {average:F3}    delta: {delta.X,6} {dy,6} {delta.Z,6}");
            }
        }
    }

    private static Observation[] ApplyRotation(List<Observation> rows, Position origin, Rotation rotation)
    {
        var relative = new Observation[rows.Count];
        for (int i = 0; i < relative.Length; i++)
        {
            Observation row = rows[i];
            relative[i] = new Observation((row.Position - origin).Rotate(rotation), row.Offset.Rotate(rotation), row.Drop);
        }
        return relative;
    }

    private static int BaseDelta(Position candidate, Observation[] rows, Version version, bool useY, double limit)
    {
        int delta = 0;
        foreach (Observation row in rows)
        {
            Position actual = candidate + row.Position;
            Offset sampled = version == Version.Bedrock
                ? BedrockOffsets.Sample(actual.X, actual.Z)
                : JavaOffset(actual, version);
            Offset difference = sampled - row.Offset;
            delta += useY ? difference.Abs() : Math.Abs(difference.X) + Math.Abs(difference.Z);
            if (delta >= limit)
                break;
        }
        return delta;
    }

    private static int DropDelta(Position candidate, Observation[] rows, double limit)
    {
        int delta = 0;
        foreach (Observation row in rows)
        {
            if (row.Drop is not int observed)
                continue;

            Position actual = candidate + row.Position;
            int sampled = BedrockOffsets.GrassDrop(actual, BedrockOffsets.Sample(actual.X, actual.Z));
            delta += Math.Abs(sampled - observed);
            if (delta >= limit)
                break;
        }
        return delta;
    }

    private static Offset JavaOffset(Position position, Version version)
    {
        int y = version == Version.PostB1_5 ? position.Y : 0;
        long seed = unchecked((long)(position.X * XMult) ^ (long)(position.Z * ZMult) ^ (long)y);
        seed = unchecked(seed * seed * LcgMult + seed * LcgAddend);
        return new Offset((sbyte)(seed >> 16 & 15), (sbyte)(seed >> 20 & 15), (sbyte)(seed >> 24 & 15));
    }

    private static List<Observation> LoadObservations(string path)
    {
        var rows = new List<Observation>();
        int lineNumber = 0;
        Span<int> values = stackalloc int[7];
        foreach (string line in File.ReadLines(path))
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line))
                continue;

            string[] fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 6 && fields.Length != 7)
                throw new ArgumentException($"{path}, line {lineNumber}: expected six or seven integers.");

            for (int i = 0; i < fields.Length; i++)
            {
                if (!int.TryParse(fields[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out values[i]))
                    throw new ArgumentException($"{path}, line {lineNumber}: '{fields[i]}' is not a valid integer.");
            }

            if (values[3] is < 0 or > 15 || values[4] is < 0 or > 15 || values[5] is < 0 or > 15
                || fields.Length == 7 && (values[6] is < 0 or > 3))
                throw new ArgumentException($"{path}, line {lineNumber}: offset steps must be 0–15 and the grass drop 0–3.");

            Position position = new(values[0], values[1], values[2]);
            Offset offset = new((sbyte)values[3], (sbyte)values[4], (sbyte)values[5]);
            rows.Add(new Observation(position, offset, fields.Length == 7 ? values[6] : null));
        }
        return rows;
    }
}
