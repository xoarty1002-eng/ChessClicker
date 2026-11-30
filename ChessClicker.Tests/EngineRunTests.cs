using ChessClicker;
using Xunit;

namespace ChessClicker.Tests;

public sealed class EngineRunTests
{
    [Fact]
    public async Task UciWrapperWaitsForHandshakeAndUsesSupportedOptions()
    {
        if (OperatingSystem.IsWindows())
            return;

        string directory = Path.Combine(Path.GetTempPath(), $"chessclicker-engine-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string executablePath = Path.Combine(directory, "fake-engine");
        string transcriptPath = Path.Combine(directory, "commands.txt");
        File.WriteAllText(executablePath, CreateFakeEngineScript(transcriptPath, hasSkillOption: true));
        File.SetUnixFileMode(executablePath,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            List<string> logMessages = new();
            var engine = new EngineRun { Log = logMessages.Add };
            string configuredPath = await engine.EnsureEngineInstalledAsync(executablePath);
            string move = await engine.GetBestMoveAsync(
                configuredPath, ChessBoard.StandardStartingFen, moveTimeMs: 100, skillLevel: 7);
            string transcript = File.ReadAllText(transcriptPath);

            Assert.Equal("e2e4", move);
            Assert.Contains("uci", transcript);
            Assert.Contains("setoption name Skill Level value 7", transcript);
            Assert.Contains("ucinewgame", transcript);
            Assert.Contains("isready", transcript);
            Assert.Contains($"position fen {ChessBoard.StandardStartingFen}", transcript);
            Assert.Contains("go movetime 100", transcript);
            Assert.Contains("quit", transcript);
            Assert.Contains(
                $"[Engine query] setoption name Skill Level value 7 | position fen {ChessBoard.StandardStartingFen} | go movetime 100",
                logMessages);
            Assert.Contains("[Engine response] bestmove e2e4", logMessages);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task UciWrapperSupportsEnginesWithoutStockfishSkillOption()
    {
        if (OperatingSystem.IsWindows())
            return;

        string directory = Path.Combine(Path.GetTempPath(), $"chessclicker-engine-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string executablePath = Path.Combine(directory, "fake-engine");
        string transcriptPath = Path.Combine(directory, "commands.txt");
        File.WriteAllText(executablePath, CreateFakeEngineScript(transcriptPath, hasSkillOption: false));
        File.SetUnixFileMode(executablePath,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            List<string> logMessages = new();
            var engine = new EngineRun { Log = logMessages.Add };
            string move = await engine.GetBestMoveAsync(
                executablePath, ChessBoard.StandardStartingFen, moveTimeMs: 100, skillLevel: 7);
            string transcript = File.ReadAllText(transcriptPath);

            Assert.Equal("e2e4", move);
            Assert.DoesNotContain("setoption name Skill Level", transcript);
            Assert.Contains(
                $"[Engine query] position fen {ChessBoard.StandardStartingFen} | go movetime 100",
                logMessages);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ConfiguredEnginePathMustExist()
    {
        string nonexistentPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            new EngineRun().EnsureEngineInstalledAsync(nonexistentPath));
    }

    [Theory]
    [InlineData("../outside", "https://github.com/official-stockfish/Stockfish/releases/download/sf_17.1/stockfish.zip")]
    [InlineData("sf_17.1", "https://example.com/stockfish.zip")]
    public async Task StockfishDownloaderRejectsUnsafeReleaseMetadata(
        string version,
        string downloadUrl)
    {
        var release = new StockfishRelease(version, "stockfish.zip", downloadUrl);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            new EngineRun().DownloadStockfishReleaseAsync(release));
    }

    [Fact]
    public void PrefersUniversalOrBaselineStockfishArchivesOverCpuSpecificBuilds()
    {
        Assert.Equal(
            "stockfish-windows-x86-64-universal.zip",
            EngineRun.SelectPreferredWindowsX64AssetName(
            [
                "stockfish-windows-x86-64-avx512.zip",
                "stockfish-windows-x86-64-universal.zip",
                "stockfish-windows-x86-64-avx2.zip"
            ]));

        Assert.Equal(
            "stockfish-windows-x86-64.zip",
            EngineRun.SelectPreferredWindowsX64AssetName(
            [
                "stockfish-windows-x86-64-avx512.zip",
                "stockfish-windows-x86-64-bmi2.zip",
                "stockfish-windows-x86-64.zip"
            ]));
    }

    [Fact]
    public async Task OptInInstalledEngineReturnsALegalStartingPositionMove()
    {
        string? enginePath = Environment.GetEnvironmentVariable("CHESSCLICKER_TEST_UCI_ENGINE");
        if (string.IsNullOrWhiteSpace(enginePath))
            return;

        string move = await new EngineRun().GetBestMoveAsync(
            enginePath, ChessBoard.StandardStartingFen, moveTimeMs: 100, skillLevel: 10);
        move = ChessMoveNotation.Normalize(move);
        var board = new ChessBoard(ChessBoard.StandardStartingFen);

        Assert.True(board.ValidateMove(
            8 - (move[1] - '0'), move[0] - 'a',
            8 - (move[3] - '0'), move[2] - 'a'),
            $"Installed engine returned an illegal move: {move}");
    }

    private static string CreateFakeEngineScript(string transcriptPath, bool hasSkillOption)
    {
        string quotedPath = "'" + transcriptPath.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
        string skillOption = hasSkillOption
            ? "    echo 'option name Skill Level type spin default 20 min 0 max 20'\n"
            : string.Empty;
        return "#!/bin/sh\n" +
               "while IFS= read -r line; do\n" +
               $"  printf '%s\\n' \"$line\" >> {quotedPath}\n" +
               "  case \"$line\" in\n" +
               "    uci)\n" +
               "      echo 'id name Test UCI Engine'\n" +
               skillOption +
               "      echo uciok\n" +
               "      ;;\n" +
               "    isready) echo readyok ;;\n" +
               "    'go '*) echo 'bestmove e2e4' ;;\n" +
               "    quit) exit 0 ;;\n" +
               "  esac\n" +
               "done\n";
    }
}
