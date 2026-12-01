using ChessClicker.ChessPieces;

namespace ChessClicker
{
    public class ChessBoard
    {
        public ChessPiece?[,] Board { get; set; }
        public int MoveCounter { get; set; }
        public int DrawCounter { get; set; }
        public bool PlayerSide { get; set; }
        public bool TurnSide { get; set; }
        public bool IsCheck { get; set; }
        public bool IsCheckMate { get; set; }
        public bool IsDraw { get; set; }
        public int PenDouble { get; set; }
        public string Moves { get; set; }
        public ChessBoard(bool side)
        {
            CreateBoard(side);
            Board = new ChessPiece?[8, 8];

        }
        public enum Side
        {
            None = 0,
            White = 1,
            Black = -1
        }
        public enum PieceType
        {
            None = 0,
            Pawn = 1,
            Knight = 2,
            Bishop = 3,
            Rook = 4,
            Queen = 5,
            King = 6
        }
        public void CreateBoard(bool side)
        {
                Board = new int[8, 8];
                SetupStandardPieces();
                TurnSide = side;
                MoveCounter = 1;
        }
        private static int Encode(Side side, PieceType piece) => (int)side * (int)piece;
        private static char PieceToChar(int code)
        {
            if (code == 0)
                throw new ArgumentException("Empty square (0) cannot be mapped to a piece character.", nameof(code));

            char pieceChar = (PieceType)Math.Abs(code) switch
            {
                PieceType.Pawn => 'p',
                PieceType.Knight => 'n',
                PieceType.Bishop => 'b',
                PieceType.Rook => 'r',
                PieceType.Queen => 'q',
                PieceType.King => 'k',
                _ => throw new ArgumentOutOfRangeException(nameof(code), $"Invalid piece code: {code}")
            };

            return code > 0 ? char.ToUpperInvariant(pieceChar) : pieceChar;
        }

        private static int CharToPiece(char c)
        {
            Side side = char.IsUpper(c) ? Side.White : Side.Black;
            PieceType type = char.ToLowerInvariant(c) switch
            {
                'p' => PieceType.Pawn,
                'n' => PieceType.Knight,
                'b' => PieceType.Bishop,
                'r' => PieceType.Rook,
                'q' => PieceType.Queen,
                'k' => PieceType.King,
                _ => throw new FormatException($"Invalid FEN piece: '{c}'")
            };

            return Encode(side, type);
        }

        private void SetupStandardPieces()
        {
            Board[0, 0] = Encode(Side.Black, PieceType.Rook);
            Board[0, 7] = Encode(Side.Black, PieceType.Rook);
            Board[0, 1] = Encode(Side.Black, PieceType.Knight);
            Board[0, 6] = Encode(Side.Black, PieceType.Knight);
            Board[0, 2] = Encode(Side.Black, PieceType.Bishop);
            Board[0, 5] = Encode(Side.Black, PieceType.Bishop);
            Board[0, 3] = Encode(Side.Black, PieceType.Queen);
            Board[0, 4] = Encode(Side.Black, PieceType.King);
            for (int file = 0; file < 8; file++)
                Board[1, file] = Encode(Side.Black, PieceType.Pawn);

            Board[7, 0] = Encode(Side.White, PieceType.Rook);
            Board[7, 7] = Encode(Side.White, PieceType.Rook);
            Board[7, 1] = Encode(Side.White, PieceType.Knight);
            Board[7, 6] = Encode(Side.White, PieceType.Knight);
            Board[7, 2] = Encode(Side.White, PieceType.Bishop);
            Board[7, 5] = Encode(Side.White, PieceType.Bishop);
            Board[7, 3] = Encode(Side.White, PieceType.Queen);
            Board[7, 4] = Encode(Side.White, PieceType.King);
            for (int file = 0; file < 8; file++)
                Board[6, file] = Encode(Side.White, PieceType.Pawn);
        }

        private static Side GetPieceSide(int piece) => piece switch
        {
            > 0 => Side.White,
            < 0 => Side.Black,
            _ => throw new ArgumentException("Empty square (0) has no side.", nameof(piece))
        };

        public string GetTurnSide() => TurnSide ? "w" : "b";
        private void MakeMove(int fromRank, int fromFile, int toRank, int toFile)
        {
            var piece = Board[fromRank, fromFile];
            if (Math.Abs(piece) == (int)PieceType.Pawn && toRank is 0 or 7)
            {
                piece = Encode(GetPieceSide(piece), PieceType.Queen);
            }
            Board[toRank, toFile] = piece;
            Board[fromRank, fromFile] = 0;
            MoveCounter++;
            TurnSide = !TurnSide;
        }
        private bool ValidateMove(int fromRank, int fromFile, int toRank, int toFile)
        {
            var piece = Board[fromRank, fromFile];
            Side pieceSide = GetPieceSide(piece);
            Side activeSide = TurnSide ? Side.White : Side.Black;
            if (pieceSide != activeSide)
                return false;
            int targetPiece = Board[toRank, toFile];
            if (targetPiece != 0 && GetPieceSide(targetPiece) == pieceSide)
                return false;

            // 4. Pseudo-legal piece movement & path clearance
            if (!IsPseudoLegalMove(fromRank, fromFile, toRank, toFile, piece))
                return false;

            // 5. Simulate move to ensure own King is not left in check
            return !LeavesKingInCheck(fromRank, fromFile, toRank, toFile, pieceSide);
        }

        private static bool IsInsideBoard(int rank, int file) =>
            rank is >= 0 and < 8 && file is >= 0 and < 8;

        private bool IsPseudoLegalMove(int fromRank, int fromFile, int toRank, int toFile, int piece)
        {
            int rankDiff = toRank - fromRank;
            int fileDiff = toFile - fromFile;
            int absRank = Math.Abs(rankDiff);
            int absFile = Math.Abs(fileDiff);
            Side side = GetPieceSide(piece);
            PieceType type = (PieceType)Math.Abs(piece);
            int targetPiece = Board[toRank, toFile];

            switch (type)
            {
                case PieceType.Pawn:
                    {
                        int dir = side == Side.White ? -1 : 1;
                        int startRank = side == Side.White ? 6 : 1;

                        // Single step forward
                        if (fileDiff == 0 && rankDiff == dir && targetPiece == 0)
                            return true;

                        // Double step from starting rank
                        if (fileDiff == 0 && fromRank == startRank && rankDiff == 2 * dir &&
                            targetPiece == 0 && Board[fromRank + dir, fromFile] == 0)
                            return true;

                        // Diagonal capture (standard or en-passant)
                        if (absFile == 1 && rankDiff == dir)
                        {
                            if (targetPiece != 0)
                                return true;

                            if (!string.IsNullOrEmpty(_enPassantSquare) && _enPassantSquare != "-")
                            {
                                int epFile = _enPassantSquare - 'a';
                                int epRank = 8 - (_enPassantSquare - '0');
                                if (toRank == epRank && toFile == epFile)
                                    return true;
                            }
                        }
                        return false;
                    }

                case PieceType.Knight:
                    return (absRank == 2 && absFile == 1) || (absRank == 1 && absFile == 2);

                case PieceType.Bishop:
                    return absRank == absFile && IsPathClear(fromRank, fromFile, toRank, toFile);

                case PieceType.Rook:
                    return (rankDiff == 0 || fileDiff == 0) && IsPathClear(fromRank, fromFile, toRank, toFile);

                case PieceType.Queen:
                    return (rankDiff == 0 || fileDiff == 0 || absRank == absFile) &&
                           IsPathClear(fromRank, fromFile, toRank, toFile);

                case PieceType.King:
                    {
                        if (absRank <= 1 && absFile <= 1)
                            return true;

                        // Castling (2 squares horizontally on back rank)
                        if (rankDiff == 0 && absFile == 2)
                            return CanCastle(side, toFile == 6);

                        return false;
                    }

                default:
                    return false;
            }
        }

        private bool IsPathClear(int fromRank, int fromFile, int toRank, int toFile)
        {
            int rankStep = Math.Sign(toRank - fromRank);
            int fileStep = Math.Sign(toFile - fromFile);

            int currentRank = fromRank + rankStep;
            int currentFile = fromFile + fileStep;

            while (currentRank != toRank || currentFile != toFile)
            {
                if (Board[currentRank, currentFile] != 0)
                    return false;

                currentRank += rankStep;
                currentFile += fileStep;
            }

            return true;
        }

        private bool CanCastle(Side side, bool kingside)
        {
            int backRank = side == Side.White ? 7 : 0;
            char rightChar = side == Side.White
                ? (kingside ? 'K' : 'Q')
                : (kingside ? 'k' : 'q');

            if (string.IsNullOrEmpty(_castlingRights) || !_castlingRights.Contains(rightChar))
                return false;

            int rookFile = kingside ? 7 : 0;
            int expectedRook = Encode(side, PieceType.Rook);
            if (Board[backRank, rookFile] != expectedRook)
                return false;

            // Squares between King and Rook must be empty
            int step = kingside ? 1 : -1;
            for (int f = 4 + step; f != rookFile; f += step)
            {
                if (Board[backRank, f] != 0)
                    return false;
            }

            // King cannot be in check, pass through check, or land in check
            Side opponent = side == Side.White ? Side.Black : Side.White;
            if (IsSquareAttacked(backRank, 4, opponent) ||
                IsSquareAttacked(backRank, 4 + step, opponent) ||
                IsSquareAttacked(backRank, 4 + 2 * step, opponent))
            {
                return false;
            }

            return true;
        }

        private bool LeavesKingInCheck(int fromRank, int fromFile, int toRank, int toFile, Side side)
        {
            int movingPiece = Board[fromRank, fromFile];
            int capturedPiece = Board[toRank, toFile];
            int epCapturedRank = -1;
            int epCapturedPiece = 0;

            // Handle temporary en-passant pawn removal
            if (Math.Abs(movingPiece) == (int)PieceType.Pawn &&
                fromFile != toFile && capturedPiece == 0)
            {
                epCapturedRank = fromRank;
                epCapturedPiece = Board[epCapturedRank, toFile];
                Board[epCapturedRank, toFile] = 0;
            }

            // Apply temporary move
            Board[toRank, toFile] = movingPiece;
            Board[fromRank, fromFile] = 0;

            // Locate own King
            int kingCode = Encode(side, PieceType.King);
            int kingRank = -1, kingFile = -1;
            for (int r = 0; r < 8; r++)
            {
                for (int f = 0; f < 8; f++)
                {
                    if (Board[r, f] == kingCode)
                    {
                        kingRank = r;
                        kingFile = f;
                        break;
                    }
                }
                if (kingRank != -1) break;
            }

            Side opponent = side == Side.White ? Side.Black : Side.White;
            bool inCheck = kingRank != -1 && IsSquareAttacked(kingRank, kingFile, opponent);

            // Undo temporary move
            Board[fromRank, fromFile] = movingPiece;
            Board[toRank, toFile] = capturedPiece;
            if (epCapturedRank != -1)
                Board[epCapturedRank, toFile] = epCapturedPiece;

            return inCheck;
        }

        private bool IsSquareAttacked(int targetRank, int targetFile, Side bySide)
        {
            for (int r = 0; r < 8; r++)
            {
                for (int f = 0; f < 8; f++)
                {
                    int attacker = Board[r, f];
                    if (attacker == 0 || GetPieceSide(attacker) != bySide)
                        continue;

                    int rankDiff = targetRank - r;
                    int fileDiff = targetFile - f;
                    int absRank = Math.Abs(rankDiff);
                    int absFile = Math.Abs(fileDiff);
                    PieceType type = (PieceType)Math.Abs(attacker);

                    switch (type)
                    {
                        case PieceType.Pawn:
                            int dir = bySide == Side.White ? -1 : 1;
                            if (rankDiff == dir && absFile == 1)
                                return true;
                            break;

                        case PieceType.Knight:
                            if ((absRank == 2 && absFile == 1) || (absRank == 1 && absFile == 2))
                                return true;
                            break;

                        case PieceType.Bishop:
                            if (absRank == absFile && IsPathClear(r, f, targetRank, targetFile))
                                return true;
                            break;

                        case PieceType.Rook:
                            if ((rankDiff == 0 || fileDiff == 0) && IsPathClear(r, f, targetRank, targetFile))
                                return true;
                            break;

                        case PieceType.Queen:
                            if ((rankDiff == 0 || fileDiff == 0 || absRank == absFile) &&
                                IsPathClear(r, f, targetRank, targetFile))
                                return true;
                            break;

                        case PieceType.King:
                            if (absRank <= 1 && absFile <= 1)
                                return true;
                            break;
                    }
                }
            }

            return false;
        }
    }
}
