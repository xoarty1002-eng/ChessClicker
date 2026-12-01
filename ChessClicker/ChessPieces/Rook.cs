using System;
using System.Collections.Generic;
using System.Text;

namespace ChessClicker.ChessPieces
{
    public class Rook : ChessPiece
    {
        protected override bool IsValidPieceMove(int startX, int startY, int endX, int endY, ChessPiece?[,] board)
        {
            bool isStraight = (startX == endX || startY == endY);
            return isStraight && IsPathClear(startX, startY, endX, endY, board);
        }
    }
}
