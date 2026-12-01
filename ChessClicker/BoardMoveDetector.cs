using System;
using System.Collections.Generic;
using System.Linq;

namespace ChessClicker
{
    public static class BoardMoveDetector
    {
        public static string? FindUniqueLegalMove(IEnumerable<string> candidates, Predicate<string> isLegalMove)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(isLegalMove);

            string[] legalMoves = candidates
                .Where(candidate => candidate != null &&
                                   (candidate.Length == 4 || candidate.Length == 5))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(candidate => isLegalMove(candidate))
                .Take(2)
                .ToArray();

            return legalMoves.Length == 1 ? legalMoves[0] : null;
        }

        public static string? FindUniqueLegalMoveForTrackedTurn(
            IEnumerable<string> candidates,
            ChessBoard position)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(position);

            string positionFen = position.GenerateFen();
            return FindUniqueLegalMove(
                ExpandCandidatesWithReversedDirections(candidates),
                candidate =>
                {
                    ChessBoard nextPosition = new(positionFen);
                    return nextPosition.MakeMove(candidate);
                });
        }

        public static bool IsSourceSquareOccupied(
            string move,
            ChessBoard position,
            IReadOnlySet<string>? observedOccupiedSquares,
            bool trustTrackedPosition)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(move);
            ArgumentNullException.ThrowIfNull(position);
            if (move.Length < 4)
                return false;

            string sourceSquare = move[..2];
            return observedOccupiedSquares != null
                ? observedOccupiedSquares.Contains(sourceSquare)
                : trustTrackedPosition && position.GetPieceAt(sourceSquare) != ' ';
        }

        public static string? FindUniqueMoveMatchingOccupiedSquares(
            IEnumerable<string> candidates,
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);

            string positionFen = position.GenerateFen();
            string[] candidateList = ExpandCandidatesWithReversedDirections(candidates);
            string? matchingMove = FindUniqueCandidate(
                candidateList,
                candidate =>
                {
                    ChessBoard nextPosition = new(positionFen);
                    return nextPosition.MakeMove(candidate) &&
                           GetOccupiedSquares(nextPosition).SetEquals(observedOccupiedSquares);
                },
                out bool hasOnTurnMatch);
            if (hasOnTurnMatch)
                return matchingMove;

            return FindUniqueCandidate(
                candidateList,
                candidate =>
                {
                    ChessBoard nextPosition = new(positionFen);
                    return nextPosition.MakeObservedMove(candidate) &&
                           GetOccupiedSquares(nextPosition).SetEquals(observedOccupiedSquares);
                },
                out _);
        }

        public static string? FindUniqueLegalMoveMatchingOccupiedSquares(
            IEnumerable<string> candidates,
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);

            string positionFen = position.GenerateFen();
            return FindUniqueCandidate(
                ExpandCandidatesWithReversedDirections(candidates),
                candidate =>
                {
                    ChessBoard nextPosition = new(positionFen);
                    return nextPosition.MakeMove(candidate) &&
                           GetOccupiedSquares(nextPosition).SetEquals(observedOccupiedSquares);
                },
                out _);
        }

        public static string? FindUniqueLegalMoveMatchingPosition(
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares) =>
            FindUniqueLegalMoveMatchingPositionWithinTolerance(
                position, observedOccupiedSquares, maximumSquareDifferences: 0);

        public static string? FindUniqueLegalMoveMatchingPositionWithinTolerance(
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares,
            int maximumSquareDifferences)
        {
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);
            if (maximumSquareDifferences < 0)
                throw new ArgumentOutOfRangeException(nameof(maximumSquareDifferences));

            string startingFen = position.GenerateFen();
            string? matchingMove = null;
            int minimumDifferences = int.MaxValue;
            foreach (string candidate in GetLegalMoves(position))
            {
                if (observedOccupiedSquares.Contains(candidate[..2]) ||
                    !observedOccupiedSquares.Contains(candidate[2..4]))
                    continue;

                ChessBoard nextPosition = new(startingFen);
                if (!nextPosition.MakeMove(candidate))
                    continue;

                HashSet<string> expectedOccupiedSquares = GetOccupiedSquares(nextPosition);
                int differences =
                    expectedOccupiedSquares.Count(square => !observedOccupiedSquares.Contains(square)) +
                    observedOccupiedSquares.Count(square => !expectedOccupiedSquares.Contains(square));
                if (differences > maximumSquareDifferences)
                    continue;

                if (differences < minimumDifferences)
                {
                    minimumDifferences = differences;
                    matchingMove = candidate;
                }
                else if (differences == minimumDifferences)
                {
                    matchingMove = null;
                }
            }

            return matchingMove;
        }

        public static string? FindUniqueLegalMoveWithinSquareTolerance(
            IEnumerable<string> candidates,
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares,
            int maximumSquareDifferences)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);
            if (maximumSquareDifferences < 0)
                throw new ArgumentOutOfRangeException(nameof(maximumSquareDifferences));

            string positionFen = position.GenerateFen();
            string? matchingMove = null;
            int minimumDifferences = int.MaxValue;
            foreach (string candidate in ExpandCandidatesWithReversedDirections(candidates)
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (candidate.Length is not (4 or 5) ||
                    observedOccupiedSquares.Contains(candidate[..2]) ||
                    !observedOccupiedSquares.Contains(candidate[2..4]))
                    continue;

                ChessBoard nextPosition = new(positionFen);
                if (!nextPosition.MakeMove(candidate))
                    continue;

                HashSet<string> expectedOccupiedSquares = GetOccupiedSquares(nextPosition);
                int differences =
                    expectedOccupiedSquares.Count(square => !observedOccupiedSquares.Contains(square)) +
                    observedOccupiedSquares.Count(square => !expectedOccupiedSquares.Contains(square));
                if (differences > maximumSquareDifferences)
                    continue;

                if (differences < minimumDifferences)
                {
                    minimumDifferences = differences;
                    matchingMove = candidate;
                }
                else if (differences == minimumDifferences)
                {
                    matchingMove = null;
                }
            }

            return matchingMove;
        }

        public static string? FindUniqueMoveSupportedByObservedOccupancy(
            IEnumerable<string> candidates,
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares,
            bool allowTurnMismatch)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);

            string positionFen = position.GenerateFen();
            string[] candidateList = ExpandCandidatesWithReversedDirections(candidates);
            string? matchingMove = null;
            int minimumDifferences = int.MaxValue;
            bool hasTiedMatch = false;
            foreach (string candidate in candidateList.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (candidate.Length is not (4 or 5) ||
                    observedOccupiedSquares.Contains(candidate[..2]) ||
                    !observedOccupiedSquares.Contains(candidate[2..4]))
                    continue;

                ChessBoard nextPosition = new(positionFen);
                bool isOnTurnMove = nextPosition.MakeMove(candidate);
                if (!isOnTurnMove &&
                    (!allowTurnMismatch || !nextPosition.MakeObservedMove(candidate)))
                    continue;

                HashSet<string> expectedOccupiedSquares = GetOccupiedSquares(nextPosition);
                if (!expectedOccupiedSquares.IsSubsetOf(observedOccupiedSquares))
                    continue;

                int differences = observedOccupiedSquares.Count - expectedOccupiedSquares.Count;
                if (differences > 4)
                    continue;

                if (differences < minimumDifferences)
                {
                    minimumDifferences = differences;
                    matchingMove = candidate;
                    hasTiedMatch = false;
                }
                else if (differences == minimumDifferences)
                {
                    hasTiedMatch = true;
                }
            }

            return hasTiedMatch ? null : matchingMove;
        }

        public static string? FindUniqueLegalMoveSupportedByObservedEndpoints(
            IEnumerable<string> candidates,
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);

            string positionFen = position.GenerateFen();
            string? move = FindUniqueLegalMove(
                ExpandCandidatesWithReversedDirections(candidates),
                candidate =>
                {
                    ChessBoard nextPosition = new(positionFen);
                    return nextPosition.MakeMove(candidate);
                });
            if (move == null ||
                observedOccupiedSquares.Contains(move[..2]) ||
                !observedOccupiedSquares.Contains(move[2..4]) ||
                FindUniqueTwoPlySequenceMatchingPosition(position, observedOccupiedSquares) != null)
                return null;

            return move;
        }

        public static string? FindUniqueMoveMatchingPosition(
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares)
        {
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);

            List<(int Rank, int File)> allSquares = new(64);
            for (int rank = 0; rank < 8; rank++)
                for (int file = 0; file < 8; file++)
                    allSquares.Add((rank, file));

            string[] candidates = CreateCandidates(
                allSquares, isWhiteView: true, position).Split('|');
            return FindUniqueMoveMatchingOccupiedSquares(
                candidates, position, observedOccupiedSquares);
        }

        public static string? FindUniqueObservedMoveMatchingOccupiedSquares(
            IEnumerable<string> candidates,
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);

            return FindUniqueObservedMove(
                ExpandCandidatesWithReversedDirections(candidates),
                position,
                observedOccupiedSquares,
                requireExactPosition: true);
        }

        public static string? FindUniqueLegalObservedMoveWithinSquareTolerance(
            IEnumerable<string> candidates,
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares,
            int maximumSquareDifferences)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);
            if (maximumSquareDifferences < 0)
                throw new ArgumentOutOfRangeException(nameof(maximumSquareDifferences));

            string positionFen = position.GenerateFen();
            string? matchingMove = null;
            foreach (string candidate in ExpandCandidatesWithReversedDirections(candidates)
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (candidate.Length is not (4 or 5) || candidate.Length == 5 &&
                    candidate[4] is not ('q' or 'r' or 'b' or 'n'))
                    continue;

                string from = candidate[..2];
                string to = candidate[2..4];
                char candidatePiece = position.GetPieceAt(from);
                bool candidateBelongsToSideToMove =
                    candidatePiece != ' ' &&
                    char.IsUpper(candidatePiece) == string.Equals(position.TurnSide, "white", StringComparison.Ordinal);
                if (!candidateBelongsToSideToMove || from == to ||
                    observedOccupiedSquares.Contains(from) ||
                    !observedOccupiedSquares.Contains(to))
                    continue;

                ChessBoard nextPosition = new(positionFen);
                if (!nextPosition.MakeMove(candidate))
                    continue;

                HashSet<string> expectedOccupiedSquares = GetOccupiedSquares(nextPosition);
                int differences =
                    expectedOccupiedSquares.Count(square => !observedOccupiedSquares.Contains(square)) +
                    observedOccupiedSquares.Count(square => !expectedOccupiedSquares.Contains(square));
                if (differences > maximumSquareDifferences)
                    continue;

                if (matchingMove != null)
                    return null;
                matchingMove = candidate;
            }

            return matchingMove;
        }

        public static string? FindUniqueObservedMoveWithinSquareTolerance(
            IEnumerable<string> candidates,
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares,
            int maximumSquareDifferences)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);
            if (maximumSquareDifferences < 0)
                throw new ArgumentOutOfRangeException(nameof(maximumSquareDifferences));

            string positionFen = position.GenerateFen();
            string[] candidateList = ExpandCandidatesWithReversedDirections(candidates);
            string? matchingMove = null;
            foreach (string candidate in candidateList.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (candidate.Length is not (4 or 5))
                    continue;

                string from = candidate[..2];
                string to = candidate[2..4];
                char candidatePiece = position.GetPieceAt(from);
                bool candidateBelongsToSideToMove =
                    candidatePiece != ' ' &&
                    char.IsUpper(candidatePiece) == string.Equals(position.TurnSide, "white", StringComparison.Ordinal);
                if (!candidateBelongsToSideToMove || from == to)
                    continue;

                ChessBoard nextPosition = new(positionFen);
                if (!nextPosition.MakeMove(candidate))
                    continue;

                HashSet<string> expectedOccupiedSquares = GetOccupiedSquares(nextPosition);
                int differences =
                    expectedOccupiedSquares.Count(square => !observedOccupiedSquares.Contains(square)) +
                    observedOccupiedSquares.Count(square => !expectedOccupiedSquares.Contains(square));
                if (differences > maximumSquareDifferences)
                    continue;

                if (matchingMove != null)
                    return null;
                matchingMove = candidate;
            }

            return matchingMove;
        }

        public static string? FindUniqueObservedMoveMatchingCandidatesWithinTolerance(
            IEnumerable<string> candidates,
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares,
            int maximumSquareDifferences)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);

            return FindUniqueObservedMoveMatchingPositionWithinTolerance(
                position,
                observedOccupiedSquares,
                maximumSquareDifferences,
                ExpandCandidatesWithReversedDirections(candidates));
        }

        public static string? FindUniqueObservedMoveMatchingPositionWithinTolerance(
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares,
            int maximumSquareDifferences,
            IEnumerable<string>? candidateFilter = null)
        {
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);
            if (maximumSquareDifferences < 0)
                throw new ArgumentOutOfRangeException(nameof(maximumSquareDifferences));

            string positionFen = position.GenerateFen();
            HashSet<string>? filteredCandidates = candidateFilter == null
                ? null
                : candidateFilter
                    .Where(candidate => candidate != null && candidate.Length >= 4)
                    .Select(candidate => candidate[..4].ToLowerInvariant())
                    .ToHashSet(StringComparer.Ordinal);
            string? uniqueMove = null;
            int uniqueError = int.MaxValue;
            int tiedAtMinimumError = 0;

            for (char fromFile = 'a'; fromFile <= 'h'; fromFile++)
            {
                for (char fromRank = '1'; fromRank <= '8'; fromRank++)
                {
                    string from = $"{fromFile}{fromRank}";
                    char piece = position.GetPieceAt(from);
                    bool pieceBelongsToSideToMove =
                        piece != ' ' &&
                        char.IsUpper(piece) == string.Equals(position.TurnSide, "white", StringComparison.Ordinal);
                    if (!pieceBelongsToSideToMove) continue;

                    for (char toFile = 'a'; toFile <= 'h'; toFile++)
                    {
                        for (char toRank = '1'; toRank <= '8'; toRank++)
                        {
                            if (fromFile == toFile && fromRank == toRank) continue;
                            string candidate = from + $"{toFile}{toRank}";
                            if (filteredCandidates != null &&
                                !filteredCandidates.Contains(candidate.ToLowerInvariant()))
                                continue;

                            ChessBoard nextPosition = new(positionFen);
                            if (!nextPosition.MakeMove(candidate) &&
                                !nextPosition.MakeObservedMove(candidate))
                                continue;

                            HashSet<string> expected = GetOccupiedSquares(nextPosition);
                            int error =
                                expected.Count(square => !observedOccupiedSquares.Contains(square)) +
                                observedOccupiedSquares.Count(square => !expected.Contains(square));
                            if (error > maximumSquareDifferences)
                                continue;

                            if (error < uniqueError)
                            {
                                uniqueError = error;
                                uniqueMove = candidate;
                                tiedAtMinimumError = 1;
                            }
                            else if (error == uniqueError)
                            {
                                tiedAtMinimumError++;
                            }
                        }
                    }
                }
            }

            return tiedAtMinimumError == 1 ? uniqueMove : null;
        }

        public static string? FindUniqueObservedMoveSupportedByOccupiedEndpoints(
            IEnumerable<string> candidates,
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);

            return FindUniqueObservedMove(
                ExpandCandidatesWithReversedDirections(candidates),
                position,
                observedOccupiedSquares,
                requireExactPosition: false);
        }

        public static string? FindUniqueObservedMoveMatchingPosition(
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares)
        {
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);

            List<string> candidates = new(64 * 64);
            for (char fromFile = 'a'; fromFile <= 'h'; fromFile++)
            {
                for (char fromRank = '1'; fromRank <= '8'; fromRank++)
                {
                    string from = $"{fromFile}{fromRank}";
                    if (position.GetPieceAt(from) == ' ')
                        continue;

                    for (char toFile = 'a'; toFile <= 'h'; toFile++)
                        for (char toRank = '1'; toRank <= '8'; toRank++)
                            if (fromFile != toFile || fromRank != toRank)
                                candidates.Add(from + $"{toFile}{toRank}");
                }
            }

            return FindUniqueObservedMove(
                candidates,
                position,
                observedOccupiedSquares,
                requireExactPosition: true);
        }

        public static IReadOnlyList<string>? FindUniqueTwoPlySequenceMatchingPosition(
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares)
        {
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);

            string startingFen = position.GenerateFen();
            List<string>? matchingSequence = null;
            foreach (string firstMove in GetLegalMoves(position))
            {
                ChessBoard afterFirstMove = new(startingFen);
                if (!afterFirstMove.MakeMove(firstMove))
                    continue;

                foreach (string secondMove in GetLegalMoves(afterFirstMove))
                {
                    ChessBoard afterSecondMove = new(afterFirstMove.GenerateFen());
                    if (!afterSecondMove.MakeMove(secondMove) ||
                        !GetOccupiedSquares(afterSecondMove).SetEquals(observedOccupiedSquares))
                        continue;

                    if (matchingSequence != null)
                        return null;

                    matchingSequence = [firstMove, secondMove];
                }
            }

            return matchingSequence;
        }

        public static IReadOnlyList<string>? FindUniqueTwoPlySequenceMatchingPositionWithinTolerance(
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares,
            string? requiredFirstMove,
            int maximumSquareDifferences)
        {
            ArgumentNullException.ThrowIfNull(position);
            ArgumentNullException.ThrowIfNull(observedOccupiedSquares);
            if (requiredFirstMove != null &&
                (requiredFirstMove.Length is not (4 or 5) ||
                 requiredFirstMove.Any(character => char.IsWhiteSpace(character))))
                throw new ArgumentException("Moves must use UCI notation.", nameof(requiredFirstMove));
            if (maximumSquareDifferences < 0)
                throw new ArgumentOutOfRangeException(nameof(maximumSquareDifferences));

            string startingFen = position.GenerateFen();
            string? requiredMove = requiredFirstMove?.ToLowerInvariant();
            if (requiredMove != null &&
                (observedOccupiedSquares.Contains(requiredMove[..2]) ||
                 !observedOccupiedSquares.Contains(requiredMove[2..4])))
                return null;

            IReadOnlyList<string>? matchingSequence = null;
            int minimumDifferences = int.MaxValue;
            IEnumerable<string> firstMoves = requiredMove == null
                ? GetLegalMoves(position)
                : [requiredMove];
            foreach (string firstMove in firstMoves)
            {
                ChessBoard afterFirstMove = new(startingFen);
                if (!afterFirstMove.MakeMove(firstMove))
                    continue;

                foreach (string secondMove in GetLegalMoves(afterFirstMove))
                {
                    if (observedOccupiedSquares.Contains(secondMove[..2]) ||
                        !observedOccupiedSquares.Contains(secondMove[2..4]))
                        continue;

                    ChessBoard afterSecondMove = new(afterFirstMove.GenerateFen());
                    if (!afterSecondMove.MakeMove(secondMove))
                        continue;

                    HashSet<string> expectedOccupiedSquares = GetOccupiedSquares(afterSecondMove);
                    int differences =
                        expectedOccupiedSquares.Count(square => !observedOccupiedSquares.Contains(square)) +
                        observedOccupiedSquares.Count(square => !expectedOccupiedSquares.Contains(square));
                    if (differences > maximumSquareDifferences)
                        continue;

                    if (differences < minimumDifferences)
                    {
                        minimumDifferences = differences;
                        matchingSequence = [firstMove, secondMove];
                    }
                    else if (differences == minimumDifferences)
                    {
                        matchingSequence = null;
                    }
                }
            }

            return matchingSequence;
        }

        public static string? FindUniqueCheckmatingMove(
            IEnumerable<string> candidates,
            ChessBoard position)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(position);

            string positionFen = position.GenerateFen();
            string[] candidateList = ExpandCandidatesWithReversedDirections(candidates);
            string? checkmatingMove = FindUniqueCandidate(
                candidateList,
                candidate =>
                {
                    ChessBoard nextPosition = new(positionFen);
                    return nextPosition.MakeMove(candidate) && nextPosition.Checkmate;
                },
                out bool hasOnTurnCheckmate);
            if (hasOnTurnCheckmate)
                return checkmatingMove;

            return FindUniqueCandidate(
                candidateList,
                candidate =>
                {
                    ChessBoard nextPosition = new(positionFen);
                    return !nextPosition.MakeMove(candidate) &&
                           nextPosition.MakeObservedMove(candidate) &&
                           nextPosition.Checkmate;
                },
                out _);
        }

        public static string CreateExpandedCandidates(
            IReadOnlyList<(int Rank, int File)> changedSquares,
            bool isWhiteView,
            ChessBoard position)
        {
            ArgumentNullException.ThrowIfNull(changedSquares);
            ArgumentNullException.ThrowIfNull(position);

            HashSet<string> candidates = new(StringComparer.OrdinalIgnoreCase);
            string directCandidates = CreateCandidates(changedSquares, isWhiteView, position);
            foreach (string candidate in directCandidates.Split('|', StringSplitOptions.RemoveEmptyEntries))
                candidates.Add(candidate);

            foreach (string legalMove in GetLegalMoves(position))
                candidates.Add(legalMove);

            return string.Join('|', candidates);
        }

        public static string CreateCandidates(
            IReadOnlyList<(int Rank, int File)> changedSquares,
            bool isWhiteView,
            ChessBoard? position = null)
        {
            ArgumentNullException.ThrowIfNull(changedSquares);
            HashSet<string> squares = new(StringComparer.Ordinal);
            foreach ((int rank, int file) in changedSquares)
            {
                if (rank < 0 || rank > 7 || file < 0 || file > 7)
                    throw new ArgumentOutOfRangeException(nameof(changedSquares), "Changed square coordinates must be within the board.");

                squares.Add(BoardMouseCoordinates.ScreenCellToSquare(file, rank, isWhiteView));
            }

            string? castlingMove = GetCastlingMove(squares);
            if (castlingMove != null)
                return castlingMove;

            string[] orderedSquares = squares.ToArray();
            List<string> candidates = new(orderedSquares.Length * Math.Max(0, orderedSquares.Length - 1));
            for (int from = 0; from < orderedSquares.Length; from++)
            {
                if (position != null && position.GetPieceAt(orderedSquares[from]) == ' ')
                    continue;

                for (int to = 0; to < orderedSquares.Length; to++)
                    if (from != to)
                        candidates.Add(orderedSquares[from] + orderedSquares[to]);
            }

            return string.Join('|', candidates);
        }

        private static string[] ExpandCandidatesWithReversedDirections(
            IEnumerable<string> candidates)
        {
            ArgumentNullException.ThrowIfNull(candidates);

            HashSet<string> expanded = new(StringComparer.OrdinalIgnoreCase);
            foreach (string candidate in candidates)
            {
                if (candidate == null ||
                    (candidate.Length != 4 && candidate.Length != 5))
                    continue;

                expanded.Add(candidate);
                string reversed = candidate[2..4] + candidate[..2];
                if (candidate.Length == 5)
                    reversed += candidate[4];
                expanded.Add(reversed);
            }

            return expanded.ToArray();
        }

        private static string? FindUniqueObservedMove(
            IEnumerable<string> candidates,
            ChessBoard position,
            IReadOnlySet<string> observedOccupiedSquares,
            bool requireExactPosition)
        {
            string? matchingMove = null;
            HashSet<string> distinctCandidates = new(StringComparer.OrdinalIgnoreCase);
            foreach (string candidate in candidates)
            {
                if (candidate == null ||
                    (candidate.Length != 4 && candidate.Length != 5) ||
                    candidate[0] is < 'a' or > 'h' ||
                    candidate[1] is < '1' or > '8' ||
                    candidate[2] is < 'a' or > 'h' ||
                    candidate[3] is < '1' or > '8' ||
                    candidate.Length == 5 && candidate[4] is not ('q' or 'r' or 'b' or 'n') ||
                    !distinctCandidates.Add(candidate))
                    continue;

                string from = candidate[..2];
                string to = candidate[2..4];
                char piece = position.GetPieceAt(from);
                if (piece == ' ' || from == to ||
                    observedOccupiedSquares.Contains(from) ||
                    !observedOccupiedSquares.Contains(to))
                    continue;

                bool matches = GetObservedOccupancyVariants(position, candidate)
                    .Any(expected => requireExactPosition
                        ? expected.SetEquals(observedOccupiedSquares)
                        : expected.IsSubsetOf(observedOccupiedSquares));
                if (!matches)
                    continue;

                string detectedMove = candidate;
                if (char.ToUpperInvariant(piece) == 'P' &&
                    (to[1] == '1' || to[1] == '8') &&
                    detectedMove.Length == 4)
                    detectedMove += 'q';

                if (matchingMove != null)
                    return null;
                matchingMove = detectedMove;
            }

            return matchingMove;
        }

        private static IEnumerable<HashSet<string>> GetObservedOccupancyVariants(
            ChessBoard position,
            string move)
        {
            string from = move[..2];
            string to = move[2..4];
            char piece = position.GetPieceAt(from);
            HashSet<string> expected = GetOccupiedSquares(position);
            expected.Remove(from);
            expected.Add(to);
            yield return expected;

            int fromRank = 8 - (from[1] - '0');
            int toFile = to[0] - 'a';
            if (char.ToUpperInvariant(piece) == 'P' &&
                from[0] != to[0] &&
                position.GetPieceAt(to) == ' ')
            {
                string capturedSquare = $"{to[0]}{8 - fromRank}";
                if (position.GetPieceAt(capturedSquare) != ' ')
                {
                    HashSet<string> enPassantExpected = new(expected, StringComparer.Ordinal);
                    enPassantExpected.Remove(capturedSquare);
                    yield return enPassantExpected;
                }
            }

            if (char.ToUpperInvariant(piece) == 'K' &&
                Math.Abs(toFile - (from[0] - 'a')) == 2)
            {
                int rookFromFile = toFile > from[0] - 'a' ? 7 : 0;
                int rookToFile = toFile > from[0] - 'a' ? toFile - 1 : toFile + 1;
                string rookFrom = $"{(char)('a' + rookFromFile)}{from[1]}";
                string rookTo = $"{(char)('a' + rookToFile)}{to[1]}";
                if (position.GetPieceAt(rookFrom) != ' ')
                {
                    HashSet<string> castlingExpected = new(expected, StringComparer.Ordinal);
                    castlingExpected.Remove(rookFrom);
                    castlingExpected.Add(rookTo);
                    yield return castlingExpected;
                }
            }
        }

        private static string? FindUniqueCandidate(
            IEnumerable<string> candidates,
            Predicate<string> matches,
            out bool hasMatches)
        {
            string? match = null;
            hasMatches = false;
            foreach (string candidate in candidates)
            {
                if (!matches(candidate))
                    continue;

                if (hasMatches)
                    return null;

                hasMatches = true;
                match = candidate;
            }

            return match;
        }

        private static IEnumerable<string> GetLegalMoves(ChessBoard position)
        {
            for (int fromRank = 0; fromRank < 8; fromRank++)
            {
                for (int fromFile = 0; fromFile < 8; fromFile++)
                {
                    if (position.GetPieceAt(
                            $"{(char)('a' + fromFile)}{8 - fromRank}") == ' ')
                        continue;

                    for (int toRank = 0; toRank < 8; toRank++)
                    {
                        for (int toFile = 0; toFile < 8; toFile++)
                        {
                            if (!position.ValidateMove(fromRank, fromFile, toRank, toFile))
                                continue;

                            string move =
                                $"{(char)('a' + fromFile)}{8 - fromRank}" +
                                $"{(char)('a' + toFile)}{8 - toRank}";
                            char piece = position.GetPieceAt(move[..2]);
                            bool promotes = char.ToUpperInvariant(piece) == 'P' &&
                                            move[3] is '1' or '8';
                            if (!promotes)
                            {
                                yield return move;
                                continue;
                            }

                            foreach (char promotion in new[] { 'q', 'r', 'b', 'n' })
                                yield return move + promotion;
                        }
                    }
                }
            }
        }

        private static HashSet<string> GetOccupiedSquares(ChessBoard position)
        {
            HashSet<string> occupiedSquares = new(StringComparer.Ordinal);
            for (char file = 'a'; file <= 'h'; file++)
                for (char rank = '1'; rank <= '8'; rank++)
                {
                    string square = $"{file}{rank}";
                    if (position.GetPieceAt(square) != ' ')
                        occupiedSquares.Add(square);
                }

            return occupiedSquares;
        }

        private static string? GetCastlingMove(HashSet<string> changedSquares)
        {
            if (changedSquares.Count != 4)
                return null;

            if (changedSquares.SetEquals(["e1", "g1", "h1", "f1"]))
                return "e1g1";
            if (changedSquares.SetEquals(["e1", "c1", "a1", "d1"]))
                return "e1c1";
            if (changedSquares.SetEquals(["e8", "g8", "h8", "f8"]))
                return "e8g8";
            if (changedSquares.SetEquals(["e8", "c8", "a8", "d8"]))
                return "e8c8";
            return null;
        }
    }
}
