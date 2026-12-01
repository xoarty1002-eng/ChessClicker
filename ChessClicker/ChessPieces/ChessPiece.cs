using System;
using System.Collections.Generic;
using System.Text;

namespace ChessClicker.ChessPieces
{
    public enum Side
    {
        White,
        Black
    }
    public abstract class ChessPiece
    {
        public Side Color { get; set; }
        public bool HasMoved { get; set; } = false;

        protected ChessPiece(Side color) => Color = color;

        // Validates basic geometry and blocking (does NOT check if the move leaves King in check)
        public bool IsPseudoLegalMove(int startX, int startY, int endX, int endY, ChessBoard board)
        {
            if (startX < 0 || startX > 7 || startY < 0 || startY > 7 ||
                endX < 0 || endX > 7 || endY < 0 || endY > 7)
                return false;

            if (!ReferenceEquals(board.Board[startX, startY], this))
                return false;

            if (startX == endX && startY == endY)
                return false;

            ChessPiece? target = board.Board[endX, endY];
            if (target != null && target.Color == this.Color)
                return false;

            return IsValidPieceMove(startX, startY, endX, endY, board);
        }

        protected abstract bool IsValidPieceMove(int startX, int startY, int endX, int endY, ChessBoard board);

        protected bool IsPathClear(int startX, int startY, int endX, int endY, ChessPiece?[,] matrix)
        {
            int stepX = Math.Sign(endX - startX);
            int stepY = Math.Sign(endY - startY);
            int currX = startX + stepX;
            int currY = startY + stepY;

            while (currX != endX || currY != endY)
            {
                if (matrix[currX, currY] != null) return false;
                currX += stepX;
                currY += stepY;
            }
            return true;
        }
    }
}
