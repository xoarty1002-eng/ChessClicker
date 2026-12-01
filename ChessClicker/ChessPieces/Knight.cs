using System;
using System.Collections.Generic;
using System.Text;

namespace ChessClicker.ChessPieces
{
    public class Knight : ChessPiece
    {
        protected override bool IsValidPieceMove(int startX, int startY, int endX, int endY, ChessPiece?[,] board)
        {
            int dx = Math.Abs(endX - startX);
            int dy = Math.Abs(endY - startY);

            // Knights jump over pieces, so no path check is needed
            return (dx == 2 && dy == 1) || (dx == 1 && dy == 2);
        }
    }
}
