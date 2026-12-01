using System;
using System.Collections.Generic;
using System.Text;

namespace ChessClicker
{
    public static class FenConverter
    {
        public string GenerateFen()
        {
            StringBuilder fen = new();
            for (int rank = 0; rank < 8; rank++)
            {
                int emptyCount = 0;
                for (int file = 0; file < 8; file++)
                {
                    int piece = BoardMatrix[rank, file];
                    if (piece == 0)
                        emptyCount++;
                    else
                    {
                        if (emptyCount > 0)
                        {
                            fen.Append(emptyCount);
                            emptyCount = 0;
                        }
                        fen.Append(PieceToChar(piece));
                    }
                }
                if (emptyCount > 0)
                    fen.Append(emptyCount);
                if (rank < 7)
                    fen.Append('/');
            }

            fen.Append(' ').Append(GetTurnSide()).Append(' ');
            fen.Append(TurnSide ? " w " : " b ")
               .Append("KQkq - 0 ")
               .Append(MoveCounter);
            return fen.ToString();
        }

        private void LoadFen(string fen)
        {
            string[] sections = fen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int[,] parsedBoard = new int[8, 8];
            string[] ranks = sections[0].Split('/');
            for (int rank = 0; rank < 8; rank++)
            {
                int file = 0;
                foreach (char value in ranks[rank])
                {
                    if (value is >= '1' and <= '8')
                    {
                        file += value - '0';
                    }
                    else
                    {
                        parsedBoard[rank, file++] = CharToPiece(value);
                    }
                }
            }
            TurnSide = sections[1] switch
            {
                "w" => true,
                _ => false
            };
            string castlingRights = sections[2];
            string enPassantSquare = sections[3];
            if (enPassantSquare != "-")
            {
                int file = enPassantSquare[0] - 'a';
                int targetRank = 8 - (enPassantSquare[1] - '0');
                int expectedTargetRank = TurnSide ? 2 : 5;
                int capturedPawnRank = targetRank + (TurnSide ? 1 : -1);
                int expectedPawn = TurnSide ? -1 : 1;
            }
            int halfmoveClock = sections.Length > 4 && int.TryParse(sections[4], out int hm) ? hm : 0;
            int fullmoveNumber = sections.Length > 5 && int.TryParse(sections[5], out int fm) ? fm : 1;
            BoardMatrix = parsedBoard;
            MoveCounter = fullmoveNumber;
        }

    }
}
