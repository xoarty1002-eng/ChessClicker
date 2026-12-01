using System;
using System.Collections.Generic;
using System.Text;

namespace ChessClicker.ChessPieces
{
    public class Bishop : ChessPiece
    {
        protected override bool IsValidPieceMove(int startX, int startY, int endX, int endY, ChessPiece?[,] board)
        {
            int dx = Math.Abs(endX - startX);
            int dy = Math.Abs(endY - startY);

            return (dx == dy) && IsPathClear(startX, startY, endX, endY, board);
        }
    }
}
