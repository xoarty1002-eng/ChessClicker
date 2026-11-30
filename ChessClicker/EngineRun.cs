using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ChessClicker
{
    public sealed record StockfishRelease(string TagName, string AssetName, string DownloadUrl)
    {
        public override string ToString() => TagName;
    }

    public class EngineRun
    {
        private const string EngineReleaseUrl = "https://api.github.com/repos/official-stockfish/Stockfish/releases/latest";
        private const string EngineReleasesUrl = "https://api.github.com/repos/official-stockfish/Stockfish/releases?per_page=100";
        private const string EngineFolderName = "StockfishEngine";
        private static readonly HttpClient ReleaseClient = CreateReleaseClient();

        public Action<string>? Log { get; set; }

        public async Task<IReadOnlyList<StockfishRelease>> GetAvailableStockfishReleasesAsync(
            CancellationToken cancellationToken = default)
        {
            using HttpResponseMessage response = await ReleaseClient.GetAsync(
                EngineReleasesUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();

            await using Stream responseStream =
                await response.Content.ReadAsStreamAsync(cancellationToken);
            using JsonDocument releases = await JsonDocument.ParseAsync(
                responseStream, cancellationToken: cancellationToken);
            if (releases.RootElement.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Stockfish release information has an invalid format.");

            List<StockfishRelease> availableReleases = new();
            foreach (JsonElement release in releases.RootElement.EnumerateArray())
            {
                if (release.GetProperty("prerelease").GetBoolean())
                    continue;

                string tagName = release.GetProperty("tag_name").GetString()
                    ?? throw new InvalidDataException("A Stockfish release is missing its version tag.");
                if (!IsSafeReleaseTag(tagName))
                    continue;

                JsonElement? asset = FindWindowsX64Archive(release.GetProperty("assets"));
                if (asset == null)
                    continue;

                string assetName = asset.Value.GetProperty("name").GetString()
                    ?? throw new InvalidDataException($"Stockfish release {tagName} has an unnamed archive.");
                string downloadUrl = asset.Value.GetProperty("browser_download_url").GetString()
                    ?? throw new InvalidDataException($"Stockfish release {tagName} has no download URL.");
                availableReleases.Add(new StockfishRelease(tagName, assetName, downloadUrl));
            }

            if (availableReleases.Count == 0)
                throw new FileNotFoundException("No stable Windows x64 Stockfish releases were found.");

            return availableReleases;
        }

        public async Task<string> DownloadStockfishReleaseAsync(
            StockfishRelease release,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(release);
            if (!IsSafeReleaseTag(release.TagName))
                throw new ArgumentException("The Stockfish release tag is invalid.", nameof(release));
            if (!Uri.TryCreate(release.DownloadUrl, UriKind.Absolute, out Uri? downloadUri) ||
                downloadUri.Scheme != Uri.UriSchemeHttps ||
                downloadUri.Host != "github.com" ||
                !downloadUri.AbsolutePath.StartsWith(
                    "/official-stockfish/Stockfish/releases/download/",
                    StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The Stockfish archive URL is not an official release URL.", nameof(release));

            string localDataDirectory =
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localDataDirectory))
                throw new InvalidOperationException("The local application-data directory is unavailable.");

            string engineRoot = Path.Combine(localDataDirectory, "ChessClicker", EngineFolderName);
            Directory.CreateDirectory(engineRoot);
            string installDirectory = Path.Combine(engineRoot, release.TagName);
            if (Directory.Exists(installDirectory))
            {
                string? cachedExecutable = FindStockfishExecutable(installDirectory);
                if (cachedExecutable != null)
                    return cachedExecutable;

                throw new InvalidDataException(
                    $"The Stockfish {release.TagName} installation folder exists but contains no executable.");
            }

            string stagingDirectory = Path.Combine(engineRoot, $".download-{Guid.NewGuid():N}");
            Directory.CreateDirectory(stagingDirectory);
            try
            {
                string archivePath = Path.Combine(stagingDirectory, "stockfish.zip");
                using (HttpResponseMessage response = await ReleaseClient.GetAsync(
                           downloadUri,
                           HttpCompletionOption.ResponseHeadersRead,
                           cancellationToken))
                {
                    response.EnsureSuccessStatusCode();
                    await using Stream downloadStream =
                        await response.Content.ReadAsStreamAsync(cancellationToken);
                    await using FileStream archiveFile = new(
                        archivePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await downloadStream.CopyToAsync(archiveFile, cancellationToken);
                }

                string extractedDirectory = Path.Combine(stagingDirectory, "extracted");
                Directory.CreateDirectory(extractedDirectory);
                ZipFile.ExtractToDirectory(archivePath, extractedDirectory);
                string? extractedExecutable = FindStockfishExecutable(extractedDirectory);
                if (extractedExecutable == null)
                    throw new FileNotFoundException(
                        $"The Stockfish {release.TagName} archive contains no Windows executable.");

                string relativeExecutablePath =
                    Path.GetRelativePath(extractedDirectory, extractedExecutable);
                Directory.Move(extractedDirectory, installDirectory);
                return Path.Combine(installDirectory, relativeExecutablePath);
            }
            finally
            {
                if (Directory.Exists(stagingDirectory))
                    Directory.Delete(stagingDirectory, recursive: true);
            }
        }

        public async Task<string> EnsureEngineInstalledAsync(string configuredPath = "")
        {
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                string fullPath = Path.GetFullPath(configuredPath);
                if (!File.Exists(fullPath))
                    throw new FileNotFoundException("The configured UCI engine executable does not exist.", fullPath);
                return fullPath;
            }

            string targetFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, EngineFolderName);
            if (Directory.Exists(targetFolder))
            {
                string? existingExe = Directory.GetFiles(targetFolder, "stockfish*.exe", SearchOption.AllDirectories)
                    .FirstOrDefault();
                if (existingExe != null)
                    return existingExe;
            }

            Directory.CreateDirectory(targetFolder);
            string zipFilePath = Path.Combine(targetFolder, "stockfish.zip");
            using (HttpClient client = new())
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("ChessClicker/1.0");
                using JsonDocument release = await JsonDocument.ParseAsync(
                    await client.GetStreamAsync(EngineReleaseUrl));
                JsonElement assets = release.RootElement.GetProperty("assets");
                JsonElement? asset = FindWindowsX64Archive(assets);

                if (asset == null)
                    throw new FileNotFoundException("No Windows x64 Stockfish archive was found in the latest release.");

                string downloadUrl = asset.Value.GetProperty("browser_download_url").GetString()
                    ?? throw new InvalidDataException("Stockfish release archive URL is missing.");
                byte[] fileBytes = await client.GetByteArrayAsync(downloadUrl);
                await File.WriteAllBytesAsync(zipFilePath, fileBytes);
            }

            try
            {
                ZipFile.ExtractToDirectory(zipFilePath, targetFolder);
            }
            finally
            {
                if (File.Exists(zipFilePath))
                    File.Delete(zipFilePath);
            }

            string? installedExe = Directory.GetFiles(targetFolder, "stockfish*.exe", SearchOption.AllDirectories)
                .FirstOrDefault();
            return installedExe ?? throw new FileNotFoundException(
                "Stockfish binary was not found in the downloaded archive.");
        }

        private static HttpClient CreateReleaseClient()
        {
            HttpClient client = new();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ChessClicker/1.0");
            return client;
        }

        private static JsonElement? FindWindowsX64Archive(JsonElement assets)
        {
            JsonElement[] windowsX64Archives = assets.EnumerateArray()
                .Where(item => IsWindowsX64Archive(item.GetProperty("name").GetString()))
                .ToArray();
            string? selectedAssetName = SelectPreferredWindowsX64AssetName(
                windowsX64Archives.Select(item => item.GetProperty("name").GetString()!));
            return windowsX64Archives
                .Where(item => string.Equals(
                    item.GetProperty("name").GetString(),
                    selectedAssetName,
                    StringComparison.OrdinalIgnoreCase))
                .Cast<JsonElement?>()
                .FirstOrDefault();
        }

        internal static string? SelectPreferredWindowsX64AssetName(IEnumerable<string> assetNames) =>
            assetNames
                .Where(IsWindowsX64Archive)
                .OrderBy(GetWindowsX64AssetPreference)
                .FirstOrDefault();

        private static bool IsWindowsX64Archive(string? name) =>
            name != null &&
            name.Contains("windows", StringComparison.OrdinalIgnoreCase) &&
            (name.Contains("x86-64", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("x64", StringComparison.OrdinalIgnoreCase)) &&
            name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

        private static int GetWindowsX64AssetPreference(string name)
        {
            if (name.Contains("universal", StringComparison.OrdinalIgnoreCase))
                return 0;
            if (string.Equals(name, "stockfish-windows-x86-64.zip", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "stockfish-windows-x64.zip", StringComparison.OrdinalIgnoreCase))
                return 1;
            if (name.Contains("sse41-popcnt", StringComparison.OrdinalIgnoreCase))
                return 2;
            if (name.Contains("bmi2", StringComparison.OrdinalIgnoreCase))
                return 3;
            if (name.Contains("avx2", StringComparison.OrdinalIgnoreCase))
                return 4;
            if (name.Contains("avx512", StringComparison.OrdinalIgnoreCase))
                return 5;
            return 6;
        }

        private static string? FindStockfishExecutable(string directory) =>
            Directory.GetFiles(directory, "stockfish*.exe", SearchOption.AllDirectories)
                .FirstOrDefault();

        private static bool IsSafeReleaseTag(string tagName) =>
            !string.IsNullOrWhiteSpace(tagName) &&
            tagName != "." &&
            tagName != ".." &&
            tagName.All(character =>
                char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');

        public string GetBestMove(string enginePath, string fen, int moveTimeMs = 1000, int skillLevel = 20) =>
            GetBestMoveAsync(enginePath, fen, moveTimeMs, skillLevel).GetAwaiter().GetResult();

        public async Task<string> GetBestMoveAsync(
            string enginePath,
            string fen,
            int moveTimeMs = 1000,
            int skillLevel = 20,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(enginePath);
            ArgumentException.ThrowIfNullOrWhiteSpace(fen);
            if (moveTimeMs < 100 || moveTimeMs > 10000)
                throw new ArgumentOutOfRangeException(nameof(moveTimeMs), "Move time must be between 100 and 10000 milliseconds.");
            if (skillLevel < 0 || skillLevel > 20)
                throw new ArgumentOutOfRangeException(nameof(skillLevel), "Skill level must be between 0 and 20.");
            if (!File.Exists(enginePath))
                throw new FileNotFoundException("The UCI engine executable does not exist.", enginePath);

            using Process process = new()
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = enginePath,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                },
                EnableRaisingEvents = true
            };
            StringBuilder errorOutput = new();
            process.ErrorDataReceived += (_, args) =>
            {
                if (args.Data != null)
                    lock (errorOutput)
                        errorOutput.AppendLine(args.Data);
            };
            if (!process.Start())
                throw new InvalidOperationException("The UCI engine process could not be started.");
            process.BeginErrorReadLine();

            TimeSpan timeoutDuration = TimeSpan.FromMilliseconds(Math.Max(15000, moveTimeMs + 10000));
            using CancellationTokenSource timeout = new(timeoutDuration);
            using CancellationTokenSource linkedToken = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken, timeout.Token);
            try
            {
                StreamWriter input = process.StandardInput;
                StreamReader output = process.StandardOutput;
                await input.WriteLineAsync("uci");
                await input.FlushAsync(linkedToken.Token);
                bool supportsSkillLevel = false;
                while (true)
                {
                    string line = await ReadLineOrFailAsync(output, linkedToken.Token, "uciok");
                    if (line.StartsWith("option name Skill Level ", StringComparison.OrdinalIgnoreCase))
                        supportsSkillLevel = true;
                    if (line.Equals("uciok", StringComparison.Ordinal))
                        break;
                }

                List<string> queryCommands = new();
                if (supportsSkillLevel)
                {
                    string skillCommand = $"setoption name Skill Level value {skillLevel}";
                    await input.WriteLineAsync(skillCommand);
                    queryCommands.Add(skillCommand);
                }
                await input.WriteLineAsync("ucinewgame");
                await input.WriteLineAsync("isready");
                await input.FlushAsync(linkedToken.Token);
                await ReadUntilAsync(output, linkedToken.Token, "readyok");

                string positionCommand = $"position fen {fen}";
                string searchCommand = $"go movetime {moveTimeMs}";
                await input.WriteLineAsync(positionCommand);
                await input.WriteLineAsync(searchCommand);
                await input.FlushAsync(linkedToken.Token);
                queryCommands.Add(positionCommand);
                queryCommands.Add(searchCommand);
                Log?.Invoke($"[Engine query] {string.Join(" | ", queryCommands)}");

                while (true)
                {
                    string line = await ReadLineOrFailAsync(output, linkedToken.Token, "a bestmove response");
                    if (!line.StartsWith("bestmove ", StringComparison.Ordinal))
                        continue;
                    string[] tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (tokens.Length < 2)
                        throw new InvalidDataException("The UCI engine returned an incomplete bestmove response.");
                    Log?.Invoke($"[Engine response] {line}");
                    return tokens[1];
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"The UCI engine did not respond within {timeoutDuration}.");
            }
            catch (InvalidDataException exception)
            {
                string diagnostic;
                lock (errorOutput)
                    diagnostic = errorOutput.ToString().Trim();
                throw new InvalidDataException(
                    diagnostic.Length == 0
                        ? exception.Message
                        : $"{exception.Message} Engine diagnostic: {diagnostic}",
                    exception);
            }
            finally
            {
                if (!process.HasExited)
                {
                    try
                    {
                        await process.StandardInput.WriteLineAsync("quit");
                        await process.StandardInput.FlushAsync();
                        using var shutdownTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                        await process.WaitForExitAsync(shutdownTimeout.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch (IOException)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
            }
        }

        private static async Task<string> ReadLineOrFailAsync(
            StreamReader reader,
            CancellationToken cancellationToken,
            string expected)
        {
            string? line = await reader.ReadLineAsync(cancellationToken);
            if (line == null)
                throw new InvalidDataException($"The UCI engine exited before responding with {expected}.");
            return line;
        }

        private static async Task ReadUntilAsync(
            StreamReader reader,
            CancellationToken cancellationToken,
            string expected)
        {
            while (true)
            {
                string line = await ReadLineOrFailAsync(reader, cancellationToken, expected);
                if (line.Equals(expected, StringComparison.Ordinal))
                    return;
            }
        }
    }
}
