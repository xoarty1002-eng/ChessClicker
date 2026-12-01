namespace ChessClicker.ChessPieces
{
    public class Queen : ChessPiece
    {
        public Queen(Side color) : base(color) { }

        public override char FenSymbol => 'q';

        protected override bool IsValidPieceMove(int startX, int startY, int endX, int endY, ChessBoard board)
        {
            int dx = Math.Abs(endX - startX);
            int dy = Math.Abs(endY - startY);

            bool isStraightOrDiagonal = dx == 0 || dy == 0 || dx == dy;
            return isStraightOrDiagonal && IsPathClear(startX, startY, endX, endY, board);
        }

        protected override bool IsValidAttack(int startX, int startY, int endX, int endY, ChessBoard board)
        {
            int dx = Math.Abs(endX - startX);
            int dy = Math.Abs(endY - startY);
            return (dx == 0 || dy == 0 || dx == dy) && IsPathClear(startX, startY, endX, endY, board);
        }
    }
}
