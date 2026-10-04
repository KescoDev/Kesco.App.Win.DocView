using System.Diagnostics;
using System.Text.Json;
using DocView.Imaging.Rasterization;

namespace DocView.ImagingFixtures;

/// <summary>Finite child-process hardware probe, independent of the test runner's native graphics lifetime.</summary>
internal static class GpuProbe
{
    internal static int Run()
    {
        using var renderer = new SkiaPreviewRenderer(() => OperatingSystem.IsWindows() ? WindowsWglContext.TryCreate() : null);
        var watch = Stopwatch.StartNew();
        byte[] pixels = Enumerable.Range(0, 35).SelectMany(i => new byte[] { (byte)(i * 3), (byte)(255 - i * 5), (byte)(i * 7), 255 }).ToArray();
        if (!renderer.TryTransform(pixels, 7, 5, 1, 1, false, false, out _))
        {
            Console.WriteLine(JsonSerializer.Serialize(new { Outcome = renderer.Outcome.ToString(), Cases = 0, ElapsedMs = watch.ElapsedMilliseconds }));
            return 0;
        }
        int cases = 0;
        for (int orientation = 1; orientation <= 8; orientation++)
            for (int turns = 0; turns < 4; turns++)
                foreach (bool flipX in new[] { false, true })
                    foreach (bool flipY in new[] { false, true })
                    {
                        // Independent row-list reference: reverse/transpose rows, then rotate discrete pixels.
                        var rows = Enumerable.Range(0, 5).Select(y => Enumerable.Range(0, 7).Select(x => (y * 7 + x)).ToArray()).ToArray();
                        rows = orientation switch
                        {
                            2 => FlipX(rows),
                            3 => Rotate(Rotate(rows)),
                            4 => rows.Reverse().ToArray(),
                            5 => Transpose(rows),
                            6 => Rotate(rows),
                            7 => FlipX(Transpose(FlipX(rows))),
                            8 => Rotate(Rotate(Rotate(rows))),
                            _ => rows
                        };
                        if (flipX) rows = FlipX(rows); if (flipY) rows = rows.Reverse().ToArray();
                        for (int i = 0; i < turns; i++) rows = Rotate(rows);
                        byte[] expected = rows.SelectMany(row => row).SelectMany(index => pixels.Skip(index * 4).Take(4)).ToArray();
                        if (!renderer.TryTransform(pixels, 7, 5, orientation, turns, flipX, flipY, out var actual) || !expected.SequenceEqual(actual!)) return 5;
                        cases++;
                    }
        Console.WriteLine(JsonSerializer.Serialize(new { Outcome = renderer.Outcome.ToString(), Cases = cases, ElapsedMs = watch.ElapsedMilliseconds }));
        return 0;
    }
    private static int[][] FlipX(int[][] rows) => rows.Select(row => row.Reverse().ToArray()).ToArray();
    private static int[][] Transpose(int[][] rows) => Enumerable.Range(0, rows[0].Length).Select(x => rows.Select(row => row[x]).ToArray()).ToArray();
    private static int[][] Rotate(int[][] rows) => FlipX(Transpose(rows));
}
