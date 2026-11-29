namespace ChessClicker
{
    public static class GameTroubleshooter
    {
        public static string DiagnoseUnconfirmedMove(
            string move,
            bool hasChangedSquares,
            bool hasMoveCandidates)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(move);

            if (!hasChangedSquares && !hasMoveCandidates)
            {
                return $"[Troubleshooter] No board changes were detected after {move}. " +
                       "Check that the game window was focused, the crop covers the full board, " +
                       "and the logged source and destination click targets land inside the intended squares.";
            }

            if (!hasMoveCandidates)
            {
                return "[Troubleshooter] The board changed, but the changed cells did not produce a legal move. " +
                       "Wait for the board animation to finish, then verify the crop, calibration, orientation, " +
                       "and that no piece is obscured.";
            }

            return $"[Troubleshooter] The visible board did not confirm {move}. " +
                   "It may show a different position or include an opponent reply. Compare the visible board " +
                   "with the tracked turn and FEN; update the position only after verifying the board.";
        }

        public static string DiagnoseUnexpectedStop(string operation, string error)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(operation);
            ArgumentException.ThrowIfNullOrWhiteSpace(error);

            return $"[Troubleshooter] {operation} stopped unexpectedly: {error} " +
                   "Keep the visible board unchanged, compare it with the tracked position, and verify " +
                   "the board crop and calibration before resuming. If the problem repeats, save a screenshot and the full log.";
        }
    }
}
