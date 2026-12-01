using System;
using System.Collections.Generic;
using System.Text;

namespace ChessClicker.ChessPieces
{
    public class Pawn : ChessPiece
    {
        protected override bool IsValidPieceMove(int startX, int startY, int endX, int endY, ChessPiece?[,] board)
        {
            // White moves up (-1), Black moves down (+1)
            int direction = (Color == Side.White) ? -1 : 1;
            int startRow = (Color == Side.White) ? 6 : 1;

            int dx = endX - startX;
            int dy = Math.Abs(endY - startY);
            ChessPiece? target = board[endX, endY];

            // 1. Standard 1-square forward move
            if (dy == 0 && dx == direction && target == null)
                return true;

            // 2. Initial 2-square forward move
            if (dy == 0 && startX == startRow && dx == 2 * direction &&
                target == null && board[startX + direction, startY] == null)
                return true;

            // 3. Diagonal capture (friendly fire already blocked in base class)
            if (dy == 1 && dx == direction && target != null)
                return true;

            return false;
        }
    }
}
