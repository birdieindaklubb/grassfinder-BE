# grassfinder (C#) with Bedrock support

Finds Minecraft world coordinates from grass offsets (for example, to locate where a screenshot was taken) by brute-force search.

This fork adds Bedrock Preview offset matching to [Custybeam's C# grassfinder]

(https://github.com/custybeam/grassfinder). Custybeam's version reimplements [humhue/grassfinder](https://github.com/humhue/grassfinder), an optimized Rust fork of [polymetric/grassfinder](https://github.com/polymetric/grassfinder). Rotation search works in all three modes.

Each recorded offset step runs from 0 to 15. The finder compares the steps for the plants in your export against candidate origins using the selected edition's sampler. The first row is the origin and the other rows are relative to it.

## Requirements

- .NET 8 SDK or a newer SDK that can target .NET 8

## Run

Run from the folder containing `grassfinder.csproj`. With no flags, the default is the Java Beta 1.5-era search and the input file is `offsets.txt`.

```
dotnet run -c Release
dotnet run -c Release -- --rot=All
dotnet run -c Release -- --post-1.8
dotnet run -c Release -- --bedrock "--input=path/to/grassmoverbe-export.txt" --radius=50
```

Use `-c Release`: it is much faster than a Debug build. Options go after the `--`.

The Windows publish build runs with the .NET 8 runtime. Pass the options directly when starting `grassfinder.exe`.

## Input

Use one plant per line with six whitespace-separated integers and an optional seventh.

```
x y z offsetX offsetY offsetZ [grassDrop]
```

- `x y z`: observed coordinates of the plant's block
- `offsetX offsetY offsetZ`: observed offset of the plant, each 0–15
- `grassDrop`: extra Bedrock grass model drop, 0–3 pixels. This is the optional seventh field from GrassMoverBE.
- The **first line is the reference plant**. All other plants are taken relative to it.
- Blank lines are skipped. Comments and header lines are not supported.

Use GrassMoverBE exports for Bedrock and polymetric's [mcah-manualgrass](https://github.com/polymetric/mcah-manualgrass) exports for Java.

Example rows

```
100 64 200 3 7 12
101 64 200 9 2 5
100 64 203 14 0 8
```

## Options

| Option | Meaning |
| --- | --- |
| `--post-1.8` | Minecraft 1.8+: use the newer hash that ignores Y. Y is not searched in this mode. Default is the older hash that includes Y. |
| `--post-b1.5` | Select the original Java Beta 1.5-era hash, which includes Y. This is the default. |
| `--bedrock` | Use the Bedrock Preview sampler and match exact X/Z steps by default. |
| `--bedrock-y` | Include the fifth column, the base Y step, in the match. Use it when that step was measured. |
| `--bedrock-drop` | Search candidate heights using measured seventh-column drops. At least one row must have a drop. |
| `--input=PATH` | Read a particular export. Defaults to `offsets.txt`. |
| `--radius=N` | Search origins within an inclusive, circular radius of N blocks. The default search without this flag is a square with X and Z in `[-2000, 2000)`. |
| `--center=X,Z` | Center the search on X,Z. Defaults to `0,0`. |
| `--y-min=N`, `--y-max=N` | Set inclusive heights. The Java Beta mode defaults to 63–84. Bedrock drop matching defaults to −64–319. |
| `--exact` | Report only exact matches. |
| `--max-avg-delta=N` | Report average errors strictly below N. Zero means exact. Java defaults to 2.0 and Bedrock defaults to exact. |
| `--rot=<mode>` | Rotate the recorded pattern before searching: `None_0` (default), `Clockwise_90`, `Rotate_180`, `Clockwise_270`, or `All` to try all four. Case-insensitive. |

An unrecognized `--rot=` value is silently ignored and `None_0` is used, so check the "Rotation mode" line printed at startup.

Rotation is around the first plant, clockwise as seen from above (north up, east right). Use `--rot=All` if you are not sure how your screenshot is oriented.

### Bedrock height matching

The base Bedrock sampler depends on X/Z, even when it produces a Y step. An untouched Y step in GrassMoverBE can still be the editor's default `7`. Leave `--bedrock-y` off when your observations are horizontal only.

The extra grass model drop depends on world Y as well as X/Z. Use `--bedrock-drop` when you have measured those drops, and set the height range if you know it. Six-column rows still contribute base steps. A saved default drop of 1 pixel can be an editor setting, so use seventh-column values that represent the observed drops. The search can return several heights.

```
dotnet run -c Release -- --bedrock "--input=path/to/grassmoverbe-export.txt" --bedrock-drop --radius=50 --y-min=-64 --y-max=0
```

The sampler was checked against Bedrock Preview 27.0.22 and the GrassMoverBE offset grid. Additional Bedrock releases can be tested against known coordinates using the same mode.

## Output

One line per candidate:

```
[None_0]        -123    64   456    avg delta: 1.273    delta:   100     0   -50
```

- `[None_0]`: the rotation being tested
- first three numbers: candidate world position `x y z` of the first (reference) plant
- `avg delta`: sum of absolute differences over the offset fields being compared, divided by the plant count. An average of 0 is an exact match.
- `delta`: candidate position minus the first plant's observed position

With `--post-1.8` the printed Y is always 0, so ignore the Y in the position and in `delta`.
With `--bedrock`, a `?` in the Y field means only the horizontal position was determined. All modes can return multiple candidates when the pattern has too few measurements to distinguish them.

## Credits and license

- [custybeam/grassfinder](https://github.com/custybeam/grassfinder) by Custybeam, the upstream C# program.
- [polymetric/grassfinder](https://github.com/polymetric/grassfinder) by polymetric: the original grassfinder (MIT).
- [humhue/grassfinder](https://github.com/humhue/grassfinder): optimized Rust fork of the original (MIT). This project reimplements it in C#.
- [polymetric/mcah-manualgrass](https://github.com/polymetric/mcah-manualgrass): mod for acquiring the grass offsets.

Licensed under the MIT license, see [LICENSE](LICENSE). It keeps the copyright notice of the original authors.
