using ChessClicker;
using Xunit;

namespace ChessClicker.Tests;

public sealed class BoardMoveDetectorTests
{
    [Fact]
    public void UsesPieceOccupancyToDisambiguateNoisySquaresAndDetectTheOtherSide()
    {
        var position = new ChessBoard(ChessBoard.StandardStartingFen);
        const string expectedMove = "h7h6";
        var observedPosition = new ChessBoard(position.GenerateFen());
        Assert.True(observedPosition.MakeObservedMove(expectedMove));

        string? detectedMove = BoardMoveDetector.FindUniqueMoveMatchingOccupiedSquares(
            ["h7h6", "g7g6", "e2e4", "h7g6"],
            position,
            GetOccupiedSquares(observedPosition));

        Assert.Equal(expectedMove, detectedMove);
    }

    [Fact]
    public void DetectsAndAppliesCustomPawnMoveWithoutCheckingChessLegality()
    {
        var trackedPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeCustomObservedMove("e2e5"));
        IReadOnlySet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);

        string? detectedMove =
            BoardMoveDetector.FindUniqueObservedMoveMatchingOccupiedSquares(
                ["e2e5"], trackedPosition, observedOccupiedSquares);

        Assert.Equal("e2e5", detectedMove);
        Assert.False(trackedPosition.ValidateMove(6, 4, 3, 4));
        Assert.True(trackedPosition.MakeCustomObservedMove(detectedMove!, observedOccupiedSquares));
        Assert.Equal('P', trackedPosition.GetPieceAt("e5"));
        Assert.Equal(' ', trackedPosition.GetPieceAt("e2"));
    }

    [Fact]
    public void DetectsBlackD7D6WhenTrackedTurnIsWhiteFromObservedBoard()
    {
        var trackedPosition = new ChessBoard("4k3/3p4/8/8/8/8/8/4K3 w - - 0 1");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.Equal("white", trackedPosition.TurnSide);
        Assert.False(trackedPosition.ValidateMove(1, 3, 2, 3));
        Assert.True(trackedPosition.ValidateMoveIgnoringTurn(1, 3, 2, 3));
        Assert.True(displayedPosition.MakeCustomObservedMove("d7d6"));

        IReadOnlyList<(int Rank, int File)> changedSquares = [(1, 3), (2, 3)];
        string[] candidates = BoardMoveDetector.CreateCandidates(
            changedSquares, isWhiteView: true, trackedPosition).Split('|');
        IReadOnlySet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        string? detectedMove =
            BoardMoveDetector.FindUniqueObservedMoveMatchingOccupiedSquares(
                candidates, trackedPosition, observedOccupiedSquares);

        Assert.Equal(new[] { "d7d6" }, candidates);
        Assert.Equal("d7d6", detectedMove);
        Assert.True(trackedPosition.MakeCustomObservedMove(detectedMove!, observedOccupiedSquares));
        Assert.Equal('p', trackedPosition.GetPieceAt("d6"));
        Assert.Equal("white", trackedPosition.TurnSide);
    }

    [Fact]
    public void CustomObservedPawnPromotionDefaultsToQueen()
    {
        var trackedPosition = new ChessBoard("4k3/P7/8/8/8/8/8/4K3 w - - 0 1");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeCustomObservedMove("a7a8"));
        IReadOnlySet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);

        string? detectedMove =
            BoardMoveDetector.FindUniqueObservedMoveMatchingOccupiedSquares(
                ["a7a8"], trackedPosition, observedOccupiedSquares);

        Assert.Equal("a7a8q", detectedMove);
        Assert.True(trackedPosition.MakeCustomObservedMove(detectedMove!, observedOccupiedSquares));
        Assert.Equal('Q', trackedPosition.GetPieceAt("a8"));
    }

    [Fact]
    public void DetectsCustomCaptureFromObservedOccupancy()
    {
        var trackedPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeCustomObservedMove("e2d7"));
        IReadOnlySet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);

        Assert.Equal("e2d7",
            BoardMoveDetector.FindUniqueObservedMoveMatchingOccupiedSquares(
                ["e2d7"], trackedPosition, observedOccupiedSquares));
    }

    [Fact]
    public void DetectsAndAppliesCastlingFromObservedPieceOccupancy()
    {
        var trackedPosition = new ChessBoard("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeCustomObservedMove("e1g1"));
        IReadOnlySet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);

        string? detectedMove =
            BoardMoveDetector.FindUniqueObservedMoveMatchingOccupiedSquares(
                ["e1g1"], trackedPosition, observedOccupiedSquares);

        Assert.Equal("e1g1", detectedMove);
        Assert.True(trackedPosition.MakeCustomObservedMove(detectedMove!, observedOccupiedSquares));
        Assert.Equal('K', trackedPosition.GetPieceAt("g1"));
        Assert.Equal('R', trackedPosition.GetPieceAt("f1"));
        Assert.Equal(' ', trackedPosition.GetPieceAt("h1"));
    }

    [Theory]
    [InlineData("f3h4")]
    [InlineData("f3e5")]
    public void DisambiguatesTwoLegalKnightMovesUsingFinalBoardOccupancy(string expectedMove)
    {
        var position = new ChessBoard(
            "rnbqk1nr/pppp1ppp/8/4p3/Pb6/5N2/2PPPPPP/RNBQKB1R b KQkq - 1 3");
        Assert.True(position.MakeMove("e5e4"));

        var displayedPosition = new ChessBoard(position.GenerateFen());
        Assert.True(displayedPosition.MakeMove(expectedMove));

        string? detectedMove = BoardMoveDetector.FindUniqueMoveMatchingOccupiedSquares(
            ["f3h4", "f3e5"],
            position,
            GetOccupiedSquares(displayedPosition));

        Assert.Equal(expectedMove, detectedMove);
    }

    [Fact]
    public void FindsUniqueLegalMoveWhenTrackedTurnIsWrong()
    {
        var position = new ChessBoard(
            "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR w KQkq - 0 1");
        string[] candidates = ["a7a6", "e4a6", "a7b6"];

        Assert.Null(BoardMoveDetector.FindUniqueLegalMove(
            candidates,
            move => IsLegalMove(position, move)));

        string? detectedMove = BoardMoveDetector.FindUniqueLegalMove(
            candidates,
            move => IsLegalIgnoringTurn(position, move));

        Assert.Equal("a7a6", detectedMove);
        Assert.True(position.MakeObservedMove(detectedMove!));
        Assert.Equal("white", position.TurnSide);
    }

    [Fact]
    public void RecoversMissedMoveFromCurrentBoardOccupancy()
    {
        var trackedPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        Assert.True(trackedPosition.MakeMove("d2d4"));

        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeObservedMove("b7b6"));

        string? detectedMove = BoardMoveDetector.FindUniqueMoveMatchingPosition(
            trackedPosition, GetOccupiedSquares(displayedPosition));

        Assert.Equal("b7b6", detectedMove);
        Assert.True(trackedPosition.MakeMove(detectedMove!));
        Assert.True(GetOccupiedSquares(trackedPosition).SetEquals(
            GetOccupiedSquares(displayedPosition)));
    }

    [Fact]
    public void ConfirmsExpectedMoveFromOccupancyWithoutBrightnessCandidates()
    {
        var trackedPosition = new ChessBoard(
            "4kb1r/pppp1ppp/8/8/8/8/PPPPPPPP/RNBQKBNR b KQ - 0 1");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("f8b4"));

        Assert.Equal(
            "f8b4",
            BoardMoveDetector.FindUniqueMoveMatchingOccupiedSquares(
                ["f8b4"], trackedPosition, GetOccupiedSquares(displayedPosition)));
        Assert.Null(BoardMoveDetector.FindUniqueMoveMatchingOccupiedSquares(
            ["f8b4"], trackedPosition, GetOccupiedSquares(trackedPosition)));
    }

    [Fact]
    public void UsesTrackedSourceOccupancyWhenSamplingFailsOnAnUnchangedVerifiedBoard()
    {
        var position = new ChessBoard(ChessBoard.StandardStartingFen);

        Assert.True(BoardMoveDetector.IsSourceSquareOccupied(
            "e2e4", position, observedOccupiedSquares: null, trustTrackedPosition: true));
        Assert.False(BoardMoveDetector.IsSourceSquareOccupied(
            "e2e4", position, observedOccupiedSquares: null, trustTrackedPosition: false));
        Assert.False(BoardMoveDetector.IsSourceSquareOccupied(
            "e4e5", position, observedOccupiedSquares: null, trustTrackedPosition: true));
    }

    [Fact]
    public void LegalOccupancyMatchingRejectsOutOfTurnMovesAndHighlightOnlyChanges()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR b KQkq - 0 1");
        var outOfTurnPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(outOfTurnPosition.MakeObservedMove("e2e4"));

        Assert.Null(BoardMoveDetector.FindUniqueLegalMoveMatchingOccupiedSquares(
            ["e2e4"], trackedPosition, GetOccupiedSquares(outOfTurnPosition)));

        var unchangedPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        IReadOnlySet<string> unchangedOccupiedSquares = GetOccupiedSquares(unchangedPosition);
        Assert.Null(BoardMoveDetector.FindUniqueLegalMoveMatchingOccupiedSquares(
            ["e2e4"], unchangedPosition, unchangedOccupiedSquares));
        Assert.Null(BoardMoveDetector.FindUniqueLegalMoveWithinSquareTolerance(
            ["e2e4"], unchangedPosition, unchangedOccupiedSquares,
            maximumSquareDifferences: 4));
    }

    [Fact]
    public void LegalOccupancyMatchingRejectsCustomIllegalMoves()
    {
        var trackedPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeCustomObservedMove("e2e5"));

        Assert.Null(BoardMoveDetector.FindUniqueLegalMoveMatchingOccupiedSquares(
            ["e2e5"], trackedPosition, GetOccupiedSquares(displayedPosition)));
    }

    [Fact]
    public void ConfirmsBlackE7E6FromBoardOccupancyAndAdvancesToWhiteTurn()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR b KQkq - 0 1");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("e7e6"));

        string? detectedMove = BoardMoveDetector.FindUniqueMoveMatchingOccupiedSquares(
            ["e7e6"], trackedPosition, GetOccupiedSquares(displayedPosition));

        Assert.Equal("e7e6", detectedMove);
        Assert.True(trackedPosition.MakeMove(detectedMove!));
        Assert.Equal("white", trackedPosition.TurnSide);
    }

    [Fact]
    public void ConfirmsUniqueLegalMoveWhenOccupancyIncludesAnExtraArtifactSquare()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR b KQkq - 0 1");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("e7e6"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Add("a3");

        Assert.Null(BoardMoveDetector.FindUniqueMoveMatchingOccupiedSquares(
            ["e7e6"], trackedPosition, observedOccupiedSquares));

        string? detectedMove = BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
            ["e7e6"], trackedPosition, observedOccupiedSquares, allowTurnMismatch: true);

        Assert.Equal("e7e6", detectedMove);
        Assert.True(trackedPosition.MakeMove(detectedMove!));
        Assert.Equal("white", trackedPosition.TurnSide);
    }

    [Fact]
    public void RecoversUniqueLegalMoveWhenAnUnrelatedOccupiedSquareIsMissing()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppp1ppp/8/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R b KQkq - 1 2");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("a7a5"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Remove("b1");
        observedOccupiedSquares.Add("g1");

        Assert.Null(BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
            ["a7a5"], trackedPosition, observedOccupiedSquares, allowTurnMismatch: true));

        string? detectedMove = BoardMoveDetector.FindUniqueLegalMoveSupportedByObservedEndpoints(
            ["a7a5"], trackedPosition, observedOccupiedSquares);

        Assert.Equal("a7a5", detectedMove);
        Assert.True(trackedPosition.MakeMove(detectedMove!));
        Assert.Equal("white", trackedPosition.TurnSide);
    }

    [Fact]
    public void ResolvesG8F6AsTheTrackedTurnLegalMove()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("g8f6"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Add("a3");

        Assert.Equal("g8f6",
            BoardMoveDetector.FindUniqueLegalObservedMoveWithinSquareTolerance(
                ["g8f6", "g8e4", "g8e2"], trackedPosition,
                observedOccupiedSquares, maximumSquareDifferences: 4));
    }

    [Fact]
    public void ResolvesD7D5FromFullPositionWhenStaleHighlightsRemain()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("d7d5"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);

        Assert.Equal("d7d5",
            BoardMoveDetector.FindUniqueObservedMoveMatchingPositionWithinTolerance(
                trackedPosition, observedOccupiedSquares,
                maximumSquareDifferences: 4));
    }

    [Fact]
    public void ResolvesD7D5WithAFewOccupancyArtifactSquares()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("d7d5"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Add("a3");
        observedOccupiedSquares.Add("h6");

        Assert.Equal("d7d5",
            BoardMoveDetector.FindUniqueObservedMoveWithinSquareTolerance(
                ["d7d5", "d7d5"], trackedPosition,
                observedOccupiedSquares, maximumSquareDifferences: 4));
    }

    [Theory]
    [InlineData("c6e5")]
    [InlineData("c6d4")]
    public void ResolvesC6ReplyAgainstD5AndE5Artifacts(string move)
    {
        var trackedPosition = new ChessBoard(
            "r1bqkbnr/p1pppppp/1pn5/3P4/8/8/PPP2PPP/RNBQKBNR b KQkq - 0 3");

        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeObservedMove(move));

        string candidates = $"{move}|d5d4|c6d5|e5d4";
        string? detectedMove = BoardMoveDetector.FindUniqueObservedMoveMatchingOccupiedSquares(
            candidates.Split('|'), trackedPosition,
            GetOccupiedSquares(displayedPosition));

        Assert.Equal(move, detectedMove);
    }

    [Fact]
    public void RejectsWhiteKnightMoveWhenBlackIsTrackedToMove()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppp1ppp/8/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R b KQkq - 0 2");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeObservedMove("f3e5"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);

        Assert.Null(BoardMoveDetector.FindUniqueObservedMoveMatchingCandidatesWithinTolerance(
            ["f3e5", "f3e5"], trackedPosition,
            observedOccupiedSquares, maximumSquareDifferences: 4));
    }

    [Fact]
    public void RejectsCandidateWhenItsSourceStillAppearsOccupied()
    {
        var trackedPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(trackedPosition);

        string? detectedMove = BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
            ["e2e4"], trackedPosition, observedOccupiedSquares, allowTurnMismatch: true);

        Assert.Null(detectedMove);
    }

    [Fact]
    public void CaptureOccupancyCanMatchWhileCapturedPieceStillAppearsOnDestination()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/ppp1pppp/8/3p4/4P3/8/PPPP1PPP/RNBQKBNR w KQkq d6 0 2");
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(trackedPosition);
        observedOccupiedSquares.Remove("e4");

        Assert.DoesNotContain("e4", observedOccupiedSquares);
        Assert.Contains("d5", observedOccupiedSquares);
        Assert.Equal("e4d5", BoardMoveDetector.FindUniqueMoveMatchingOccupiedSquares(
            ["e4d5"], trackedPosition, observedOccupiedSquares));
    }

    [Fact]
    public void DoesNotReverseNf3WhenOnlyHighlightsMakeF3g1LookLikeALegalMove()
    {
        var trackedPosition = new ChessBoard(
            "rnb1kb1r/ppp2ppp/3q4/4p3/3P4/2NB1N2/PPP2PPP/R1BQK2R b KQkq - 1 8");
        string originalFen = trackedPosition.GenerateFen();
        IReadOnlySet<string> observedOccupiedSquares = GetOccupiedSquares(trackedPosition);

        Assert.True(IsLegalIgnoringTurn(trackedPosition, "f3g1"));
        Assert.Null(BoardMoveDetector.FindUniqueMoveMatchingOccupiedSquares(
            ["f3g1"], trackedPosition, observedOccupiedSquares));
        Assert.Null(BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
            ["f3g1"], trackedPosition, observedOccupiedSquares, allowTurnMismatch: true));
        Assert.Null(BoardMoveDetector.FindUniqueLegalMoveSupportedByObservedEndpoints(
            ["f3g1"], trackedPosition, observedOccupiedSquares));
        Assert.Equal('N', trackedPosition.GetPieceAt("f3"));
        Assert.Equal(' ', trackedPosition.GetPieceAt("g1"));
        Assert.Equal(originalFen, trackedPosition.GenerateFen());
    }

    [Fact]
    public void ProcessesUniqueMoveLegalOnlyWhenIgnoringTrackedTurnDespiteOneArtifact()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeObservedMove("c7c5"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Add("a3");

        string? detectedMove = BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
            ["c7c5"], trackedPosition, observedOccupiedSquares, allowTurnMismatch: true);

        Assert.Equal("c7c5", detectedMove);
        Assert.True(trackedPosition.MakeObservedMove(detectedMove!));
        Assert.Equal("white", trackedPosition.TurnSide);
    }

    [Fact]
    public void PrefersBlackMoveWhenOnlyAnotherCandidateIsLegalIgnoringTurnDespiteMultipleArtifacts()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppp1pp1/4p3/7p/3PP3/5N2/PPP2PPP/RNBQKB1R b KQkq - 1 3");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("f7f6"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Add("a6");
        observedOccupiedSquares.Add("h7");

        Assert.True(IsLegalMove(trackedPosition, "f7f6"));
        Assert.False(IsLegalMove(trackedPosition, "f3g1"));
        Assert.True(IsLegalIgnoringTurn(trackedPosition, "f3g1"));

        string? detectedMove = BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
            ["f7f6", "f3g1"], trackedPosition, observedOccupiedSquares,
            allowTurnMismatch: true);

        Assert.Equal("f7f6", detectedMove);
    }

    [Fact]
    public void PrefersWhiteMoveWhenOnlyAnotherCandidateIsLegalIgnoringTurnDespiteMultipleArtifacts()
    {
        var trackedPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("e2e4"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Add("a3");
        observedOccupiedSquares.Add("h3");

        Assert.True(IsLegalMove(trackedPosition, "e2e4"));
        Assert.False(IsLegalMove(trackedPosition, "g8f6"));
        Assert.True(IsLegalIgnoringTurn(trackedPosition, "g8f6"));

        string? detectedMove = BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
            ["e2e4", "g8f6"], trackedPosition, observedOccupiedSquares,
            allowTurnMismatch: true);

        Assert.Equal("e2e4", detectedMove);
        Assert.True(trackedPosition.MakeMove(detectedMove!));
        Assert.Equal("black", trackedPosition.TurnSide);
    }

    [Fact]
    public void DetectsOutOfTurnKnightMoveDespiteUnrelatedOccupancyArtifact()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq e6 0 2");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeObservedMove("b8c6"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Add("a3");

        string? detectedMove = BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
            ["d2d3", "b8c6"], trackedPosition, observedOccupiedSquares,
            allowTurnMismatch: true);

        Assert.Equal("b8c6", detectedMove);
        Assert.False(trackedPosition.MakeMove(detectedMove!));
        Assert.True(trackedPosition.MakeObservedMove(detectedMove!));
        Assert.Equal("white", trackedPosition.TurnSide);
    }

    [Fact]
    public void AcceptsUniqueLegalMoveWhenLastTurnHighlightMakesItsSourceLookOccupied()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppp1pp1/4p3/7p/3PP3/5N2/PPP2PPP/RNBQKB1R b KQkq - 1 3");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("c7c5"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Add("c7");
        observedOccupiedSquares.Add("h7");

        string? detectedMove = BoardMoveDetector.FindUniqueLegalMoveForTrackedTurn(
            ["c7c5", "f3g1", "c7h7", "h7c7"], trackedPosition);

        Assert.Equal("c7c5", detectedMove);
    }

    [Theory]
    [InlineData("b8c6", "rnbqkbnr/pppp1ppp/8/4p3/3P4/5N2/PPP1PPPP/RNBQKB1R b KQkq - 1 3")]
    [InlineData("e2e4", "rnbqkbnr/pppppppp/8/8/8/5N2/PPPPPPPP/RNBQKB1R w KQkq - 1 1")]
    public void PassesSingleLegalMoveWhenCandidatesContainLastTurnHighlights(
        string move,
        string fen)
    {
        var trackedPosition = new ChessBoard(fen);
        string[] candidates =
        [
            move,
            "a1a2",
            "h8h7",
            "g1g2"
        ];

        Assert.Equal(move, BoardMoveDetector.FindUniqueLegalMoveForTrackedTurn(
            candidates, trackedPosition));
    }

    [Fact]
    public void ExpandedCandidatesIncludeLegalMovesBeyondHighlightPair()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1");
        IReadOnlyList<(int Rank, int File)> changedSquares = [(0, 6), (7, 6)];

        string candidates = BoardMoveDetector.CreateExpandedCandidates(
            changedSquares, isWhiteView: true, trackedPosition);

        Assert.Contains("g8f6", candidates.Split('|'));
        Assert.Contains("g8g1", candidates.Split('|'));
    }

    [Fact]
    public void RejectsHighlightFallbackWhenTwoLegalMovesRemain()
    {
        var trackedPosition = new ChessBoard(ChessBoard.StandardStartingFen);

        Assert.Null(BoardMoveDetector.FindUniqueLegalMoveForTrackedTurn(
            ["e2e4", "d2d4", "g1g2"], trackedPosition));
    }

    [Fact]
    public void ReversesF3g1CandidateToPassLegalG1f3Move()
    {
        var trackedPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("g1f3"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);

        Assert.Equal("g1f3",
            BoardMoveDetector.FindUniqueMoveMatchingOccupiedSquares(
                ["f3g1"], trackedPosition, observedOccupiedSquares));
        Assert.Equal("g1f3",
            BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
                ["f3g1"], trackedPosition, observedOccupiedSquares,
                allowTurnMismatch: false));
        Assert.Equal("g1f3",
            BoardMoveDetector.FindUniqueLegalMoveForTrackedTurn(
                ["f3g1"], trackedPosition));
    }

    [Fact]
    public void DetectsLoggedA7A5DespiteG1HighlightArtifact()
    {
        var trackedPosition = new ChessBoard(
            "rnq1kb1r/pp2pppp/8/3pPP2/3P4/2PQ4/PP2N1PP/RNBQK2R b KQkq - 2 10");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("a7a5"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Add("g1");

        Assert.Equal("a7a5",
            BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
                ["a7a5"], trackedPosition, observedOccupiedSquares,
                allowTurnMismatch: false));
        Assert.Equal("a7a5",
            BoardMoveDetector.FindUniqueLegalMoveSupportedByObservedEndpoints(
                ["a7a5"], trackedPosition, observedOccupiedSquares));
    }

    [Fact]
    public void IgnoresReverseOfPreviousBishopMoveWhenBlackBishopMoveMatchesBoard()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkb1r/ppp1pppp/3p4/4P3/3Pn3/3B4/PPP2PPP/RNBQK1NR b KQkq - 1 4");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("c8f5"));
        IReadOnlySet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);

        Assert.True(IsLegalIgnoringTurn(trackedPosition, "d3f1"));
        Assert.Equal("c8f5",
            BoardMoveDetector.FindUniqueMoveMatchingOccupiedSquares(
                ["d3f1", "c8f5"], trackedPosition, observedOccupiedSquares));
    }

    [Fact]
    public void RejectsReversedHighlightFallbackWhenTwoReversedMovesAreLegal()
    {
        var trackedPosition = new ChessBoard(ChessBoard.StandardStartingFen);

        Assert.Null(BoardMoveDetector.FindUniqueLegalMoveForTrackedTurn(
            ["f3g1", "e2e4"], trackedPosition));
    }

    [Fact]
    public void ProcessesWhiteMoveLegalOnlyWhenIgnoringTrackedTurnDespiteOneArtifact()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR b KQkq - 0 1");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeObservedMove("e2e4"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Add("a3");

        string? detectedMove = BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
            ["e2e4"], trackedPosition, observedOccupiedSquares, allowTurnMismatch: true);

        Assert.Equal("e2e4", detectedMove);
        Assert.True(trackedPosition.MakeObservedMove(detectedMove!));
        Assert.Equal("black", trackedPosition.TurnSide);
    }

    [Fact]
    public void DoesNotTreatTheDisplayedPositionTwoMovesAheadAsOneMissedMove()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkb1r/ppp2ppp/3p4/4N3/4P3/8/PPPP1PPP/RNBQKB1R w KQkq - 0 4");
        var displayedPosition = new ChessBoard(
            "r1bqkb1r/ppp2ppp/2np1n2/8/4P3/5N2/PPPP1PPP/RNBQKB1R w KQkq - 2 5");

        Assert.Equal(' ', displayedPosition.GetPieceAt("e5"));
        Assert.Equal('n', displayedPosition.GetPieceAt("c6"));
        Assert.False(displayedPosition.MakeMove("e5c6"));
        Assert.Null(BoardMoveDetector.FindUniqueMoveMatchingPosition(
            trackedPosition, GetOccupiedSquares(displayedPosition)));
    }

    [Fact]
    public void RecoversTheEngineMoveAndOpponentReplyInsteadOfGuessingOneLegalMove()
    {
        var trackedPosition = new ChessBoard(
            "r1bqkbnr/pppp1ppp/2n5/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R w KQkq - 2 3");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("f1b5"));
        Assert.True(displayedPosition.MakeMove("a7a6"));
        string[] noisyCandidates = ["f1a6"];

        Assert.Equal("f1a6", BoardMoveDetector.FindUniqueLegalMove(
            noisyCandidates, move => IsLegalMove(trackedPosition, move)));
        Assert.Null(BoardMoveDetector.FindUniqueMoveMatchingOccupiedSquares(
            noisyCandidates, trackedPosition, GetOccupiedSquares(displayedPosition)));
        Assert.Null(BoardMoveDetector.FindUniqueMoveSupportedByObservedOccupancy(
            noisyCandidates, trackedPosition, GetOccupiedSquares(displayedPosition),
            allowTurnMismatch: true));
        Assert.Null(BoardMoveDetector.FindUniqueLegalMoveSupportedByObservedEndpoints(
            noisyCandidates, trackedPosition, GetOccupiedSquares(displayedPosition)));

        IReadOnlyList<string>? recoveredSequence =
            BoardMoveDetector.FindUniqueTwoPlySequenceMatchingPosition(
                trackedPosition, GetOccupiedSquares(displayedPosition));

        Assert.Equal(new[] { "f1b5", "a7a6" }, recoveredSequence);
        Assert.True(trackedPosition.MakeMove(recoveredSequence![0]));
        Assert.True(trackedPosition.MakeMove(recoveredSequence[1]));
        Assert.Equal("white", trackedPosition.TurnSide);
    }

    [Fact]
    public void RecoversExpectedEngineMoveAndReplyDespiteOccupancyArtifacts()
    {
        var trackedPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        var afterEngineMove = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(afterEngineMove.MakeMove("e2e4"));
        Assert.Null(BoardMoveDetector.FindUniqueTwoPlySequenceMatchingPositionWithinTolerance(
            trackedPosition,
            GetOccupiedSquares(afterEngineMove),
            "e2e4",
            maximumSquareDifferences: 4));

        Assert.True(displayedPosition.MakeMove("e2e4"));
        Assert.True(displayedPosition.MakeMove("g8f6"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Add("g7");

        IReadOnlyList<string>? recoveredSequence =
            BoardMoveDetector.FindUniqueTwoPlySequenceMatchingPositionWithinTolerance(
                trackedPosition,
                observedOccupiedSquares,
                "e2e4",
                maximumSquareDifferences: 4);

        Assert.Equal(new[] { "e2e4", "g8f6" }, recoveredSequence);
        Assert.Null(BoardMoveDetector.FindUniqueTwoPlySequenceMatchingPositionWithinTolerance(
            trackedPosition,
            observedOccupiedSquares,
            "d2d4",
            maximumSquareDifferences: 4));
    }

    [Fact]
    public void RecoversKnightDevelopmentAndOpponentReplyAfterEngineMove()
    {
        var trackedPosition = new ChessBoard(
            "rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq e6 0 2");
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("g1f3"));
        Assert.True(displayedPosition.MakeMove("b8c6"));

        IReadOnlyList<string>? recoveredSequence =
            BoardMoveDetector.FindUniqueTwoPlySequenceMatchingPositionWithinTolerance(
                trackedPosition,
                GetOccupiedSquares(displayedPosition),
                requiredFirstMove: "g1f3",
                maximumSquareDifferences: 4);

        Assert.Equal(new[] { "g1f3", "b8c6" }, recoveredSequence);
        Assert.Equal(
            new[] { "g1f3", "b8c6" },
            BoardMoveDetector.FindUniqueTwoPlySequenceMatchingPositionWithinTolerance(
                trackedPosition,
                GetOccupiedSquares(displayedPosition),
                requiredFirstMove: null,
                maximumSquareDifferences: 4));
    }

    [Fact]
    public void RecoversAnyUniqueTwoPlyPositionWhenSingleMoveMatchingFails()
    {
        var trackedPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        var displayedPosition = new ChessBoard(trackedPosition.GenerateFen());
        Assert.True(displayedPosition.MakeMove("e2e4"));
        Assert.True(displayedPosition.MakeMove("d7d5"));
        HashSet<string> observedOccupiedSquares = GetOccupiedSquares(displayedPosition);
        observedOccupiedSquares.Add("a3");

        IReadOnlyList<string>? recoveredSequence =
            BoardMoveDetector.FindUniqueTwoPlySequenceMatchingPositionWithinTolerance(
                trackedPosition,
                observedOccupiedSquares,
                requiredFirstMove: null,
                maximumSquareDifferences: 4);

        Assert.Equal(new[] { "e2e4", "d7d5" }, recoveredSequence);
    }

    [Fact]
    public void DoesNotGuessWhenNoCandidateMatchesTheObservedOccupancy()
    {
        var position = new ChessBoard(ChessBoard.StandardStartingFen);
        var observedPosition = new ChessBoard(position.GenerateFen());
        Assert.True(observedPosition.MakeMove("g1f3"));

        string? detectedMove = BoardMoveDetector.FindUniqueMoveMatchingOccupiedSquares(
            ["b1c3", "c2c4"],
            position,
            GetOccupiedSquares(observedPosition));

        Assert.Null(detectedMove);
    }

    [Fact]
    public void DetectsUniqueCheckmateDespiteOtherChangedSquareCandidates()
    {
        var position = new ChessBoard(ChessBoard.StandardStartingFen);
        Assert.True(position.MakeMove("f2f3"));
        Assert.True(position.MakeMove("e7e5"));
        Assert.True(position.MakeMove("g2g4"));

        string? detectedMove = BoardMoveDetector.FindUniqueCheckmatingMove(
            ["d8h4", "d8g5", "e8e7", "a7a6"],
            position);

        Assert.Equal("d8h4", detectedMove);
        Assert.False(position.Checkmate);

        Assert.True(position.MakeMove(detectedMove!));
        Assert.True(position.Checkmate);
    }

    [Theory]
    [InlineData("c1h6")]
    [InlineData("f1a6")]
    [InlineData("c8h3")]
    public void DetectsLongDiagonalBishopMoves(string move)
    {
        ChessBoard position = move switch
        {
            "c1h6" => new("4k3/8/8/8/8/8/8/2B1K3 w - - 0 1"),
            "f1a6" => new("4k3/8/8/8/8/8/8/4KB2 w - - 0 1"),
            "c8h3" => new("2b1k3/8/8/8/8/8/8/4K3 b - - 0 1"),
            _ => throw new ArgumentOutOfRangeException(nameof(move))
        };

        string[] candidates = [move, "e1e3"];
        string? detectedMove = BoardMoveDetector.FindUniqueLegalMove(
            candidates, candidate => IsLegalMove(position, candidate));

        Assert.Equal(move, detectedMove);
    }

    [Theory]
    [InlineData("c1h6", "4k3/8/8/8/8/8/8/2B1K3 w - - 0 1")]
    [InlineData("f1a6", "4k3/8/8/8/8/8/8/4KB2 w - - 0 1")]
    [InlineData("c8h3", "2b1k3/8/8/8/8/8/8/4K3 b - - 0 1")]
    public void FindsBishopMoveFromWholeBoardWhenChangedSquaresDoNotGenerateCandidates(
        string move,
        string trackedFen)
    {
        var trackedPosition = new ChessBoard(trackedFen);
        var displayedPosition = new ChessBoard(trackedFen);
        Assert.True(displayedPosition.MakeMove(move));

        string? detectedMove = BoardMoveDetector.FindUniqueMoveMatchingPosition(
            trackedPosition, GetOccupiedSquares(displayedPosition));

        Assert.Equal(move, detectedMove);
    }

    [Fact]
    public void DetectsTheRookMateShownInTheWindowsScreenshot()
    {
        var position = new ChessBoard(
            "r2q1bnr/1p2p1kp/n1p5/p3pP1Q/3PN3/7P/7P/4K2R w - - 0 1");

        string? detectedMove = BoardMoveDetector.FindUniqueCheckmatingMove(
            ["h1g1", "d4d5", "e4f6", "h5h6"],
            position);

        Assert.Equal("h1g1", detectedMove);
        Assert.True(position.MakeMove(detectedMove!));
        Assert.True(position.Checkmate);
    }

    private static HashSet<string> GetOccupiedSquares(ChessBoard position)
    {
        HashSet<string> occupiedSquares = new(StringComparer.Ordinal);
        for (char file = 'a'; file <= 'h'; file++)
            for (char rank = '1'; rank <= '8'; rank++)
            {
                string square = $"{file}{rank}";
                if (position.GetPieceAt(square) != ' ')
                    occupiedSquares.Add(square);
            }

        return occupiedSquares;
    }

    private static bool IsLegalMove(ChessBoard position, string move) =>
        position.ValidateMove(
            8 - (move[1] - '0'), move[0] - 'a',
            8 - (move[3] - '0'), move[2] - 'a');

    private static bool IsLegalIgnoringTurn(ChessBoard position, string move) =>
        position.ValidateMoveIgnoringTurn(
            8 - (move[1] - '0'), move[0] - 'a',
            8 - (move[3] - '0'), move[2] - 'a');
}
