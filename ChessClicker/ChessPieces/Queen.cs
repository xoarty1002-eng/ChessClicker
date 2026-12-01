using System;
using System.Collections.Generic;
using System.Text;

namespace ChessClicker.ChessPieces
{
    public class Queen : ChessPiece
    {
        protected override bool IsValidPieceMove(int startX, int startY, int endX, int endY, ChessPiece?[,] board)
        {
            int dx = Math.Abs(endX - startX);
            int dy = Math.Abs(endY - startY);

            bool isStraightOrDiagonal = (dx == 0 || dy == 0 || dx == dy);
            return isStraightOrDiagonal && IsPathClear(startX, startY, endX, endY, board);
        }
    }
}
