using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ChessClicker
{
    internal sealed class ChessGameController
    {
        private readonly ChessBoard _board = new ChessBoard(ChessBoard.StandardStartingFen);
        private readonly ImageScaner _scanner = new ImageScaner();
        private readonly EngineRun _engine = new EngineRun();
        private readonly DesktopClicker _clicker = new DesktopClicker();
        private readonly MoveConfirmation _moveConfirmation = new();
        private CancellationTokenSource _automationCancellation = new();
        private bool _automationActive;
        private int[,]? _synchronizedBoardBrightness;
        private DateTimeOffset _lastIdlePositionAudit;
        private string? _pendingFromSquare;
        private bool? _lastDetectedWhiteView;
        private string? _lastSynchronizedBrightnessDebug;
        private ChessClickerSettings _settings = ChessClickerSettings.Default;
        private string? _pendingClickedMove;
        private DateTimeOffset _pendingClickedMoveAt;
        private int? _adaptiveBrightnessThreshold;

        private static readonly TimeSpan MoveConfirmationTimeout = TimeSpan.FromSeconds(8);
        private static readonly TimeSpan BoardStabilityTimeout = TimeSpan.FromSeconds(8);
        private static readonly TimeSpan IdlePositionAuditInterval = TimeSpan.FromMinutes(1);
        private int _engineTurnCount;

        public ChessGameController()
        {
            _clicker.Log = message => StatusChanged?.Invoke(message);
            _engine.Log = message => StatusChanged?.Invoke(message);
        }

        public event Action<string>? StatusChanged;
        public event Action<string>? BoardChanged;
        public event Action? GameEnded;

        public bool IsBusy { get; private set; }

        public void StartAutomation()
        {
            if (_automationCancellation.IsCancellationRequested)
            {
                _automationCancellation.Dispose();
                _automationCancellation = new CancellationTokenSource();
            }
            _automationActive = true;
            _lastIdlePositionAudit = DateTimeOffset.UtcNow;
        }

        public void StopAutomation()
        {
            _automationActive = false;
            _automationCancellation.Cancel();
        }

        public void UpdateSettings(ChessClickerSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _adaptiveBrightnessThreshold = null;
            _engineTurnCount = 0;
        }

        public Bitmap CaptureBoard(Rectangle bounds)
        {
            return _scanner.CaptureBoardRegion(bounds);
        }

        public async Task<Bitmap> CaptureStableBoardAsync(
            Rectangle bounds,
            CancellationToken cancellationToken = default)
        {
            if (!BoardBoundsGeometry.IsSquare(bounds))
                throw new ArgumentException("Board capture bounds must be square.", nameof(bounds));
            if (IsBusy)
                throw new InvalidOperationException("Wait for the current operation before scanning the board.");

            IsBusy = true;
            try
            {
                if (!await WaitForStableBoardAsync(bounds, cancellationToken))
                    throw new TimeoutException("The board did not remain stable long enough to scan.");
                return CaptureBoard(bounds);
            }
            finally
            {
                IsBusy = false;
            }
        }

        public void ResetBoardTracking(Bitmap boardImage, bool positionVerified = false)
        {
            _scanner.ResetStateTracking(boardImage);
            int[,]? previousBrightness = _synchronizedBoardBrightness;
            _synchronizedBoardBrightness = positionVerified
                ? _scanner.ExtractGridBrightness(boardImage)
                : null;
            _lastSynchronizedBrightnessDebug = _synchronizedBoardBrightness is null
                ? null
                : BoardBrightnessAnalyzer.FormatChangeDiagnostics(
                    _synchronizedBoardBrightness, previousBrightness,
                    _adaptiveBrightnessThreshold ?? _settings.BrightnessThreshold);
        }

        public bool BoardImageMatchesTrackedPosition(Bitmap boardImage, bool isWhiteView)
        {
            ArgumentNullException.ThrowIfNull(boardImage);
            return BoardImageStillMatchesTrackedPosition(boardImage, isWhiteView);
        }

        public async Task ProcessRecalibratedBoardFrameAsync(
            Bitmap boardImage,
            Rectangle bounds,
            bool isWhiteView)
        {
            if (IsBusy) return;

            IsBusy = true;
            CancellationToken cancellationToken = _automationCancellation.Token;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                string? pendingMove = _moveConfirmation.PendingMove;
                if (pendingMove != null &&
                    ConfirmEngineMove(boardImage, isWhiteView))
                {
                    _scanner.ResetStateTracking(boardImage);
                    NotifyBoardChanged();
                    StatusChanged?.Invoke(
                        $"[Move confirmed] {pendingMove} was detected on the board after live calibration.");
                    if (StopIfGameOver())
                        return;
                    if (ShouldEngineMove(isWhiteView))
                        await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
                    return;
                }

                if (pendingMove != null &&
                    ConfirmEngineMoveAndOpponentReply(
                        boardImage, isWhiteView, out string? recoveredOpponentMove))
                {
                    _scanner.ResetStateTracking(boardImage);
                    NotifyBoardChanged();
                    StatusChanged?.Invoke(
                        $"[Move recovered] Confirmed {pendingMove}, then detected opponent reply {recoveredOpponentMove}; {_board.TurnSide} to move.");
                    if (StopIfGameOver())
                        return;
                    if (ShouldEngineMove(isWhiteView))
                        await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
                    return;
                }

                if (_moveConfirmation.HasStableObservation)
                    return;

                if (pendingMove != null)
                    _moveConfirmation.Cancel();
                string? move = ApplyDetectedMove(string.Empty, boardImage, isWhiteView);
                _scanner.ResetStateTracking(boardImage);

                if (move == null)
                {
                    if (pendingMove != null)
                        _moveConfirmation.Expect(pendingMove);
                    if (!BoardImageStillMatchesTrackedPosition(boardImage, isWhiteView))
                    {
                        StatusChanged?.Invoke(
                            $"[Move not synchronized] Live calibration changed the board crop, but no unique legal move sequence matched the displayed occupancy; the tracked position was not changed.{Environment.NewLine}" +
                            FormatBrightnessDiagnostics(boardImage));
                    }
                    return;
                }

                _pendingClickedMove = null;
                NotifyBoardChanged();
                StatusChanged?.Invoke(
                    pendingMove != null
                        ? $"[Move confirmed] The board shows {move}, not the expected engine move {pendingMove}; tracked the displayed move after live calibration."
                        : $"[Move confirmed] Detected {move} from full-board piece occupancy after live calibration.");
                if (StopIfGameOver())
                    return;
                if (ShouldEngineMove(isWhiteView))
                    await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                StatusChanged?.Invoke("[Play] Automation stopped.");
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"[Automation Pipeline Failure] {ex.Message}");
                ReportTroubleshooting("Automation", ex.Message);
            }
            finally
            {
                IsBusy = false;
            }
        }

        public void ResetPosition(string fen)
        {
            ResetPosition(fen, checkForGameOver: true);
        }

        public void ResetPositionForNewGame(string fen)
        {
            ResetPosition(fen, checkForGameOver: false);
        }

        private void ResetPosition(string fen, bool checkForGameOver)
        {
            if (IsBusy)
                throw new InvalidOperationException("Cannot reset the tracked position while a move is being processed.");

            _board.CreateBoard(fen);
            _synchronizedBoardBrightness = null;
            _lastSynchronizedBrightnessDebug = null;
            _pendingFromSquare = null;
            _pendingClickedMove = null;
            _moveConfirmation.Cancel();
            _lastIdlePositionAudit = DateTimeOffset.UtcNow;
            NotifyBoardChanged();
            StatusChanged?.Invoke($"[Position loaded] {_board.TurnSide} to move.");
            if (checkForGameOver)
                StopIfGameOver();
        }

        public bool TryReconstructSingleMoveFromBoard(
            Bitmap boardImage,
            string startingFen,
            bool isWhiteView,
            out string? inferredMove,
            out string? reconstructionIssue)
        {
            ArgumentNullException.ThrowIfNull(boardImage);
            ArgumentException.ThrowIfNullOrWhiteSpace(startingFen);
            if (IsBusy)
                throw new InvalidOperationException("Cannot reconstruct the position while a move is being processed.");

            inferredMove = null;
            reconstructionIssue = null;
            string activeStartingFen = startingFen;
            bool correctedStartingTurn =
                BoardPositionReconstructor.TryCorrectStandardStartingTurn(startingFen, out string whiteToMoveFen);
            if (correctedStartingTurn)
                activeStartingFen = whiteToMoveFen;

            ChessBoard startingPosition = new(activeStartingFen);
            if (!PieceAppearanceImageSampler.TryExtractOccupiedSquares(
                    boardImage, startingPosition, isWhiteView, out IReadOnlySet<string> occupiedSquares))
            {
                reconstructionIssue =
                    "The board image did not provide a clear enough distinction between pieces and empty squares.";
                return false;
            }

            if (BoardPositionReconstructor.IsStandardStartingLayout(
                    occupiedSquares))
            {
                ResetPosition(activeStartingFen);
                StatusChanged?.Invoke(
                    "[Position reconstructed] The visible board matches the standard starting layout.");
                return true;
            }

            inferredMove = BoardPositionReconstructor.FindSingleQuietMove(
                startingPosition, occupiedSquares);
            if (inferredMove == null)
            {
                inferredMove = BoardPositionReconstructor.FindSingleQuietMove(
                    startingPosition, occupiedSquares,
                    maximumSquareDifferences: 2);
            }
            if (inferredMove == null)
            {
                HashSet<string> configuredOccupiedSquares = new(StringComparer.Ordinal);
                for (char file = 'a'; file <= 'h'; file++)
                    for (char rank = '1'; rank <= '8'; rank++)
                    {
                        string square = $"{file}{rank}";
                        if (startingPosition.GetPieceAt(square) != ' ')
                            configuredOccupiedSquares.Add(square);
                    }

                int standardSquareDifferences =
                    configuredOccupiedSquares.Count(square => !occupiedSquares.Contains(square)) +
                    occupiedSquares.Count(square => !configuredOccupiedSquares.Contains(square));
                if (standardSquareDifferences <= 2)
                {
                    ResetPosition(activeStartingFen);
                    StatusChanged?.Invoke(
                        "[Position reconstructed] The visible board closely matches the configured starting position; minor square ambiguity was resolved.");
                    return true;
                }

                if (!configuredOccupiedSquares.SetEquals(occupiedSquares))
                    reconstructionIssue =
                        "The observed board differs from the configured starting FEN, but no single legal quiet move could be identified.";
                if (correctedStartingTurn && reconstructionIssue == null)
                {
                    ResetPosition(activeStartingFen);
                    StatusChanged?.Invoke(
                    "[Position corrected] The standard starting layout is visible, so White moves first.");
                    return true;
                }
                return false;
            }

            ResetPosition(activeStartingFen);
            if (!_board.MakeMove(inferredMove))
                throw new InvalidOperationException($"Could not apply reconstructed move {inferredMove}.");

            _lastIdlePositionAudit = DateTimeOffset.UtcNow;
            NotifyBoardChanged();
            StatusChanged?.Invoke(
                $"[Position reconstructed] Detected the opening move {inferredMove}; {_board.TurnSide} to move.");
            StopIfGameOver();
            return true;
        }

        private async Task<string?>
            RetryAmbiguousMoveAfterAnimationAsync(
                string candidates,
                Rectangle bounds,
                bool isWhiteView,
                CancellationToken cancellationToken)
        {
            int requiredMilliseconds = MoveAnimationStableDurationMilliseconds;
            StatusChanged?.Invoke(
                $"[Move detection] Multiple move candidates remain; waiting for the board to stay stable for {requiredMilliseconds} ms before retrying.");

            TimeSpan requiredStability = TimeSpan.FromMilliseconds(requiredMilliseconds);
            if (!await WaitForStableBoardAsync(bounds, cancellationToken, requiredStability))
            {
                StatusChanged?.Invoke(
                    "[Move detection] The board did not settle after the longer animation wait; no ambiguous move was applied.");
                return null;
            }

            using Bitmap stableBoard = CaptureBoard(bounds);
            _scanner.ResetStateTracking(stableBoard);
            if (BoardImageStillMatchesTrackedPosition(stableBoard, isWhiteView))
                return null;

            return ApplyDetectedMove(candidates, stableBoard, isWhiteView);
        }

        private bool HasMultipleMoveCandidates(string candidates)
        {
            return candidates.Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(2)
                .Count() > 1;
        }

        public bool DetectWhiteView(Bitmap boardImage)
        {
            bool isWhiteView = _scanner.DetectPlayerSideFromImage(boardImage);
            if (_lastDetectedWhiteView != isWhiteView)
            {
                _lastDetectedWhiteView = isWhiteView;
                StatusChanged?.Invoke(isWhiteView
                    ? "[Board orientation] White is at the bottom; files run a-h from left to right."
                    : "[Board orientation] Black is at the bottom; files run h-a from left to right.");
            }

            return isWhiteView;
        }

        public async Task ProcessBoardFrameAsync(Bitmap boardImage, Rectangle bounds, bool isWhiteView)
        {
            if (IsBusy) return;

            IsBusy = true;
            CancellationToken cancellationToken = _automationCancellation.Token;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                string? candidates = _scanner.ScanForStateChanges(
                    boardImage,
                    isWhiteView,
                    out IReadOnlyList<(int Rank, int File)> detectedSquares,
                    _settings.BrightnessThreshold,
                    MoveAnimationStableDurationMilliseconds,
                    _board);
                if (string.IsNullOrEmpty(candidates))
                {
                    if (_moveConfirmation.PendingMove is string pendingEngineMove)
                    {
                        if (ConfirmEngineMove(boardImage, isWhiteView))
                        {
                            NotifyBoardChanged();
                            StatusChanged?.Invoke(
                                $"[Move confirmed] {pendingEngineMove} was detected from full-board piece occupancy.");
                            if (StopIfGameOver())
                                return;
                            if (ShouldEngineMove(isWhiteView))
                                await RequestEngineMoveCoreAsync(
                                    bounds, isWhiteView, cancellationToken);
                            return;
                        }

                        if (ConfirmEngineMoveAndOpponentReply(
                                boardImage, isWhiteView, out string? recoveredOpponentMove))
                        {
                            NotifyBoardChanged();
                            StatusChanged?.Invoke(
                                $"[Move recovered] Confirmed {pendingEngineMove}, then detected opponent reply {recoveredOpponentMove}; {_board.TurnSide} to move.");
                            if (StopIfGameOver())
                                return;
                            if (ShouldEngineMove(isWhiteView))
                                await RequestEngineMoveCoreAsync(
                                    bounds, isWhiteView, cancellationToken);
                            return;
                        }

                        if (_moveConfirmation.HasStableObservation)
                            return;
                    }

                    if (detectedSquares.Count > 0)
                    {
                        string? occupancyDetectedMove =
                            ApplyDetectedMove(string.Empty, boardImage, isWhiteView);
                        if (occupancyDetectedMove != null)
                        {
                            NotifyBoardChanged();
                            _lastIdlePositionAudit = DateTimeOffset.UtcNow;
                            StatusChanged?.Invoke(
                                $"[Move confirmed] Detected {occupancyDetectedMove} from full-board piece occupancy.");
                            if (StopIfGameOver())
                                return;
                            if (ShouldEngineMove(isWhiteView))
                                await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
                            return;
                        }

                        StatusChanged?.Invoke(
                            $"[Board detection] Tracked turn: {_board.TurnSide}; bottom: " +
                            $"{(isWhiteView ? "White" : "Black")}; changed screen cells: " +
                            $"{FormatDetectedSquares(detectedSquares, isWhiteView)}; " +
                            "no move candidates could be generated.");
                    }
                    if (await AuditPositionAfterInactivityAsync(bounds, isWhiteView, cancellationToken))
                    {
                        if (StopIfGameOver())
                            return;
                        if (ShouldEngineMove(isWhiteView))
                            await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
                    }
                    ExpirePendingClickHint();
                    return;
                }

                string detectionSummary = DescribeBoardDetection(
                    detectedSquares, candidates, isWhiteView);
                StatusChanged?.Invoke($"[Board detection] {detectionSummary}");

                if (BoardImageStillMatchesTrackedPosition(boardImage, isWhiteView) &&
                    !HasUniqueLegalMoveSupportedByObservedOccupancy(
                        candidates, boardImage, isWhiteView))
                {
                    _scanner.ResetStateTracking(boardImage);
                    StatusChanged?.Invoke(
                        $"[Move ignored] Square highlights changed, but piece occupancy still matches the tracked position.{Environment.NewLine}" +
                        FormatBrightnessDiagnostics(boardImage));
                    return;
                }

                if (_moveConfirmation.PendingMove is string pendingMove)
                {
                    if (ConfirmEngineMove(boardImage, isWhiteView))
                    {
                        NotifyBoardChanged();
                        StatusChanged?.Invoke($"[Move confirmed] {pendingMove} was detected on the board.");
                        if (StopIfGameOver())
                            return;
                        if (ChessSideSelection.ShouldRunEngineAfterMove(
                                _automationActive,
                                _settings.PlayMode,
                                _settings.EngineSide,
                                isWhiteView,
                                _board.TurnSide))
                            await RequestEngineMoveCoreAsync(
                                bounds, isWhiteView, cancellationToken);
                    }
                    else
                    {
                        if (ConfirmEngineMoveAndOpponentReply(
                                boardImage, isWhiteView, out string? recoveredOpponentMove))
                        {
                            NotifyBoardChanged();
                            StatusChanged?.Invoke(
                                $"[Move recovered] Confirmed {pendingMove}, then detected opponent reply {recoveredOpponentMove}; {_board.TurnSide} to move.");
                            if (StopIfGameOver())
                                return;
                            if (_automationActive && ShouldEngineMove(isWhiteView))
                                await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
                            return;
                        }

                        if (_moveConfirmation.HasStableObservation)
                            return;

                        _scanner.ResetStateTracking(boardImage);
                        _moveConfirmation.Cancel();
                        string? observedMove =
                            ApplyDetectedMove(candidates, boardImage, isWhiteView);
                        if (observedMove == null && HasMultipleMoveCandidates(candidates))
                        {
                            observedMove = await RetryAmbiguousMoveAfterAnimationAsync(
                                candidates, bounds, isWhiteView, cancellationToken);
                        }
                        if (observedMove == null)
                        {
                            _moveConfirmation.Expect(pendingMove);
                            StatusChanged?.Invoke(
                                $"[Move not synchronized] Expected {pendingMove}, but no unique move matched. {detectionSummary} The tracked position was not changed.{Environment.NewLine}" +
                                FormatBrightnessDiagnostics(boardImage));
                            return;
                        }

                        NotifyBoardChanged();
                        StatusChanged?.Invoke(
                            $"[Move confirmed] The board shows {observedMove}, not the expected engine move {pendingMove}; tracked the displayed move.");
                        if (StopIfGameOver())
                            return;
                        if (_automationActive && ShouldEngineMove(isWhiteView))
                            await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
                    }
                    return;
                }

                string? appliedMove = ApplyDetectedMove(
                    candidates, boardImage, isWhiteView);
                if (appliedMove == null && HasMultipleMoveCandidates(candidates))
                {
                    appliedMove = await RetryAmbiguousMoveAfterAnimationAsync(
                        candidates, bounds, isWhiteView, cancellationToken);
                }

                string? clickedMove = _pendingClickedMove;
                _pendingClickedMove = null;
                if (appliedMove == null)
                {
                    appliedMove = TryAdaptiveBrightnessReanalysis(boardImage, isWhiteView);
                }

                if (appliedMove == null)
                {
                    StatusChanged?.Invoke(
                        $"[Ignored board change] No unique legal move sequence was supported by observed occupancy. {detectionSummary}{Environment.NewLine}" +
                        FormatBrightnessDiagnostics(boardImage));
                    return;
                }

                NotifyBoardChanged();
                _lastIdlePositionAudit = DateTimeOffset.UtcNow;
                StatusChanged?.Invoke(clickedMove == null
                    ? $"[Move confirmed] Detected {appliedMove} from the stable board image."
                    : string.Equals(clickedMove, appliedMove, StringComparison.OrdinalIgnoreCase)
                        ? $"[Move confirmed] Clicked move {appliedMove} appeared on the stable board."
                        : $"[Move confirmed] Board shows {appliedMove}, not clicked move {clickedMove}; tracked the displayed move.");
                if (StopIfGameOver())
                    return;
                if (ShouldEngineMove(isWhiteView))
                    await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                StatusChanged?.Invoke("[Play] Automation stopped.");
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"[Automation Pipeline Failure] {ex.Message}");
                ReportTroubleshooting("Automation", ex.Message);
            }
            finally
            {
                IsBusy = false;
            }
        }

        public void RegisterSquareClick(string square)
        {
            if (IsBusy) return;

            if (_pendingFromSquare == null)
            {
                _pendingFromSquare = square;
                return;
            }

            string move = _pendingFromSquare + square;
            _pendingFromSquare = null;
            if (!IsLegalMove(move))
            {
                _pendingFromSquare = square;
                return;
            }

            _pendingClickedMove = move;
            _pendingClickedMoveAt = DateTimeOffset.UtcNow;
            StatusChanged?.Invoke($"[Click observed] Waiting for the board to confirm {move}.");
        }

        public string RegisterObservedMove(string move)
        {
            if (IsBusy)
                throw new InvalidOperationException("Wait for the current operation before registering an opponent move.");

            move = ChessMoveNotation.Normalize(move);
            char piece = _board.GetPieceAt(move[..2]);
            if (piece == ' ')
                throw new InvalidOperationException($"There is no piece on {move[..2]}.");

            if (!_board.MakeMove(move))
                throw new InvalidOperationException(
                    $"Move {move} is not legal in the tracked position {_board.TurnSide} to move.");

            _lastIdlePositionAudit = DateTimeOffset.UtcNow;
            _pendingFromSquare = null;
            _pendingClickedMove = null;
            _moveConfirmation.Cancel();
            string mover = char.IsUpper(piece) ? "White" : "Black";
            NotifyBoardChanged();
            StatusChanged?.Invoke(
                $"[Opponent move registered] {mover} played {move}; {_board.TurnSide} to move.");
            StopIfGameOver();
            return move;
        }

        public async Task RequestEngineMoveAsync(Rectangle bounds, bool isWhiteView)
        {
            await RequestEngineMoveAsync(bounds, isWhiteView, forceCurrentTurn: false);
        }

        public async Task RequestEngineMoveOnCurrentTurnAsync(Rectangle bounds, bool isWhiteView)
        {
            await RequestEngineMoveAsync(bounds, isWhiteView, forceCurrentTurn: true);
        }

        private async Task RequestEngineMoveAsync(
            Rectangle bounds,
            bool isWhiteView,
            bool forceCurrentTurn)
        {
            if (IsBusy) return;
            if (_moveConfirmation.PendingMove != null)
            {
                StatusChanged?.Invoke(
                    $"[Move awaiting confirmation] {_moveConfirmation.PendingMove} has not yet been observed on the board.");
                return;
            }

            if (!forceCurrentTurn && !ShouldEngineMove(isWhiteView))
            {
                bool engineIsWhite = ChessSideSelection.IsWhiteAtScreenSide(
                    isWhiteView, _settings.EngineSide);
                StatusChanged?.Invoke(
                    $"[Play] Waiting for {_board.TurnSide} to move; the engine controls " +
                    $"{(engineIsWhite ? "White" : "Black")} ({_settings.EngineSide.ToLowerInvariant()}, " +
                    $"{(isWhiteView ? "White" : "Black")} at bottom).");
                return;
            }

            if (forceCurrentTurn)
                StatusChanged?.Invoke(
                    $"[Engine] Registering a move triggered a reply for {_board.TurnSide}, " +
                    "regardless of the configured engine side.");

            IsBusy = true;
            CancellationToken cancellationToken = _automationCancellation.Token;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (forceCurrentTurn || ShouldEngineMove(isWhiteView))
                    await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                StatusChanged?.Invoke("[Play] Automation stopped.");
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"[Engine Execution Failure] {ex.Message}");
                ReportTroubleshooting("Engine execution", ex.Message);
            }
            finally
            {
                IsBusy = false;
            }
        }

        public async Task<string?> GetEngineSuggestionAsync()
        {
            if (IsBusy)
                throw new InvalidOperationException("Wait for the current operation before requesting a suggestion.");

            IsBusy = true;
            try
            {
                return await GetEngineMoveSuggestionAsync(CancellationToken.None);
            }
            finally
            {
                IsBusy = false;
            }
        }

        public async Task ExecuteTypedMoveAsync(string move, Rectangle bounds, bool isWhiteView)
        {
            if (IsBusy) return;
            if (_moveConfirmation.PendingMove != null)
            {
                StatusChanged?.Invoke(
                    $"[Move awaiting confirmation] {_moveConfirmation.PendingMove} has not yet been observed on the board.");
                return;
            }
            move = ChessMoveNotation.Normalize(move);

            IsBusy = true;
            try
            {
                await SendMoveAndWaitForConfirmationAsync(
                    move,
                    bounds,
                    isWhiteView,
                    _automationActive ? _automationCancellation.Token : CancellationToken.None,
                    continueGame: _automationActive);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task RequestEngineMoveCoreAsync(
            Rectangle bounds,
            bool isWhiteView,
            CancellationToken cancellationToken)
        {
            if (StopIfGameOver())
                return;

            if (_moveConfirmation.PendingMove != null)
            {
                StatusChanged?.Invoke(
                    $"[Move awaiting confirmation] {_moveConfirmation.PendingMove} has not yet been observed on the board.");
                return;
            }

            string? move = await GetEngineMoveSuggestionAsync(cancellationToken);
            if (move == null)
                return;

            await SendMoveAndWaitForConfirmationAsync(
                move, bounds, isWhiteView, cancellationToken, continueGame: true);
        }

        private async Task<string?> GetEngineMoveSuggestionAsync(CancellationToken cancellationToken)
        {
            int skillLevel = GetSkillLevelForNextTurn();
            if (StopIfGameOver())
                return null;

            StatusChanged?.Invoke($"[Engine] Calculating a move at skill level {skillLevel}/20...");
            string enginePath = await _engine.EnsureEngineInstalledAsync(_settings.EnginePath);
            string fen = _board.GenerateFen();
            StatusChanged?.Invoke($"[FEN Query] {fen}");

            string move = await _engine.GetBestMoveAsync(
                enginePath, fen, _settings.MoveTimeMilliseconds, skillLevel, cancellationToken);
            if (move is "None" or "Error starting engine" or "(none)" or "0000")
            {
                StatusChanged?.Invoke("[Engine] No move is available for this position.");
                return null;
            }

            try
            {
                move = ChessMoveNotation.Normalize(move);
            }
            catch (ArgumentException ex)
            {
                StatusChanged?.Invoke($"[Engine error] The configured engine returned invalid move notation: {ex.Message}");
                return null;
            }

            if (!_board.ValidateMove(
                    8 - (move[1] - '0'), move[0] - 'a',
                    8 - (move[3] - '0'), move[2] - 'a'))
            {
                StatusChanged?.Invoke($"[Engine error] The configured engine returned an illegal move: {move}.");
                return null;
            }

            StatusChanged?.Invoke($"[Engine suggestion] {move} (ready to click).");
            return move;
        }

        private async Task SendMoveAndWaitForConfirmationAsync(
            string move,
            Rectangle bounds,
            bool isWhiteView,
            CancellationToken cancellationToken,
            bool continueGame)
        {
            StatusChanged?.Invoke(
                $"[Board verification] Waiting for the board to stay stable for at least {_settings.StableBoardDurationMilliseconds} ms...");
            if (!await WaitForStableBoardAsync(bounds, cancellationToken))
            {
                StatusChanged?.Invoke(
                    $"[Move blocked] The board did not stay stable for the configured duration within {BoardStabilityTimeout.TotalSeconds + _settings.StableBoardDurationMilliseconds / 1000.0:0.#} seconds. No move was sent.");
                ReportTroubleshooting(
                    "Move verification",
                    "The board did not stabilize, so no move was sent.");
                return;
            }

            using Bitmap baseline = CaptureBoard(bounds);
            int[,] baselineBrightness = _scanner.ExtractGridBrightness(baseline);
            bool unchangedSinceSynchronizedPosition =
                _synchronizedBoardBrightness != null &&
                BoardBrightnessAnalyzer.FindChangedSquares(
                    _synchronizedBoardBrightness,
                    baselineBrightness,
                    _settings.BrightnessThreshold).Count == 0;
            if (!unchangedSinceSynchronizedPosition &&
                !BoardImageStillMatchesTrackedPosition(baseline, isWhiteView))
            {
                string? recoveredMove = ApplyDetectedMove(
                    string.Empty, baseline, isWhiteView);
                _scanner.ResetStateTracking(baseline);
                if (recoveredMove == null)
                {
                    StatusChanged?.Invoke(
                        $"[Move blocked] The visible board does not match the tracked position, so {move} was not sent. " +
                        "Reset the board or load its current FEN before continuing.");
                    ReportTroubleshooting(
                        "Move verification",
                        $"The visible board did not match the tracked position before sending {move}.");
                    return;
                }

                NotifyBoardChanged();
                StatusChanged?.Invoke(string.Equals(recoveredMove, move, StringComparison.OrdinalIgnoreCase)
                    ? $"[Move confirmed] The board already shows {recoveredMove}; no additional clicks were sent."
                    : $"[Move recovered] Detected {recoveredMove} before sending {move}; the tracked position was synchronized.");
                if (StopIfGameOver())
                    return;
                if (continueGame && _automationActive && ShouldEngineMove(isWhiteView))
                    await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
                return;
            }

            _synchronizedBoardBrightness = baselineBrightness;
            _scanner.ResetStateTracking(baseline);
            bool occupancyDetected = PieceAppearanceImageSampler.TryExtractOccupiedSquares(
                baseline, _board, isWhiteView,
                out IReadOnlySet<string> observedOccupiedSquares);
            if (!occupancyDetected && !unchangedSinceSynchronizedPosition)
            {
                _moveConfirmation.Cancel();
                StatusChanged?.Invoke(
                    $"[Move blocked] Could not verify piece occupancy before clicking {move}; no clicks were sent.");
                ReportTroubleshooting(
                    "Move verification",
                    $"Piece occupancy could not be verified before sending {move}.");
                return;
            }

            if (!BoardMoveDetector.IsSourceSquareOccupied(
                    move,
                    _board,
                    occupancyDetected ? observedOccupiedSquares : null,
                    trustTrackedPosition: !occupancyDetected && unchangedSinceSynchronizedPosition))
            {
                _moveConfirmation.Cancel();
                StatusChanged?.Invoke(
                    $"[Move blocked] Source square {move[..2]} does not appear occupied on the visible board; no clicks were sent.");
                ReportTroubleshooting(
                    "Move verification",
                    $"The source square {move[..2]} did not appear occupied before sending {move}.");
                return;
            }

            if (!occupancyDetected)
            {
                StatusChanged?.Invoke(
                    $"[Board verification] Occupancy sampling was inconclusive, but the unchanged synchronized baseline confirms {move[..2]} is occupied.");
            }

            _moveConfirmation.Expect(move);
            if (!_board.ValidateMove(
                    8 - (move[1] - '0'), move[0] - 'a',
                    8 - (move[3] - '0'), move[2] - 'a'))
            {
                _moveConfirmation.Cancel();
                StatusChanged?.Invoke(
                    $"[Move blocked] {move} is no longer legal for {_board.TurnSide} to move; no clicks were sent.");
                ReportTroubleshooting(
                    "Move verification",
                    $"The engine move {move} was no longer legal for {_board.TurnSide} to move.");
                return;
            }

            StatusChanged?.Invoke(
                $"[Move validation] {move} is legal for {_board.TurnSide} to move; source {move[..2]} is occupied.");
            Point fromPoint = BoardMouseCoordinates.SquareCenter(move[..2], bounds, isWhiteView);
            Point toPoint = BoardMouseCoordinates.SquareCenter(move.Substring(2, 2), bounds, isWhiteView);
            if (!string.Equals(
                    BoardMouseCoordinates.ScreenPointToSquare(fromPoint, bounds, isWhiteView),
                    move[..2], StringComparison.Ordinal) ||
                !string.Equals(
                    BoardMouseCoordinates.ScreenPointToSquare(toPoint, bounds, isWhiteView),
                    move.Substring(2, 2), StringComparison.Ordinal))
            {
                _moveConfirmation.Cancel();
                throw new InvalidOperationException(
                    $"Calculated click targets for {move} do not map back to its source and destination squares.");
            }

            StatusChanged?.Invoke(
                $"[Click targets] {move[..2]}=({fromPoint.X},{fromPoint.Y}), " +
                $"{move.Substring(2, 2)}=({toPoint.X},{toPoint.Y}); board crop " +
                $"({bounds.X},{bounds.Y},{bounds.Width}x{bounds.Height}), " +
                $"bottom {(isWhiteView ? "White" : "Black")}; tracked {_board.TurnSide} to move.");
            bool doubleClickedQueenPromotion =
                _settings.DoubleClickQueenPromotion &&
                move.Length == 5 &&
                char.ToLowerInvariant(move[4]) == 'q';
            try
            {
                _clicker.ExecuteMoveOnScreen(
                    move, bounds, isWhiteView, _settings.DoubleClickQueenPromotion);
                StatusChanged?.Invoke(
                    $"[Click input] Sent source and destination clicks" +
                    $"{(doubleClickedQueenPromotion ? ", including a second queen-promotion destination click" : string.Empty)} " +
                    $"for {move} to " +
                    $"({fromPoint.X},{fromPoint.Y}) then ({toPoint.X},{toPoint.Y}).");
            }
            catch (Exception ex)
            {
                _moveConfirmation.Cancel();
                throw new InvalidOperationException(
                    $"Windows did not accept both mouse clicks for move {move}: {ex.Message}", ex);
            }

            StatusChanged?.Invoke($"[Move sent] {move}. Waiting for the board to show the move...");
            DateTime confirmationDeadline = DateTime.UtcNow + MoveConfirmationTimeout;
            int pollIntervalMilliseconds = Math.Max(1, 1000 / _settings.FramesPerSecond);
            while (DateTime.UtcNow < confirmationDeadline)
            {
                // Once clicks are sent, finish verification even if Play is stopped.
                // Otherwise the tracked position can remain behind the visible board.
                await Task.Delay(pollIntervalMilliseconds);
                using Bitmap currentBoard = CaptureBoard(bounds);
                string? candidates = _scanner.ScanForStateChanges(
                    currentBoard,
                    isWhiteView,
                    out IReadOnlyList<(int Rank, int File)> detectedSquares,
                    _settings.BrightnessThreshold,
                    MoveAnimationStableDurationMilliseconds,
                    _board);
                if (string.IsNullOrEmpty(candidates))
                {
                    if (ConfirmEngineMove(currentBoard, isWhiteView))
                    {
                        NotifyBoardChanged();
                        StatusChanged?.Invoke(
                            $"[Move confirmed] {move} was detected from full-board piece occupancy.");
                        if (StopIfGameOver())
                            return;
                        if (continueGame && _automationActive && ShouldEngineMove(isWhiteView))
                            await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
                        return;
                    }

                    if (ConfirmEngineMoveAndOpponentReply(
                            currentBoard, isWhiteView, out string? recoveredOpponentMove))
                    {
                        NotifyBoardChanged();
                        StatusChanged?.Invoke(
                            $"[Move recovered] Confirmed {move}, then detected opponent reply {recoveredOpponentMove}; {_board.TurnSide} to move.");
                        if (StopIfGameOver())
                            return;
                        if (continueGame && _automationActive && ShouldEngineMove(isWhiteView))
                            await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
                        return;
                    }

                    if (detectedSquares.Count > 0)
                    {
                        StatusChanged?.Invoke(
                            $"[Board detection] Tracked turn: {_board.TurnSide}; bottom: " +
                            $"{(isWhiteView ? "White" : "Black")}; changed screen cells: " +
                            $"{FormatDetectedSquares(detectedSquares, isWhiteView)}; " +
                            "no move candidates could be generated.");
                    }
                    continue;
                }

                string detectionSummary = DescribeBoardDetection(
                    detectedSquares, candidates, isWhiteView);
                StatusChanged?.Invoke($"[Board detection] {detectionSummary}");

                if (BoardImageStillMatchesTrackedPosition(currentBoard, isWhiteView) &&
                    !HasUniqueLegalMoveSupportedByObservedOccupancy(
                        candidates, currentBoard, isWhiteView))
                {
                    _scanner.ResetStateTracking(currentBoard);
                    continue;
                }

                if (ConfirmEngineMove(currentBoard, isWhiteView))
                {
                    NotifyBoardChanged();
                    StatusChanged?.Invoke($"[Move confirmed] {move} was detected on the board.");
                    if (StopIfGameOver())
                        return;
                    if (continueGame && _automationActive && ShouldEngineMove(isWhiteView))
                        await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
                    return;
                }

                if (ConfirmEngineMoveAndOpponentReply(
                        currentBoard, isWhiteView, out string? recoveredOpponentReply))
                {
                    NotifyBoardChanged();
                    StatusChanged?.Invoke(
                        $"[Move recovered] Confirmed {move}, then detected opponent reply {recoveredOpponentReply}; {_board.TurnSide} to move.");
                    if (StopIfGameOver())
                        return;
                    if (continueGame && _automationActive && ShouldEngineMove(isWhiteView))
                        await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
                    return;
                }

                if (_moveConfirmation.HasStableObservation)
                    continue;

                _moveConfirmation.Cancel();
                string? observedMove =
                    ApplyDetectedMove(candidates, currentBoard, isWhiteView);
                if (observedMove == null && HasMultipleMoveCandidates(candidates))
                {
                    observedMove = await RetryAmbiguousMoveAfterAnimationAsync(
                        candidates, bounds, isWhiteView, cancellationToken);
                }

                if (observedMove != null)
                {
                    NotifyBoardChanged();
                    StatusChanged?.Invoke(
                        $"[Move confirmed] The board shows {observedMove}, not the expected engine move {move}; tracked the displayed move.");
                    if (StopIfGameOver())
                        return;
                    if (continueGame && _automationActive && ShouldEngineMove(isWhiteView))
                        await RequestEngineMoveCoreAsync(bounds, isWhiteView, cancellationToken);
                    return;
                }

                _moveConfirmation.Expect(move);
                _scanner.ResetStateTracking(currentBoard);
            }

            _moveConfirmation.Expect(move);
            _scanner.ResetStateTracking(baseline);
            using Bitmap finalBoard = CaptureBoard(bounds);
            IReadOnlyList<(int Rank, int File)> changedSquares =
                BoardBrightnessAnalyzer.FindChangedSquares(
                    _scanner.ExtractGridBrightness(baseline),
                    _scanner.ExtractGridBrightness(finalBoard),
                    _settings.BrightnessThreshold);
            string changedSquareList = FormatDetectedSquares(changedSquares, isWhiteView);
            string finalCandidates = BoardMoveDetector.CreateExpandedCandidates(
                changedSquares, isWhiteView, _board);
            string timeoutDetectionSummary = string.IsNullOrEmpty(finalCandidates)
                ? "No move candidates could be generated."
                : DescribeBoardDetection(changedSquares, finalCandidates, isWhiteView);
            StatusChanged?.Invoke(
                $"[Move not confirmed] {move} was sent, but no matching move appeared within " +
                $"{MoveConfirmationTimeout.TotalSeconds:0} seconds. Changed crop squares: " +
                $"{(changedSquareList.Length == 0 ? "none" : changedSquareList)}. " +
                $"{timeoutDetectionSummary} Verify the crop and click targets in the log. " +
                $"The tracked position ({_board.TurnSide} to move) was not advanced.");
            StatusChanged?.Invoke(
                $"[Move pending] Still watching for {move}; a delayed board update can be confirmed without sending the move again.");
            StatusChanged?.Invoke(GameTroubleshooter.DiagnoseUnconfirmedMove(
                move,
                changedSquares.Count > 0,
                !string.IsNullOrEmpty(finalCandidates)));
        }

        private async Task<bool> WaitForStableBoardAsync(
            Rectangle bounds,
            CancellationToken cancellationToken,
            TimeSpan? requiredStableDuration = null)
        {
            TimeSpan stableDuration = requiredStableDuration ??
                TimeSpan.FromMilliseconds(_settings.StableBoardDurationMilliseconds);
            TimeSpan stabilityTimeout = BoardStabilityTimeout + stableDuration;
            var stabilityTracker = new BoardStabilityTracker(
                requiredStableFrames: 2,
                requiredStableDuration: stableDuration);
            DateTime deadline = DateTime.UtcNow + stabilityTimeout;
            int intervalMilliseconds = Math.Max(1, 1000 / _settings.FramesPerSecond);

            while (DateTime.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using Bitmap currentBoard = CaptureBoard(bounds);
                if (stabilityTracker.AddFrame(
                        _scanner.ExtractGridBrightness(currentBoard),
                        DateTimeOffset.UtcNow))
                    return true;

                await Task.Delay(intervalMilliseconds, cancellationToken);
            }

            return false;
        }

        private int GetSkillLevelForNextTurn()
        {
            if (!_settings.RandomizeStockfishSkill)
                return _settings.StockfishSkillLevel;

            _engineTurnCount++;
            if (_engineTurnCount % _settings.RandomSkillIntervalTurns == 0)
                return Random.Shared.Next(0, 21);

            return _settings.StockfishSkillLevel;
        }

        private bool ShouldEngineMove(bool isWhiteView)
            => ChessSideSelection.ShouldEngineMove(
                _settings.PlayMode, _settings.EngineSide, isWhiteView, _board.TurnSide);

        private int MoveAnimationStableDurationMilliseconds =>
            Math.Max(
                _settings.StableBoardDurationMilliseconds,
                _settings.AmbiguousMoveStableDurationMilliseconds);

        private void ReportTroubleshooting(string operation, string error)
        {
            StatusChanged?.Invoke(
                GameTroubleshooter.DiagnoseUnexpectedStop(operation, error));
        }

        private bool ConfirmEngineMove(
            Bitmap boardImage,
            bool isWhiteView)
        {
            if (_moveConfirmation.PendingMove is not string pendingMove)
                return false;

            string? occupancyMove = null;
            if (PieceAppearanceImageSampler.TryExtractOccupiedSquares(
                    boardImage, _board, isWhiteView,
                    out IReadOnlySet<string> observedOccupiedSquares))
            {
                occupancyMove = BoardMoveDetector.FindUniqueLegalMoveMatchingOccupiedSquares(
                    [pendingMove], _board, observedOccupiedSquares);
            }

            if (!_moveConfirmation.TryConfirmStable(
                    occupancyMove,
                    TimeSpan.FromMilliseconds(MoveAnimationStableDurationMilliseconds),
                    DateTimeOffset.UtcNow,
                    out string? confirmedMove) ||
                confirmedMove == null)
                return false;

            if (_board.MakeMove(confirmedMove))
            {
                _lastIdlePositionAudit = DateTimeOffset.UtcNow;
                RememberSynchronizedBoard(boardImage);
                StatusChanged?.Invoke(
                    $"[Move verification] Confirmed {confirmedMove} by comparing full-board piece occupancy.");
                return true;
            }

            _moveConfirmation.Expect(confirmedMove);
            StatusChanged?.Invoke(
                $"[Synchronization error] Occupancy matched {confirmedMove}, but it is not legal for {_board.TurnSide} to move.");
            return false;
        }

        private bool ConfirmEngineMoveAndOpponentReply(
            Bitmap boardImage,
            bool isWhiteView,
            out string? opponentMove)
        {
            opponentMove = null;
            if (_moveConfirmation.PendingMove is not string pendingMove ||
                !PieceAppearanceImageSampler.TryExtractOccupiedSquares(
                    boardImage, _board, isWhiteView,
                    out IReadOnlySet<string> observedOccupiedSquares))
                return false;

            IReadOnlyList<string>? sequence =
                BoardMoveDetector.FindUniqueTwoPlySequenceMatchingPositionWithinTolerance(
                    _board,
                    observedOccupiedSquares,
                    pendingMove,
                    maximumSquareDifferences: 4);
            if (sequence is not { Count: 2 } ||
                !string.Equals(
                    sequence[0][..4], pendingMove[..4], StringComparison.OrdinalIgnoreCase) ||
                !_moveConfirmation.TryConfirm(sequence[0][..4], out string? confirmedMove) ||
                confirmedMove == null)
                return false;

            if (!_board.MakeMove(confirmedMove) || !_board.MakeMove(sequence[1]))
                throw new InvalidOperationException(
                    $"The confirmed move sequence {confirmedMove}, {sequence[1]} could not be applied to the tracked position.");

            opponentMove = sequence[1];
            _lastIdlePositionAudit = DateTimeOffset.UtcNow;
            RememberSynchronizedBoard(boardImage);
            return true;
        }

        private string? TryAdaptiveBrightnessReanalysis(Bitmap boardImage, bool isWhiteView)
        {
            if (_synchronizedBoardBrightness == null)
                return null;

            int[,] currentBrightness = _scanner.ExtractGridBrightness(boardImage);
            if (BoardImageStillMatchesTrackedPosition(boardImage, isWhiteView))
                return null;

            if (!PieceAppearanceImageSampler.TryExtractOccupiedSquares(
                    boardImage, _board, isWhiteView,
                    out IReadOnlySet<string> observedOccupiedSquares))
                return null;

            int preferredThreshold =
                _adaptiveBrightnessThreshold ?? _settings.BrightnessThreshold;
            Dictionary<string, (int Threshold, string Candidates)> matches =
                new(StringComparer.OrdinalIgnoreCase);

            foreach (int threshold in
                     BoardBrightnessAnalyzer.CreateAdaptiveThresholds(preferredThreshold))
            {
                IReadOnlyList<(int Rank, int File)> changedSquares =
                    BoardBrightnessAnalyzer.FindChangedSquares(
                        _synchronizedBoardBrightness,
                        currentBrightness,
                        threshold);
                if (changedSquares.Count == 0)
                    continue;

                string candidates = BoardMoveDetector.CreateExpandedCandidates(
                    changedSquares, isWhiteView, _board);
                if (string.IsNullOrEmpty(candidates))
                    continue;

                string[] moveCandidates = candidates.Split('|', StringSplitOptions.RemoveEmptyEntries);
                string? move = BoardMoveDetector.FindUniqueLegalMoveMatchingOccupiedSquares(
                    moveCandidates, _board, observedOccupiedSquares);
                move ??= BoardMoveDetector.FindUniqueLegalMoveWithinSquareTolerance(
                    moveCandidates, _board, observedOccupiedSquares,
                    maximumSquareDifferences: 4);
                move ??= BoardMoveDetector.FindUniqueLegalMoveMatchingPosition(
                    _board, observedOccupiedSquares);
                if (move == null)
                    continue;

                if (!matches.ContainsKey(move))
                    matches.Add(move, (threshold, candidates));
            }

            if (matches.Count != 1)
            {
                StatusChanged?.Invoke(
                    matches.Count == 0
                        ? "[Brightness recalibration] Reanalysis found no unique legal move supported by occupancy at alternate thresholds."
                        : "[Brightness recalibration] Reanalysis found conflicting moves at alternate thresholds; tracked position was left unchanged.");
                return null;
            }

            KeyValuePair<string, (int Threshold, string Candidates)> match =
                matches.Single();
            _adaptiveBrightnessThreshold = match.Value.Threshold;
            string? appliedMove = ApplyDetectedMove(
                match.Value.Candidates,
                boardImage,
                isWhiteView);

            if (appliedMove == null)
                return null;

            StatusChanged?.Invoke(
                $"[Brightness recalibration] Threshold calibrated to {_adaptiveBrightnessThreshold.Value}; reanalyzed stable board and detected {appliedMove}.");
            _scanner.ResetStateTracking(boardImage);
            return appliedMove;
        }

        private string? ApplyDetectedMove(
            string candidates,
            Bitmap boardImage,
            bool isWhiteView)
        {
            string[] moves = candidates.Split('|', StringSplitOptions.RemoveEmptyEntries);
            if (!PieceAppearanceImageSampler.TryExtractOccupiedSquares(
                    boardImage, _board, isWhiteView,
                    out IReadOnlySet<string> observedOccupiedSquares))
                return null;

            string? move = BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
                moves, _board, observedOccupiedSquares, allowTurnMismatch: true);
            if (move != null)
            {
                if (!_board.MakeMove(move) && !_board.MakeObservedMove(move))
                    return null;

                _lastIdlePositionAudit = DateTimeOffset.UtcNow;
                RememberSynchronizedBoard(boardImage);
                return move;
            }

            move = BoardMoveDetector.FindUniqueLegalMoveMatchingOccupiedSquares(
                moves, _board, observedOccupiedSquares);
            move ??= BoardMoveDetector.FindUniqueLegalMoveMatchingPosition(
                _board, observedOccupiedSquares);
            if (move == null)
            {
                IReadOnlyList<string>? sequence =
                    BoardMoveDetector.FindUniqueTwoPlySequenceMatchingPositionWithinTolerance(
                        _board, observedOccupiedSquares,
                        requiredFirstMove: null,
                        maximumSquareDifferences: 4);
                if (sequence is { Count: 2 })
                {
                    ChessBoard verifiedPosition = new(_board.GenerateFen());
                    if (!verifiedPosition.MakeMove(sequence[0]) ||
                        !verifiedPosition.MakeMove(sequence[1]) ||
                        !_board.MakeMove(sequence[0]) ||
                        !_board.MakeMove(sequence[1]))
                        throw new InvalidOperationException(
                            $"The detected move sequence {sequence[0]}, {sequence[1]} could not be applied.");

                    _lastIdlePositionAudit = DateTimeOffset.UtcNow;
                    RememberSynchronizedBoard(boardImage);
                    return $"{sequence[0]} then {sequence[1]}";
                }

                move ??= BoardMoveDetector.FindUniqueLegalMoveWithinSquareTolerance(
                    moves, _board, observedOccupiedSquares,
                    maximumSquareDifferences: 4);
                move ??= BoardMoveDetector.FindUniqueLegalMoveMatchingPositionWithinTolerance(
                    _board, observedOccupiedSquares,
                    maximumSquareDifferences: 4);
                if (move == null)
                    return null;
            }

            if (!_board.MakeMove(move) && !_board.MakeObservedMove(move))
                return null;

            _lastIdlePositionAudit = DateTimeOffset.UtcNow;
            RememberSynchronizedBoard(boardImage);
            return move;
        }

        private async Task<bool> AuditPositionAfterInactivityAsync(
            Rectangle bounds,
            bool isWhiteView,
            CancellationToken cancellationToken)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            if (now - _lastIdlePositionAudit < IdlePositionAuditInterval)
                return false;
            _lastIdlePositionAudit = now;

            if (!await WaitForStableBoardAsync(bounds, cancellationToken))
            {
                StatusChanged?.Invoke(
                    "[Idle audit] The board did not stabilize; position was not changed. The audit will retry after another minute of inactivity.");
                return false;
            }

            using Bitmap stableBoard = CaptureBoard(bounds);
            _scanner.ResetStateTracking(stableBoard);
            if (!PieceAppearanceImageSampler.TryExtractOccupiedSquares(
                    stableBoard, _board, isWhiteView,
                    out IReadOnlySet<string> observedOccupiedSquares))
            {
                StatusChanged?.Invoke(
                    "[Idle audit] Could not reliably identify occupied squares; tracked position was left unchanged.");
                return false;
            }

            HashSet<string> trackedOccupiedSquares = GetTrackedOccupiedSquares();
            if (trackedOccupiedSquares.SetEquals(observedOccupiedSquares))
            {
                StatusChanged?.Invoke(
                    "[Idle audit] Board still matches the tracked position after one minute of inactivity.");
                return false;
            }

            string? move = BoardMoveDetector.FindUniqueLegalMoveMatchingPosition(
                _board, observedOccupiedSquares) ??
                BoardMoveDetector.FindUniqueLegalMoveMatchingPositionWithinTolerance(
                    _board, observedOccupiedSquares, maximumSquareDifferences: 4);
            if (move == null)
            {
                StatusChanged?.Invoke(
                    $"[Idle audit] Board differs from the tracked position, but no unique legal move explains it. The tracked position was not changed.{Environment.NewLine}" +
                    FormatBrightnessDiagnostics(stableBoard));
                return false;
            }

            if (!_board.MakeMove(move))
                throw new InvalidOperationException(
                    $"The unique idle-audit move {move} could not be applied to the tracked position.");

            NotifyBoardChanged();
            _lastIdlePositionAudit = DateTimeOffset.UtcNow;
            RememberSynchronizedBoard(stableBoard);
            StatusChanged?.Invoke(
                $"[Idle audit] Recovered observed move {move}; tracked position synchronized.");
            return true;
        }

        private HashSet<string> GetTrackedOccupiedSquares()
        {
            HashSet<string> occupiedSquares = new(StringComparer.Ordinal);
            for (char file = 'a'; file <= 'h'; file++)
                for (char rank = '1'; rank <= '8'; rank++)
                {
                    string square = $"{file}{rank}";
                    if (_board.GetPieceAt(square) != ' ')
                        occupiedSquares.Add(square);
                }

            return occupiedSquares;
        }

        private string DescribeBoardDetection(
            IReadOnlyList<(int Rank, int File)> detectedSquares,
            string candidates,
            bool isWhiteView)
        {
            string[] moves = candidates.Split('|', StringSplitOptions.RemoveEmptyEntries);
            return $"Tracked turn: {_board.TurnSide}; bottom: {(isWhiteView ? "White" : "Black")}; " +
                $"changed screen cells: {FormatDetectedSquares(detectedSquares, isWhiteView)}; " +
                $"changed cells generated {FormatMoveList(moves)} move candidates; moves are accepted only when legal for the tracked side to move and supported by stable piece occupancy.";
        }

        private static string FormatDetectedSquares(
            IReadOnlyList<(int Rank, int File)> changedSquares,
            bool isWhiteView)
        {
            if (changedSquares.Count == 0)
                return "none";

            return string.Join(", ", changedSquares.Select(square =>
                $"r{square.Rank + 1}c{square.File + 1}=" +
                BoardMouseCoordinates.ScreenCellToSquare(
                    square.File, square.Rank, isWhiteView)));
        }

        private static string FormatMoveList(IEnumerable<string> candidateMoves)
        {
            string[] moves = candidateMoves
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(10)
                .ToArray();
            return moves.Length switch
            {
                0 => "none",
                10 => $"{string.Join(", ", moves.Take(9))} (more...)",
                _ => string.Join(", ", moves)
            };
        }

        private bool BoardImageStillMatchesTrackedPosition(Bitmap boardImage, bool isWhiteView)
        {
            if (!PieceAppearanceImageSampler.TryExtractOccupiedSquares(
                    boardImage, _board, isWhiteView, out IReadOnlySet<string> observedSquares))
                return false;

            HashSet<string> trackedSquares = new(StringComparer.Ordinal);
            for (char file = 'a'; file <= 'h'; file++)
            {
                for (char rank = '1'; rank <= '8'; rank++)
                {
                    string square = $"{file}{rank}";
                    if (_board.GetPieceAt(square) != ' ')
                        trackedSquares.Add(square);
                }
            }

            return BoardPositionReconstructor.AreOccupancySquaresClose(
                trackedSquares, observedSquares,
                maximumSquareDifferences: 2);
        }

        private bool HasUniqueLegalMoveSupportedByObservedOccupancy(
            string candidates,
            Bitmap boardImage,
            bool isWhiteView)
        {
            if (!PieceAppearanceImageSampler.TryExtractOccupiedSquares(
                    boardImage, _board, isWhiteView,
                    out IReadOnlySet<string> observedOccupiedSquares))
                return false;

            string[] moves = candidates.Split('|', StringSplitOptions.RemoveEmptyEntries);
            if (BoardMoveDetector.FindUniqueLegalMoveMatchingOccupiedSquares(
                    moves, _board, observedOccupiedSquares) != null ||
                BoardMoveDetector.FindUniqueLegalMoveSupportedByObservedEndpoints(
                    moves, _board, observedOccupiedSquares) != null)
                return true;

            return false;
        }

        private bool IsLegalMove(string move)
        {
            if (move.Length < 4 ||
                move[0] is < 'a' or > 'h' ||
                move[1] is < '1' or > '8' ||
                move[2] is < 'a' or > 'h' ||
                move[3] is < '1' or > '8')
                return false;

            int fromFile = move[0] - 'a';
            int fromRank = 8 - (move[1] - '0');
            int toFile = move[2] - 'a';
            int toRank = 8 - (move[3] - '0');
            return _board.ValidateMove(fromRank, fromFile, toRank, toFile);
        }

        private void ExpirePendingClickHint()
        {
            if (_pendingClickedMove == null ||
                DateTimeOffset.UtcNow - _pendingClickedMoveAt <
                    TimeSpan.FromMilliseconds(_settings.StableBoardDurationMilliseconds * 4))
                return;

            StatusChanged?.Invoke(
                $"[Click not confirmed] {_pendingClickedMove} did not appear on the board; the tracked position was not advanced.");
            _pendingClickedMove = null;
        }

        private void NotifyBoardChanged()
        {
            BoardChanged?.Invoke(_board.GetDebugBoardString());
        }

        private void RememberSynchronizedBoard(Bitmap boardImage)
        {
            int[,] currentBrightness = _scanner.ExtractGridBrightness(boardImage);
            _lastSynchronizedBrightnessDebug = BoardBrightnessAnalyzer.FormatChangeDiagnostics(
                currentBrightness,
                _synchronizedBoardBrightness,
                _adaptiveBrightnessThreshold ?? _settings.BrightnessThreshold);
            _synchronizedBoardBrightness = currentBrightness;
        }

        private string FormatBrightnessDiagnostics(Bitmap boardImage)
        {
            int[,] currentBrightness = _scanner.ExtractGridBrightness(boardImage);
            return BoardBrightnessAnalyzer.FormatChangeDiagnostics(
                currentBrightness,
                _synchronizedBoardBrightness,
                _adaptiveBrightnessThreshold ?? _settings.BrightnessThreshold);
        }

        private bool StopIfGameOver()
        {
            if (!_board.Checkmate && _board.HasLegalMoveForTurn())
                return false;

            StopAutomation();
            string gameOverMessage = _board.Checkmate
                ? "[Game over] Checkmate; Play stopped."
                : "[Game over] Stalemate; Play stopped.";
            StatusChanged?.Invoke(
                $"{gameOverMessage}{Environment.NewLine}" +
                (_lastSynchronizedBrightnessDebug ?? "[Brightness cells] No verified board capture is available."));
            GameEnded?.Invoke();
            return true;
        }
    }
}