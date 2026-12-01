using System.Text;
using ChessClicker.ChessPieces;

namespace ChessClicker
{
    public class ChessBoard
    {
        public const string StandardStartingFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

        private string _castlingRights = "KQkq";
        private string _enPassantSquare = "-";
        private int _halfmoveClock;
        private Side _turn = Side.White;

        public ChessPiece?[,] Board { get; set; } = new ChessPiece?[8, 8];
        public int MoveCounter { get; private set; } = 1;
        public int DrawCounter => _halfmoveClock;
        public bool PlayerSide { get; set; }
        internal string CastlingRights => _castlingRights;
        internal string EnPassantSquare => _enPassantSquare;
        internal int HalfmoveClock => _halfmoveClock;
        public string TurnSide => _turn == Side.White ? "white" : "black";
        public bool Check => IsKingInCheck(_turn);
        public bool Checkmate => Check && !HasLegalMoveForTurn();
        public bool IsCheck => Check;
        public bool IsCheckMate => Checkmate;
        public bool IsDraw => !Check && !HasLegalMoveForTurn();
        public int PenDouble => _enPassantSquare == "-" ? 0 : _enPassantSquare[0] - 'a';
        public string Moves { get; private set; } = string.Empty;

        public ChessBoard(bool side)
        {
            PlayerSide = side;
            CreateBoard(side);
        }

        public ChessBoard(string fen)
        {
            LoadFen(fen);
        }

        public void CreateBoard(bool side)
        {
            Board = new ChessPiece?[8, 8];
            _turn = side ? Side.White : Side.Black;
            _castlingRights = "KQkq";
            _enPassantSquare = "-";
            _halfmoveClock = 0;
            MoveCounter = 1;
            Moves = string.Empty;

            ChessPiece[] backRank =
            [
                new Rook(Side.Black), new Knight(Side.Black), new Bishop(Side.Black), new Queen(Side.Black),
                new King(Side.Black), new Bishop(Side.Black), new Knight(Side.Black), new Rook(Side.Black)
            ];
            for (int file = 0; file < 8; file++)
            {
                Board[0, file] = backRank[file];
                Board[1, file] = new Pawn(Side.Black);
                Board[6, file] = new Pawn(Side.White);
                Board[7, file] = FenConverter.CreatePiece("RNBQKBNR"[file], Side.White);
            }
        }

        public void CreateBoard(string fen) => LoadFen(fen);

        public string GetTurnSide() => _turn == Side.White ? "w" : "b";

        public char GetPieceAt(string square)
        {
            (int rank, int file) = ParseSquare(square);
            ChessPiece? piece = Board[rank, file];
            return piece is null ? ' ' : FenConverter.ToFenChar(piece);
        }

        public string GenerateFen() => FenConverter.ToFen(this);

        public bool ValidateMove(int fromRank, int fromFile, int toRank, int toFile) =>
            ValidateMove(fromRank, fromFile, toRank, toFile, enforceTurn: true);

        public bool ValidateMoveIgnoringTurn(int fromRank, int fromFile, int toRank, int toFile) =>
            ValidateMove(fromRank, fromFile, toRank, toFile, enforceTurn: false);

        public bool MakeMove(string move)
        {
            if (!TryParseMove(move, out int fromRank, out int fromFile, out int toRank, out int toFile, out char? promotion) ||
                !ValidateMove(fromRank, fromFile, toRank, toFile))
                return false;

            ApplyMove(fromRank, fromFile, toRank, toFile, promotion);
            return true;
        }

        public bool MakeObservedMove(string move)
        {
            if (!TryParseMove(move, out int fromRank, out int fromFile, out int toRank, out int toFile, out char? promotion))
                return false;

            ChessPiece? piece = Board[fromRank, fromFile];
            if (piece is null || !ValidateMoveIgnoringTurn(fromRank, fromFile, toRank, toFile))
                return false;

            ApplyMove(fromRank, fromFile, toRank, toFile, promotion);
            _turn = Opposite(piece.Color);
            return true;
        }

        public bool MakeCustomObservedMove(string move, IReadOnlySet<string>? observedOccupiedSquares = null)
        {
            if (!TryParseMove(move, out int fromRank, out int fromFile, out int toRank, out int toFile, out char? promotion))
                return false;

            ChessPiece? piece = Board[fromRank, fromFile];
            if (piece is null)
                return false;

            ChessPiece?[,] previousBoard = (ChessPiece?[,])Board.Clone();
            string previousRights = _castlingRights;
            string previousEnPassant = _enPassantSquare;
            int previousHalfmove = _halfmoveClock;
            int previousMoveCounter = MoveCounter;
            Side previousTurn = _turn;
            string previousMoves = Moves;

            ApplyMove(fromRank, fromFile, toRank, toFile, promotion);
            _turn = Opposite(piece.Color);
            if (observedOccupiedSquares is null || OccupiedSquaresMatch(observedOccupiedSquares))
                return true;

            Board = previousBoard;
            _castlingRights = previousRights;
            _enPassantSquare = previousEnPassant;
            _halfmoveClock = previousHalfmove;
            MoveCounter = previousMoveCounter;
            _turn = previousTurn;
            Moves = previousMoves;
            return false;
        }

        public bool HasLegalMoveForTurn()
        {
            for (int fromRank = 0; fromRank < 8; fromRank++)
            for (int fromFile = 0; fromFile < 8; fromFile++)
            for (int toRank = 0; toRank < 8; toRank++)
            for (int toFile = 0; toFile < 8; toFile++)
                if (ValidateMove(fromRank, fromFile, toRank, toFile))
                    return true;
            return false;
        }

        public string GetDebugBoardString()
        {
            StringBuilder result = new();
            result.AppendLine($"=== Player: {(PlayerSide ? "white" : "black")} | Turn: {TurnSide} ===");
            for (int rank = 0; rank < 8; rank++)
            {
                for (int file = 0; file < 8; file++)
                    result.Append(Board[rank, file] is { } piece ? FenConverter.ToFenChar(piece) : '.').Append(' ');
                result.AppendLine();
            }
            return result.ToString();
        }

        private bool ValidateMove(int fromRank, int fromFile, int toRank, int toFile, bool enforceTurn)
        {
            if (!IsInsideBoard(fromRank, fromFile) || !IsInsideBoard(toRank, toFile))
                return false;

            ChessPiece? piece = Board[fromRank, fromFile];
            if (piece is null || (enforceTurn && piece.Color != _turn))
                return false;

            bool isCastle = IsCastlingMove(piece, fromRank, fromFile, toRank, toFile);
            if (!isCastle && !IsPieceMove(piece, fromRank, fromFile, toRank, toFile))
                return false;
            if (isCastle && !CanCastle(piece.Color, toFile == 6))
                return false;
            return !LeavesKingInCheck(fromRank, fromFile, toRank, toFile, piece.Color);
        }

        private bool IsPieceMove(ChessPiece piece, int fromRank, int fromFile, int toRank, int toFile)
        {
            if (piece.IsPseudoLegalMove(fromRank, fromFile, toRank, toFile, this))
                return true;
            if (piece is not Pawn || Board[toRank, toFile] is not null || _enPassantSquare == "-")
                return false;

            return SquareName(toRank, toFile) == _enPassantSquare &&
                   Math.Abs(toFile - fromFile) == 1 &&
                   toRank - fromRank == (piece.Color == Side.White ? -1 : 1) &&
                   Board[fromRank, toFile] is Pawn capturedPawn && capturedPawn.Color != piece.Color;
        }

        private static bool IsCastlingMove(ChessPiece piece, int fromRank, int fromFile, int toRank, int toFile) =>
            piece is King && fromFile == 4 && toRank == fromRank &&
            (toFile == 2 || toFile == 6) && fromRank == (piece.Color == Side.White ? 7 : 0);

        private bool CanCastle(Side side, bool kingside)
        {
            int rank = side == Side.White ? 7 : 0;
            string right = side == Side.White ? (kingside ? "K" : "Q") : (kingside ? "k" : "q");
            if (!_castlingRights.Contains(right, StringComparison.Ordinal))
                return false;
            int rookFile = kingside ? 7 : 0;
            if (Board[rank, 4] is not King king || king.Color != side ||
                Board[rank, rookFile] is not Rook rook || rook.Color != side)
                return false;

            int step = kingside ? 1 : -1;
            for (int file = 4 + step; file != rookFile; file += step)
                if (Board[rank, file] is not null)
                    return false;

            Side opponent = Opposite(side);
            return !IsSquareAttacked(rank, 4, opponent) &&
                   !IsSquareAttacked(rank, 4 + step, opponent) &&
                   !IsSquareAttacked(rank, 4 + 2 * step, opponent);
        }

        private bool LeavesKingInCheck(int fromRank, int fromFile, int toRank, int toFile, Side side)
        {
            ChessPiece? movingPiece = Board[fromRank, fromFile];
            ChessPiece? capturedPiece = Board[toRank, toFile];
            bool enPassantCapture = movingPiece is Pawn && fromFile != toFile && capturedPiece is null;
            ChessPiece? enPassantPawn = enPassantCapture ? Board[fromRank, toFile] : null;

            Board[toRank, toFile] = movingPiece;
            Board[fromRank, fromFile] = null;
            if (enPassantCapture)
                Board[fromRank, toFile] = null;
            (int kingRank, int kingFile) = FindKing(side);
            bool inCheck = kingRank >= 0 && IsSquareAttacked(kingRank, kingFile, Opposite(side));
            Board[fromRank, fromFile] = movingPiece;
            Board[toRank, toFile] = capturedPiece;
            if (enPassantCapture)
                Board[fromRank, toFile] = enPassantPawn;
            return inCheck;
        }

        private bool IsKingInCheck(Side side)
        {
            (int rank, int file) = FindKing(side);
            return rank >= 0 && IsSquareAttacked(rank, file, Opposite(side));
        }

        private (int Rank, int File) FindKing(Side side)
        {
            for (int rank = 0; rank < 8; rank++)
            for (int file = 0; file < 8; file++)
                if (Board[rank, file] is King king && king.Color == side)
                    return (rank, file);
            return (-1, -1);
        }

        private bool IsSquareAttacked(int targetRank, int targetFile, Side bySide)
        {
            for (int rank = 0; rank < 8; rank++)
            for (int file = 0; file < 8; file++)
                if (Board[rank, file] is { } piece && piece.Color == bySide &&
                    piece.AttacksSquare(rank, file, targetRank, targetFile, this))
                    return true;
            return false;
        }

        private void ApplyMove(int fromRank, int fromFile, int toRank, int toFile, char? promotion)
        {
            ChessPiece piece = Board[fromRank, fromFile]!;
            bool pawnMove = piece is Pawn;
            ChessPiece? capturedPiece = Board[toRank, toFile];
            int direction = piece.Color == Side.White ? -1 : 1;
            bool enPassantCapture = piece is Pawn && fromFile != toFile && capturedPiece is null;
            if (enPassantCapture)
            {
                capturedPiece = Board[fromRank, toFile];
                Board[fromRank, toFile] = null;
            }

            bool isCastle = piece is King && fromFile == 4 && Math.Abs(toFile - fromFile) == 2;
            Board[fromRank, fromFile] = null;
            if (isCastle)
            {
                int rookFrom = toFile == 6 ? 7 : 0;
                int rookTo = toFile == 6 ? 5 : 3;
                Board[toRank, rookTo] = Board[toRank, rookFrom];
                Board[toRank, rookFrom] = null;
                if (Board[toRank, rookTo] is { } rook)
                    rook.HasMoved = true;
            }

            if (piece is Pawn && toRank is 0 or 7)
                piece = FenConverter.CreatePiece(promotion ?? 'q', piece.Color);
            else
                piece.HasMoved = true;
            Board[toRank, toFile] = piece;

            UpdateCastlingRights(fromRank, fromFile, toRank, toFile, capturedPiece);
            _enPassantSquare = piece is Pawn && Math.Abs(toRank - fromRank) == 2
                ? SquareName(fromRank + direction, fromFile)
                : "-";
            _halfmoveClock = pawnMove || capturedPiece is not null ? 0 : _halfmoveClock + 1;
            if (piece.Color == Side.Black)
                MoveCounter++;
            _turn = Opposite(piece.Color);
            string playedMove = MoveText(fromRank, fromFile, toRank, toFile, promotion);
            Moves = string.IsNullOrEmpty(Moves) ? playedMove : $"{Moves} {playedMove}";
        }

        private void UpdateCastlingRights(int fromRank, int fromFile, int toRank, int toFile, ChessPiece? capturedPiece)
        {
            StringBuilder rights = new(_castlingRights);
            ChessPiece? movingPiece = Board[toRank, toFile];
            if (movingPiece is King)
                rights.Replace(movingPiece.Color == Side.White ? "K" : "k", string.Empty)
                    .Replace(movingPiece.Color == Side.White ? "Q" : "q", string.Empty);
            if (movingPiece is Rook)
                RemoveRookRight(rights, fromRank, fromFile);
            if (capturedPiece is Rook)
                RemoveRookRight(rights, toRank, toFile);
            _castlingRights = rights.ToString();
        }

        private static void RemoveRookRight(StringBuilder rights, int rank, int file)
        {
            string? right = (rank, file) switch
            {
                (7, 0) => "Q", (7, 7) => "K", (0, 0) => "q", (0, 7) => "k", _ => null
            };
            if (right is not null)
                rights.Replace(right, string.Empty);
        }

        private void LoadFen(string fen)
        {
            FenPosition position = FenConverter.Parse(fen);
            Board = position.Board;
            _turn = position.Turn;
            PlayerSide = position.Turn == Side.White;
            _castlingRights = position.CastlingRights;
            _enPassantSquare = position.EnPassantSquare;
            _halfmoveClock = position.HalfmoveClock;
            MoveCounter = position.FullmoveNumber;
            Moves = string.Empty;
        }

        private bool OccupiedSquaresMatch(IReadOnlySet<string> expected)
        {
            HashSet<string> actual = new(StringComparer.OrdinalIgnoreCase);
            for (int rank = 0; rank < 8; rank++)
            for (int file = 0; file < 8; file++)
                if (Board[rank, file] is not null)
                    actual.Add(SquareName(rank, file));
            return actual.SetEquals(expected);
        }

        private static bool TryParseMove(
            string move,
            out int fromRank,
            out int fromFile,
            out int toRank,
            out int toFile,
            out char? promotion)
        {
            fromRank = fromFile = toRank = toFile = 0;
            promotion = null;
            string normalized;
            try
            {
                normalized = ChessMoveNotation.Normalize(move);
            }
            catch (ArgumentException)
            {
                return false;
            }
            (fromRank, fromFile) = ParseSquare(normalized[..2]);
            (toRank, toFile) = ParseSquare(normalized.Substring(2, 2));
            if (normalized.Length == 5)
                promotion = normalized[4];
            return true;
        }

        private static (int Rank, int File) ParseSquare(string square)
        {
            if (!IsSquareName(square))
                throw new ArgumentException($"Invalid chess square: {square}", nameof(square));
            return (8 - (square[1] - '0'), square[0] - 'a');
        }

        private static bool IsSquareName(string square) =>
            square.Length == 2 && square[0] is >= 'a' and <= 'h' && square[1] is >= '1' and <= '8';

        private static string SquareName(int rank, int file) => $"{(char)('a' + file)}{8 - rank}";
        private static bool IsInsideBoard(int rank, int file) => rank is >= 0 and < 8 && file is >= 0 and < 8;
        private static Side Opposite(Side side) => side == Side.White ? Side.Black : Side.White;
        private static string MoveText(int fromRank, int fromFile, int toRank, int toFile, char? promotion) =>
            $"{SquareName(fromRank, fromFile)}{SquareName(toRank, toFile)}{(promotion is null ? string.Empty : promotion.Value.ToString())}";
    }
}
