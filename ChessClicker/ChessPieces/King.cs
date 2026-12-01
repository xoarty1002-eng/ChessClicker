namespace ChessClicker.ChessPieces
{
    public class King : ChessPiece
    {
        public King(Side color) : base(color) { }

        public override char FenSymbol => 'k';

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
