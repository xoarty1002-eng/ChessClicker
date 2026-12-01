namespace ChessClicker.ChessPieces
{
    public class Rook : ChessPiece
    {
        public Rook(Side color) : base(color) { }

        public override char FenSymbol => 'r';

        protected override bool IsValidPieceMove(int startX, int startY, int endX, int endY, ChessBoard board)
        {
            bool isStraight = startX == endX || startY == endY;
            return isStraight && IsPathClear(startX, startY, endX, endY, board);
        }

        protected override bool IsValidAttack(int startX, int startY, int endX, int endY, ChessBoard board) =>
            (startX == endX || startY == endY) && IsPathClear(startX, startY, endX, endY, board);
    }
}
