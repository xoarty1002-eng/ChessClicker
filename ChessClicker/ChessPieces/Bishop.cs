namespace ChessClicker.ChessPieces
{
    public class Bishop : ChessPiece
    {
        public Bishop(Side color) : base(color) { }

        public override char FenSymbol => 'b';

        protected override bool IsValidPieceMove(int startX, int startY, int endX, int endY, ChessBoard board)
        {
            int dx = Math.Abs(endX - startX);
            int dy = Math.Abs(endY - startY);

            return dx == dy && IsPathClear(startX, startY, endX, endY, board);
        }

        protected override bool IsValidAttack(int startX, int startY, int endX, int endY, ChessBoard board) =>
            Math.Abs(endX - startX) == Math.Abs(endY - startY) &&
            IsPathClear(startX, startY, endX, endY, board);
    }
}
