using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ChessClicker2
{
    public enum Piece
    {
        Empty = 0,
        Pawn = 1,
        Knight = 2,
        Bishop = 3,
        Rook = 4,
        Queen = 5,
        King = 6
    }

    public class BoardModel
    {
        public int[,] Board { get; set; }

        public BoardModel()
        {
            Board = new int[8, 8];
            New();
        }
        public void MakeMove(Piece piece, int startingPointX, int startingPointY, int finishPointX, int finishPointY, bool Player)
        {
            try
            {
                Board[finishPointX, finishPointY] = Board[startingPointX, startingPointY];
            }
            catch (Exception e)
            {
               
            }
        }
        public void New()
        {
            // Clear the board
            Array.Clear(Board, 0, Board.Length);

            int[] backRank =
            {
            (int)Piece.Rook, (int)Piece.Knight, (int)Piece.Bishop, (int)Piece.Queen,
            (int)Piece.King, (int)Piece.Bishop, (int)Piece.Knight, (int)Piece.Rook
        };

            for (int col = 0; col < 8; col++)
            {
                // Black pieces at the top (rows 0 and 1)
                Board[0, col] = -backRank[col];
                Board[1, col] = -(int)Piece.Pawn;

                // White pieces at the bottom (rows 6 and 7)
                Board[6, col] = (int)Piece.Pawn;
                Board[7, col] = backRank[col];
            }
        }
    }
}
