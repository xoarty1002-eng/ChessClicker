using ChessClicker;
using Xunit;

namespace ChessClicker.Tests;

public sealed class BoardPositionReconstructorTests
{
    [Fact]
    public void CorrectsBlackToMoveWhenTheBoardIsStillInTheStandardStartingLayout()
    {
        const string blackToMove =
            "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR b KQkq - 0 1";

        Assert.True(BoardPositionReconstructor.TryCorrectStandardStartingTurn(
            blackToMove, out string correctedFen));
        Assert.Equal(ChessBoard.StandardStartingFen, correctedFen);
    }

    [Fact]
    public void PreservesBlackToMoveForNonStartingPositions()
    {
        const string blackToMove =
            "rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1";

        Assert.False(BoardPositionReconstructor.TryCorrectStandardStartingTurn(
            blackToMove, out string unchangedFen));
        Assert.Equal(blackToMove, unchangedFen);
    }

    [Fact]
    public void ReconstructsOneOpeningPawnMoveFromOccupiedSquares()
    {
        var startingPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        HashSet<string> observed = GetOccupiedSquares(startingPosition);
        observed.Remove("e2");
        observed.Add("e4");

        Assert.Equal(
            "e2e4",
            BoardPositionReconstructor.FindSingleQuietMove(startingPosition, observed));
    }

    [Fact]
    public void DetectsStandardLayoutOnlyWhenEdgeRanksCarryThePieces()
    {
        double[,] standard = new double[8, 8];
        for (int rank = 0; rank < 8; rank++)
            for (int file = 0; file < 8; file++)
                standard[rank, file] = rank is 0 or 1 or 6 or 7 ? 40 : 4;

        Assert.True(PieceOccupancyAnalyzer.HasStartingLayoutScores(standard, 32));

        standard[4, 4] = 40;
        standard[6, 4] = 4;
        Assert.False(PieceOccupancyAnalyzer.HasStartingLayoutScores(standard, 32));
    }

    [Fact]
    public void RecognizesStandardLayoutWithMinorAmbiguity()
    {
        HashSet<string> observed = GetOccupiedSquares(
            new ChessBoard(ChessBoard.StandardStartingFen));
        observed.Remove("h1");
        observed.Add("h3");

        Assert.True(BoardPositionReconstructor.IsStandardStartingLayout(observed));
    }

    [Fact]
    public void ReconstructsOpeningMoveWithOneOccupancyAmbiguity()
    {
        var startingPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        HashSet<string> observed = GetOccupiedSquares(startingPosition);
        observed.Remove("e2");
        observed.Add("e4");
        observed.Remove("h1");
        observed.Add("h3");

        Assert.Equal("e2e4",
            BoardPositionReconstructor.FindSingleQuietMove(
                startingPosition, observed, maximumSquareDifferences: 2));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void LimitsTrackedPositionAmbiguity(int extraDifferences, bool expected)
    {
        HashSet<string> tracked = ["a1", "b1", "c1"];
        HashSet<string> observed = new(tracked, StringComparer.Ordinal);
        if (extraDifferences > 0)
            observed.Remove("a1");
        if (extraDifferences > 1)
            observed.Remove("b1");
        if (extraDifferences > 2)
            observed.Add("h8");

        Assert.Equal(expected,
            BoardPositionReconstructor.AreOccupancySquaresClose(
                tracked, observed, maximumSquareDifferences: 2));
    }

    [Fact]
    public void ReconstructsOneMoveForBlackWhenBlackIsToMove()
    {
        var startingPosition = new ChessBoard(
            "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR b KQkq - 0 1");
        HashSet<string> observed = GetOccupiedSquares(startingPosition);
        observed.Remove("e7");
        observed.Add("e5");

        Assert.Equal(
            "e7e5",
            BoardPositionReconstructor.FindSingleQuietMove(startingPosition, observed));
    }

    [Fact]
    public void DoesNotGuessWhenObservedPositionContainsMoreThanOneMove()
    {
        var startingPosition = new ChessBoard(ChessBoard.StandardStartingFen);
        HashSet<string> observed = GetOccupiedSquares(startingPosition);
        observed.Remove("e2");
        observed.Add("e4");
        observed.Remove("d2");
        observed.Add("d4");

        Assert.Null(
            BoardPositionReconstructor.FindSingleQuietMove(startingPosition, observed));
    }

    [Fact]
    public void SelectsTheExpectedNumberOfSquaresOnlyWhenTheScoreGapIsClear()
    {
        double[,] scores = new double[8, 8];
        for (int rank = 0; rank < 8; rank++)
            for (int file = 0; file < 8; file++)
                scores[rank, file] = 4;
        for (int index = 0; index < 32; index++)
            scores[index / 8, index % 8] = 30;

        Assert.True(PieceOccupancyAnalyzer.TrySelectOccupiedSquares(
            scores, occupiedSquareCount: 32, minimumSeparation: 8, out bool[,] occupied));
        Assert.Equal(32, CountOccupied(occupied));

        scores[4, 0] = 25;
        Assert.False(PieceOccupancyAnalyzer.TrySelectOccupiedSquares(
            scores, occupiedSquareCount: 32, minimumSeparation: 8, out _));
    }

    [Fact]
    public void SelectsTopScoresWhenASeparationIsNotAvailable()
    {
        double[,] scores = new double[8, 8];
        for (int index = 0; index < 32; index++)
            scores[index / 8, index % 8] = 20;

        Assert.True(PieceOccupancyAnalyzer.TrySelectTopOccupiedSquares(
            scores, 32, out bool[,] occupied));
        Assert.Equal(32, CountOccupied(occupied));
    }

    [Fact]
    public void SelectsExactConfiguredCountBeforeNeighboringCounts()
    {
        double[,] scores = new double[8, 8];
        for (int index = 0; index < 32; index++)
            scores[index / 8, index % 8] = 20;
        scores[4, 0] = 19;

        Assert.True(PieceOccupancyAnalyzer.TrySelectOccupiedSquares(
            scores, 32, 32, minimumSeparation: 1, out bool[,] exact));
        Assert.Equal(32, CountOccupied(exact));

        Assert.True(PieceOccupancyAnalyzer.TrySelectOccupiedSquares(
            scores, 30, 34, minimumSeparation: 1, out bool[,] range));
        Assert.True(CountOccupied(range) is >= 30 and <= 34);
    }

    [Fact]
    public void DoesNotTreatAnEmptyBoardAsTheConfiguredStartingPosition()
    {
        double[,] emptyBoardScores = new double[8, 8];

        Assert.False(PieceOccupancyAnalyzer.TrySelectOccupiedSquares(
            emptyBoardScores,
            minimumOccupiedSquareCount: 31,
            maximumOccupiedSquareCount: 32,
            minimumSeparation: 8,
            out _));
    }

    private static HashSet<string> GetOccupiedSquares(ChessBoard board)
    {
        HashSet<string> occupied = new(StringComparer.Ordinal);
        for (char file = 'a'; file <= 'h'; file++)
            for (char rank = '1'; rank <= '8'; rank++)
            {
                string square = $"{file}{rank}";
                if (board.GetPieceAt(square) != ' ')
                    occupied.Add(square);
            }

        return occupied;
    }

    private static int CountOccupied(bool[,] occupied)
    {
        int count = 0;
        for (int rank = 0; rank < 8; rank++)
            for (int file = 0; file < 8; file++)
                if (occupied[rank, file])
                    count++;
        return count;
    }
}
