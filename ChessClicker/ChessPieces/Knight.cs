namespace ChessClicker.ChessPieces
{
    public class Knight : ChessPiece
    {
        public Knight(Side color) : base(color) { }

        public override char FenSymbol => 'n';

        protected override bool IsValidPieceMove(int startX, int startY, int endX, int endY, ChessBoard board)
        {
            int dx = Math.Abs(endX - startX);
            int dy = Math.Abs(endY - startY);

            return (dx == 2 && dy == 1) || (dx == 1 && dy == 2);
        }

        protected override bool IsValidAttack(int startX, int startY, int endX, int endY, ChessBoard board) =>
            (Math.Abs(endX - startX) == 2 && Math.Abs(endY - startY) == 1) ||
            (Math.Abs(endX - startX) == 1 && Math.Abs(endY - startY) == 2);
    }
}
