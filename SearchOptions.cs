using System;
using System.Globalization;

internal sealed record SearchOptions(
    Version Version, Rotation Rotation, string Input, int? Radius, int CenterX, int CenterZ,
    int MinY, int MaxY, double MaxAverageDelta, bool MatchBedrockY, bool MatchBedrockDrop)
{
    private const int DefaultHalfWidth = 2000;

    public (int MinX, int EndX, int MinZ, int EndZ) Bounds()
    {
        int width = Radius ?? DefaultHalfWidth;
        int end = Radius.HasValue ? checked(width + 1) : width;
        return (checked(CenterX - width), checked(CenterX + end),
            checked(CenterZ - width), checked(CenterZ + end));
    }

    public static SearchOptions Parse(string[] args)
    {
        Version version = Version.PostB1_5;
        Rotation rotation = Rotation.None_0;
        string input = "offsets.txt";
        int? radius = null;
        int centerX = 0, centerZ = 0;
        int? minY = null, maxY = null;
        double? maxAverageDelta = null;
        bool matchBedrockY = false, matchBedrockDrop = false;

        foreach (string arg in args)
        {
            int separator = arg.IndexOf('=');
            string key = separator < 0 ? arg : arg[..separator];
            string? value = separator < 0 ? null : arg[(separator + 1)..];
            switch (key)
            {
                case "--bedrock" when value is null:
                    version = Version.Bedrock;
                    break;
                case "--post-1.8" when value is null:
                    version = Version.Post1_8;
                    break;
                case "--post-b1.5" when value is null:
                    version = Version.PostB1_5;
                    break;
                case "--rot":
                    if (Enum.TryParse(value, true, out Rotation parsed) && Enum.IsDefined(parsed))
                        rotation = parsed;
                    break;
                case "--input" when !string.IsNullOrWhiteSpace(value):
                    input = value;
                    break;
                case "--radius":
                    radius = ParseInt(key, value);
                    if (radius < 0)
                        throw new ArgumentException("--radius must be at least zero.");
                    break;
                case "--center" when value is not null:
                    string[] center = value.Split(',');
                    if (center.Length != 2)
                        throw new ArgumentException("--center takes X,Z, for example --center=-100,200.");
                    centerX = ParseInt(key, center[0]);
                    centerZ = ParseInt(key, center[1]);
                    break;
                case "--y-min":
                    minY = ParseInt(key, value);
                    break;
                case "--y-max":
                    maxY = ParseInt(key, value);
                    break;
                case "--exact" when value is null:
                    maxAverageDelta = 0;
                    break;
                case "--max-avg-delta":
                    if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double delta)
                        || !double.IsFinite(delta) || delta < 0)
                        throw new ArgumentException("--max-avg-delta must be a nonnegative finite number.");
                    maxAverageDelta = delta;
                    break;
                case "--bedrock-y" when value is null:
                    matchBedrockY = true;
                    break;
                case "--bedrock-drop" when value is null:
                    matchBedrockDrop = true;
                    break;
                default:
                    throw new ArgumentException($"Unknown or incomplete option '{arg}'. See --help.");
            }
        }

        bool bedrock = version == Version.Bedrock;
        if (!bedrock && (matchBedrockY || matchBedrockDrop))
            throw new ArgumentException("--bedrock-y and --bedrock-drop require --bedrock.");

        int firstY = minY ?? (bedrock ? -64 : 63);
        int lastY = maxY ?? (bedrock ? 319 : 84);
        if (firstY > lastY)
            throw new ArgumentException("--y-min must be less than or equal to --y-max.");

        return new SearchOptions(version, rotation, input, radius, centerX, centerZ, firstY, lastY,
            maxAverageDelta ?? (bedrock ? 0 : 2), matchBedrockY, matchBedrockDrop);
    }

    private static int ParseInt(string option, string? value)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
            return result;
        throw new ArgumentException($"{option} expects a whole number.");
    }
}
