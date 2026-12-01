namespace ChessClicker.ChessPieces
{
    public class King : ChessPiece
    {
        public King(Side color) : base(color) { }

        public override char FenSymbol => 'k';

        public static bool IsKingInCheck(ChessBoard board, Side side)
        {
            for (int rank = 0; rank < 8; rank++)
            for (int file = 0; file < 8; file++)
                if (board.Board[rank, file] is King king && king.Color == side)
                    return IsSquareAttacked(board, rank, file, side == Side.White ? Side.Black : Side.White);
            return false;
        }

        public static bool IsSquareAttacked(ChessBoard board, int targetRank, int targetFile, Side bySide)
        {
            for (int rank = 0; rank < 8; rank++)
            for (int file = 0; file < 8; file++)
                if (board.Board[rank, file] is { } piece && piece.Color == bySide &&
                    piece.AttacksSquare(rank, file, targetRank, targetFile, board))
                    return true;
            return false;
        }

        protected override bool IsValidPieceMove(int startX, int startY, int endX, int endY, ChessBoard board)
        {
            int dx = Math.Abs(endX - startX);
            int dy = Math.Abs(endY - startY);

            return dx <= 1 && dy <= 1;
        }

        protected override bool IsValidAttack(int startX, int startY, int endX, int endY, ChessBoard board) =>
            Math.Abs(endX - startX) <= 1 && Math.Abs(endY - startY) <= 1;
    }
}
