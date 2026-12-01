using System.Text;
using ChessClicker.ChessPieces;

namespace ChessClicker
{
    public static class FenConverter
    {
        public static string ToFen(ChessBoard board)
        {
            ArgumentNullException.ThrowIfNull(board);
            StringBuilder fen = new();
            for (int rank = 0; rank < 8; rank++)
            {
                int emptyCount = 0;
                for (int file = 0; file < 8; file++)
                {
                    ChessPiece? piece = board.Board[rank, file];
                    if (piece is null)
                    {
                        emptyCount++;
                        continue;
                    }

                    if (emptyCount > 0)
                    {
                        fen.Append(emptyCount);
                        emptyCount = 0;
                    }
                    fen.Append(ToFenChar(piece));
                }

                if (emptyCount > 0)
                    fen.Append(emptyCount);
                if (rank < 7)
                    fen.Append('/');
            }

            fen.Append(' ').Append(board.GetTurnSide()).Append(' ')
                .Append(string.IsNullOrEmpty(board.CastlingRights) ? "-" : board.CastlingRights).Append(' ')
                .Append(board.EnPassantSquare).Append(' ')
                .Append(board.HalfmoveClock).Append(' ')
                .Append(board.MoveCounter);
            return fen.ToString();
        }

        public static ChessBoard ToBoard(string fen) => new(fen);

        public static void LoadFen(ChessBoard board, string fen)
        {
            ArgumentNullException.ThrowIfNull(board);
            FenPosition position = Parse(fen);
            board.Board = position.Board;
            board.Turn = position.Turn;
            board.PlayerSide = position.Turn == Side.White;
            board.CastlingRights = position.CastlingRights;
            board.EnPassantSquare = position.EnPassantSquare;
            board.HalfmoveClock = position.HalfmoveClock;
            board.MoveCounter = position.FullmoveNumber;
            board.Moves = string.Empty;
        }

        internal static FenPosition Parse(string fen)
        {
            if (string.IsNullOrWhiteSpace(fen))
                throw new FormatException("FEN cannot be empty.");
            string[] fields = fen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 6)
                throw new FormatException("FEN must contain six fields.");

            ChessPiece?[,] board = new ChessPiece?[8, 8];
            string[] ranks = fields[0].Split('/');
            if (ranks.Length != 8)
                throw new FormatException("FEN piece placement must contain eight ranks.");

            for (int rank = 0; rank < 8; rank++)
            {
                int file = 0;
                foreach (char symbol in ranks[rank])
                {
                    if (symbol is >= '1' and <= '8')
                        file += symbol - '0';
                    else
                    {
                        if (file >= 8)
                            throw new FormatException("FEN rank contains too many squares.");
                        board[rank, file++] = CreatePiece(symbol, char.IsUpper(symbol) ? Side.White : Side.Black);
                    }
                    if (file > 8)
                        throw new FormatException("FEN rank contains too many squares.");
                }
                if (file != 8)
                    throw new FormatException("Each FEN rank must describe eight squares.");
            }

            Side turn = fields[1] switch
            {
                "w" => Side.White,
                "b" => Side.Black,
                _ => throw new FormatException("FEN active color must be 'w' or 'b'.")
            };
            string castlingRights = fields[2] == "-" ? string.Empty : fields[2];
            if (castlingRights.Any(right => right is not ('K' or 'Q' or 'k' or 'q')) ||
                castlingRights.Distinct().Count() != castlingRights.Length)
                throw new FormatException("FEN castling rights are invalid.");
            string canonicalRights = new("KQkq".Where(right => castlingRights.Contains(right)).ToArray());
            if (castlingRights != canonicalRights)
                throw new FormatException("FEN castling rights must use canonical order.");

            string enPassantSquare = fields[3];
            if (enPassantSquare != "-" && !IsSquareName(enPassantSquare))
                throw new FormatException("FEN en-passant square is invalid.");
            if (!int.TryParse(fields[4], out int halfmoveClock) || halfmoveClock < 0 ||
                !int.TryParse(fields[5], out int fullmoveNumber) || fullmoveNumber < 1)
                throw new FormatException("FEN move counters are invalid.");

            return new FenPosition(board, turn, castlingRights, enPassantSquare, halfmoveClock, fullmoveNumber);
        }

        internal static ChessPiece CreatePiece(char symbol, Side color) => char.ToLowerInvariant(symbol) switch
        {
            'p' => new Pawn(color),
            'n' => new Knight(color),
            'b' => new Bishop(color),
            'r' => new Rook(color),
            'q' => new Queen(color),
            'k' => new King(color),
            _ => throw new FormatException($"Invalid FEN piece: '{symbol}'")
        };

        internal static char ToFenChar(ChessPiece piece)
        {
            char symbol = piece.FenSymbol;
            return piece.Color == Side.White ? char.ToUpperInvariant(symbol) : symbol;
        }

        private static bool IsSquareName(string square) =>
            square.Length == 2 && square[0] is >= 'a' and <= 'h' && square[1] is >= '1' and <= '8';
    }

    internal sealed record FenPosition(
        ChessPiece?[,] Board,
        Side Turn,
        string CastlingRights,
        string EnPassantSquare,
        int HalfmoveClock,
        int FullmoveNumber);
}
