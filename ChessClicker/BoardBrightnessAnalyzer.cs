using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ChessClicker
{
    public static class BoardBrightnessAnalyzer
    {
        public static int[,] ExtractGridBrightness(int[,] grayscale)
        {
            ArgumentNullException.ThrowIfNull(grayscale);
            if (grayscale.GetLength(0) < 8 || grayscale.GetLength(1) < 8)
                throw new ArgumentException(
                    "Grayscale image data must be at least 8-by-8 pixels.",
                    nameof(grayscale));

            int height = grayscale.GetLength(0);
            int width = grayscale.GetLength(1);
            int[,] brightness = new int[8, 8];
            for (int rank = 0; rank < 8; rank++)
            {
                for (int file = 0; file < 8; file++)
                {
                    int left = file * width / 8;
                    int right = (file + 1) * width / 8;
                    int top = rank * height / 8;
                    int bottom = (rank + 1) * height / 8;
                    int marginX = Math.Min((right - left) / 8, (right - left - 1) / 2);
                    int marginY = Math.Min((bottom - top) / 8, (bottom - top - 1) / 2);
                    long total = 0;
                    int samples = 0;
                    for (int y = top + marginY; y < bottom - marginY; y++)
                    {
                        for (int x = left + marginX; x < right - marginX; x++)
                        {
                            total += grayscale[y, x];
                            samples++;
                        }
                    }

                    brightness[rank, file] = (int)(total / samples);
                }
            }

            return brightness;
        }

        public static IReadOnlyList<(int Rank, int File)> FindChangedSquares(
            int[,] previous,
            int[,] current,
            int threshold = 18)
        {
            ValidateGrid(previous, nameof(previous));
            ValidateGrid(current, nameof(current));
            if (threshold < 0) throw new ArgumentOutOfRangeException(nameof(threshold));

            double medianDelta = GetMedianDelta(previous, current);
            List<(int Rank, int File)> changedSquares = new();
            for (int rank = 0; rank < 8; rank++)
            {
                for (int file = 0; file < 8; file++)
                {
                    double localDelta = current[rank, file] - previous[rank, file];
                    if (Math.Abs(localDelta - medianDelta) > threshold)
                        changedSquares.Add((rank, file));
                }
            }

            return changedSquares;
        }

        public static bool AreGridBrightnessSimilar(int[,] first, int[,] second, int tolerance)
        {
            ValidateGrid(first, nameof(first));
            ValidateGrid(second, nameof(second));
            if (tolerance < 0)
                throw new ArgumentOutOfRangeException(nameof(tolerance));

            double medianDelta = GetMedianDelta(first, second);
            for (int rank = 0; rank < 8; rank++)
            for (int file = 0; file < 8; file++)
                if (Math.Abs(second[rank, file] - first[rank, file] - medianDelta) > tolerance)
                    return false;
            return true;
        }

        public static string FormatGridChanges(int[,] current, int[,]? previous = null)
        {
            ValidateGrid(current, nameof(current));
            if (previous is not null)
                ValidateGrid(previous, nameof(previous));

            StringBuilder report = new();
            report.AppendLine(previous is null
                ? "[Brightness cells] current values (a8 to h1):"
                : "[Brightness cells] previous -> current (delta):");
            for (int rank = 0; rank < 8; rank++)
            {
                for (int file = 0; file < 8; file++)
                {
                    string square = $"{(char)('a' + file)}{8 - rank}";
                    if (previous is null)
                    {
                        report.Append($"{square}={current[rank, file]}");
                    }
                    else
                    {
                        int before = previous[rank, file];
                        int after = current[rank, file];
                        int delta = after - before;
                        report.Append($"{square}={before}->{after} ({delta:+#;-#;0})");
                    }

                    if (file < 7)
                        report.Append(" | ");
                }
                if (rank < 7)
                    report.AppendLine();
            }
            return report.ToString();
        }

        public static string FormatChangeDiagnostics(
            int[,] current,
            int[,]? previous,
            int threshold)
        {
            ValidateGrid(current, nameof(current));
            if (previous is not null)
                ValidateGrid(previous, nameof(previous));
            if (threshold < 0)
                throw new ArgumentOutOfRangeException(nameof(threshold));

            if (previous is null)
            {
                StringBuilder currentReport = new();
                currentReport.AppendLine($"[Image] brightness baseline unavailable; threshold={threshold}:");
                AppendGridRows(currentReport, (rank, file) =>
                    $"{(char)('a' + file)}{8 - rank}({current[rank, file]})");
                return currentReport.ToString();
            }

            double medianDelta = GetMedianDelta(previous, current);
            StringBuilder report = new();
            report.AppendLine(
                $"[Image] cropped-cell brightness; median={medianDelta:0.0}; threshold={threshold}; *=over:");
            AppendGridRows(report, (rank, file) =>
            {
                int before = previous[rank, file];
                int after = current[rank, file];
                int delta = after - before;
                double adjustedDelta = delta - medianDelta;
                  string percentChange = before == 0
                      ? (after == 0 ? "0.0%" : "n/a")
                      : $"{(delta * 100.0 / before).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)}%";
                string changed = Math.Abs(adjustedDelta) > threshold ? "*" : "";
                return $"{(char)('a' + file)}{8 - rank}({percentChange}){changed}";
            });
            return report.ToString();
        }

        public static IReadOnlyList<int> CreateAdaptiveThresholds(int preferredThreshold)
        {
            if (preferredThreshold < 1 || preferredThreshold > 100)
                throw new ArgumentOutOfRangeException(nameof(preferredThreshold));

            int[] fallbackThresholds =
            {
                1, 2, 3, 4, 5, 6, 8, 10, 12, 14, 16, 18, 20,
                22, 24, 28, 32, 36, 42, 48, 60
            };

            List<int> thresholds = new() { preferredThreshold };
            foreach (int threshold in fallbackThresholds)
                if (!thresholds.Contains(threshold))
                    thresholds.Add(threshold);

            for (int distance = 1; distance <= 12; distance++)
            {
                int lower = preferredThreshold - distance;
                int upper = preferredThreshold + distance;
                if (lower >= 1 && !thresholds.Contains(lower))
                    thresholds.Add(lower);
                if (upper <= 100 && !thresholds.Contains(upper))
                    thresholds.Add(upper);
            }

            return thresholds;
        }

        private static void ValidateGrid(int[,] grid, string parameterName)
        {
            ArgumentNullException.ThrowIfNull(grid);
            if (grid.GetLength(0) != 8 || grid.GetLength(1) != 8)
                throw new ArgumentException("Brightness data must contain an 8-by-8 grid.", parameterName);
        }

        private static double GetMedianDelta(int[,] previous, int[,] current)
        {
            int[] deltas = new int[64];
            int index = 0;
            for (int rank = 0; rank < 8; rank++)
                for (int file = 0; file < 8; file++)
                    deltas[index++] = current[rank, file] - previous[rank, file];

            Array.Sort(deltas);
            return (deltas[31] + deltas[32]) / 2.0;
        }

        private static void AppendGridRows(StringBuilder report, Func<int, int, string> formatCell)
        {
            for (int rank = 0; rank < 8; rank++)
            {
                for (int file = 0; file < 8; file++)
                {
                    if (file > 0)
                        report.Append(" | ");
                    report.Append(formatCell(rank, file));
                }
                if (rank < 7)
                    report.AppendLine();
            }
        }
    }
}
