using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChessClicker
{
    public sealed class ChessClickerSettings
    {
        private const int CurrentSettingsSchemaVersion = 3;

        public int SettingsSchemaVersion => CurrentSettingsSchemaVersion;
        public int MoveTimeMilliseconds { get; }
        public int StockfishSkillLevel { get; }
        public int FramesPerSecond { get; }
        public int BrightnessThreshold { get; }
        public string BoardTheme { get; }
        public bool RandomizeStockfishSkill { get; }
        public int RandomSkillIntervalTurns { get; }
        public bool CalibrateWhilePlaying { get; }
        public int PreviewSmoothingPercent { get; }
        public string StartingPositionFen { get; }
        public string EnginePath { get; }
        public string PlayMode { get; }
        public string EngineSide { get; }
        public int StableBoardDurationMilliseconds { get; }
        public int MinimumPieceSignatureSeparationPercent { get; }
        public bool ProcessPossibleLegalTurn { get; }
        public int AmbiguousMoveStableDurationMilliseconds { get; }
        public bool DoubleClickQueenPromotion { get; }
        public string LogLevel { get; }
        public bool LogImageDetection { get; }

        [JsonConstructor]
        public ChessClickerSettings(
            int moveTimeMilliseconds,
            int stockfishSkillLevel,
            int framesPerSecond = 10,
            int brightnessThreshold = 18,
            string boardTheme = "Green",
            bool randomizeStockfishSkill = false,
            int randomSkillIntervalTurns = 1,
            bool calibrateWhilePlaying = false,
            int previewSmoothingPercent = 50,
            string startingPositionFen = ChessBoard.StandardStartingFen,
            string enginePath = "",
            string playMode = "Solo",
            string engineSide = "Bottom",
            int stableBoardDurationMilliseconds = 500,
            int minimumPieceSignatureSeparationPercent = 8,
            bool processPossibleLegalTurn = true,
            int ambiguousMoveStableDurationMilliseconds = 1500,
            bool doubleClickQueenPromotion = true,
            string logLevel = "Important",
            bool logImageDetection = true)
        {
            if (moveTimeMilliseconds < 100 || moveTimeMilliseconds > 10000)
                throw new ArgumentOutOfRangeException(nameof(moveTimeMilliseconds), "Move time must be between 100 and 10000 milliseconds.");
            if (stockfishSkillLevel < 0 || stockfishSkillLevel > 20)
                throw new ArgumentOutOfRangeException(nameof(stockfishSkillLevel), "Stockfish skill level must be between 0 and 20.");
            if (framesPerSecond < 1 || framesPerSecond > 30)
                throw new ArgumentOutOfRangeException(nameof(framesPerSecond), "Preview frame rate must be between 1 and 30 FPS.");
            if (brightnessThreshold < 1 || brightnessThreshold > 100)
                throw new ArgumentOutOfRangeException(nameof(brightnessThreshold), "Brightness threshold must be between 1 and 100.");
            if (boardTheme is not ("Green" or "Brown" or "Blue" or "Gray"))
                throw new ArgumentException("Choose a supported board theme.", nameof(boardTheme));
            if (randomSkillIntervalTurns < 1 || randomSkillIntervalTurns > 100)
                throw new ArgumentOutOfRangeException(nameof(randomSkillIntervalTurns), "Random skill interval must be between 1 and 100 turns.");
            if (previewSmoothingPercent < 0 || previewSmoothingPercent > 100)
                throw new ArgumentOutOfRangeException(nameof(previewSmoothingPercent), "Preview smoothing must be between 0 and 100 percent.");
            if (playMode is not ("Solo" or "Duo"))
                throw new ArgumentException("Play mode must be Solo or Duo.", nameof(playMode));
            if (engineSide is not ("Top" or "Bottom"))
                throw new ArgumentException("Engine side must be Top or Bottom.", nameof(engineSide));
            if (stableBoardDurationMilliseconds < 100 || stableBoardDurationMilliseconds > 10000)
                throw new ArgumentOutOfRangeException(
                    nameof(stableBoardDurationMilliseconds),
                    "Stable-board duration must be between 100 and 10000 milliseconds.");
            if (minimumPieceSignatureSeparationPercent is < 1 or > 100)
                throw new ArgumentOutOfRangeException(
                    nameof(minimumPieceSignatureSeparationPercent),
                    "Minimum piece signature separation must be between 1 and 100 percent.");
            if (ambiguousMoveStableDurationMilliseconds is < 0 or > 10000)
                throw new ArgumentOutOfRangeException(
                    nameof(ambiguousMoveStableDurationMilliseconds),
                    "Ambiguous-move stability duration must be between 0 and 10000 milliseconds.");
            if (logLevel is not ("All" or "Important" or "Errors only" or "Off"))
                throw new ArgumentException("Choose a supported log level.", nameof(logLevel));
            ArgumentException.ThrowIfNullOrWhiteSpace(startingPositionFen);
            _ = new ChessBoard(startingPositionFen);

            MoveTimeMilliseconds = moveTimeMilliseconds;
            StockfishSkillLevel = stockfishSkillLevel;
            FramesPerSecond = framesPerSecond;
            BrightnessThreshold = brightnessThreshold;
            BoardTheme = boardTheme;
            RandomizeStockfishSkill = randomizeStockfishSkill;
            RandomSkillIntervalTurns = randomSkillIntervalTurns;
            CalibrateWhilePlaying = calibrateWhilePlaying;
            PreviewSmoothingPercent = previewSmoothingPercent;
            StartingPositionFen = startingPositionFen.Trim();
            EnginePath = enginePath?.Trim() ?? throw new ArgumentNullException(nameof(enginePath));
            PlayMode = playMode;
            EngineSide = engineSide;
            StableBoardDurationMilliseconds = stableBoardDurationMilliseconds;
            MinimumPieceSignatureSeparationPercent = minimumPieceSignatureSeparationPercent;
            ProcessPossibleLegalTurn = processPossibleLegalTurn;
            AmbiguousMoveStableDurationMilliseconds = ambiguousMoveStableDurationMilliseconds;
            DoubleClickQueenPromotion = doubleClickQueenPromotion;
            LogLevel = logLevel;
            LogImageDetection = logImageDetection;
        }

        public int RecommendedFramesPerSecond =>
            Math.Clamp(
                (5000 + StableBoardDurationMilliseconds - 1) / StableBoardDurationMilliseconds,
                1,
                30);

        public static ChessClickerSettings Default { get; } = new(1000, 20);

        public static ChessClickerSettings LoadFromFile(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            using FileStream stream = File.OpenRead(path);
            using JsonDocument document = JsonDocument.Parse(stream);
            JsonElement root = document.RootElement;
            int schemaVersion = root.TryGetProperty(
                    nameof(SettingsSchemaVersion), out JsonElement versionElement)
                ? versionElement.GetInt32()
                : 0;
            if (schemaVersion > CurrentSettingsSchemaVersion)
                throw new InvalidDataException("The settings file was created by a newer application version.");

            ChessClickerSettings settings = JsonSerializer.Deserialize<ChessClickerSettings>(
                    root.GetRawText())
                ?? throw new InvalidDataException("The settings file does not contain valid settings.");
            bool usesPreviousDefault =
                (schemaVersion == 0 &&
                 settings.StableBoardDurationMilliseconds is 100 or 200) ||
                (schemaVersion == 1 &&
                 settings.StableBoardDurationMilliseconds == 200);
            return usesPreviousDefault
                ? settings.WithStableBoardDuration(500)
                : settings;
        }

        private ChessClickerSettings WithStableBoardDuration(int stableBoardDurationMilliseconds) =>
            new(
                MoveTimeMilliseconds,
                StockfishSkillLevel,
                FramesPerSecond,
                BrightnessThreshold,
                BoardTheme,
                RandomizeStockfishSkill,
                RandomSkillIntervalTurns,
                CalibrateWhilePlaying,
                PreviewSmoothingPercent,
                StartingPositionFen,
                EnginePath,
                PlayMode,
                EngineSide,
                stableBoardDurationMilliseconds,
                MinimumPieceSignatureSeparationPercent,
                ProcessPossibleLegalTurn,
                AmbiguousMoveStableDurationMilliseconds,
                DoubleClickQueenPromotion,
                LogLevel,
                LogImageDetection);

        public void SaveToFile(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            string fullPath = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            using FileStream stream = File.Create(fullPath);
            JsonSerializer.Serialize(stream, this, new JsonSerializerOptions { WriteIndented = true });
        }
    }
}
