using ChessClicker;
using Xunit;

namespace ChessClicker.Tests;

public sealed class GameTroubleshooterTests
{
    [Fact]
    public void DiagnosesMovesWithNoVisibleBoardChanges()
    {
        string diagnosis = GameTroubleshooter.DiagnoseUnconfirmedMove(
            "f8b4", hasChangedSquares: false, hasMoveCandidates: false);

        Assert.Contains("game window was focused", diagnosis);
        Assert.Contains("click targets", diagnosis);
    }

    [Fact]
    public void DiagnosesBoardChangesThatCouldNotBeParsedAsALegalMove()
    {
        string diagnosis = GameTroubleshooter.DiagnoseUnconfirmedMove(
            "f8b4", hasChangedSquares: true, hasMoveCandidates: false);

        Assert.Contains("did not produce a legal move", diagnosis);
        Assert.Contains("calibration", diagnosis);
    }

    [Fact]
    public void DiagnosesBoardPositionsThatDoNotMatchTheSentMove()
    {
        string diagnosis = GameTroubleshooter.DiagnoseUnconfirmedMove(
            "f8b4", hasChangedSquares: true, hasMoveCandidates: true);

        Assert.Contains("opponent reply", diagnosis);
        Assert.Contains("tracked turn and FEN", diagnosis);
    }

    [Fact]
    public void PreservesTheFailureReasonWhenReportingAnUnexpectedStop()
    {
        string diagnosis = GameTroubleshooter.DiagnoseUnexpectedStop(
            "Engine execution", "engine process exited with code 1");

        Assert.Contains("engine process exited with code 1", diagnosis);
        Assert.Contains("Keep the visible board unchanged", diagnosis);
    }
}
