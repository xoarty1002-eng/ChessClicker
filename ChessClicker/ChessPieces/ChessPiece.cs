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

        public abstract char FenSymbol { get; }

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

        public bool AttacksSquare(int startX, int startY, int endX, int endY, ChessBoard board)
        {
            if (startX < 0 || startX > 7 || startY < 0 || startY > 7 ||
                endX < 0 || endX > 7 || endY < 0 || endY > 7 ||
                !ReferenceEquals(board.Board[startX, startY], this) ||
                (startX == endX && startY == endY))
                return false;

            return IsValidAttack(startX, startY, endX, endY, board);
        }

        protected abstract bool IsValidPieceMove(int startX, int startY, int endX, int endY, ChessBoard board);
        protected abstract bool IsValidAttack(int startX, int startY, int endX, int endY, ChessBoard board);

        protected bool IsPathClear(int startX, int startY, int endX, int endY, ChessBoard board)
        {
            int stepX = Math.Sign(endX - startX);
            int stepY = Math.Sign(endY - startY);
            int currX = startX + stepX;
            int currY = startY + stepY;

            while (currX != endX || currY != endY)
            {
                if (board.Board[currX, currY] != null) return false;
                currX += stepX;
                currY += stepY;
            }
            return true;
        }
    }
}
