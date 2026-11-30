using System;
using System.Linq;

namespace ChessClicker
{
    public sealed class MoveConfirmation
    {
        public string? PendingMove { get; private set; }
        public bool HasStableObservation => _matchingMoveObservationCount > 0;
        private DateTimeOffset? _matchingMoveObservedSince;
        private int _matchingMoveObservationCount;

        public void Expect(string move)
        {
            if (move == null || (move.Length != 4 && move.Length != 5))
                throw new ArgumentException("Expected moves must use UCI notation.", nameof(move));

            PendingMove = move;
            ResetObservation();
        }

        public bool TryConfirm(string? detectedMoveCandidates, out string? confirmedMove)
        {
            confirmedMove = null;
            if (!HasMatchingCandidate(detectedMoveCandidates))
                return false;

            return CompleteConfirmation(out confirmedMove);
        }

        public bool TryConfirmStable(
            string? detectedMoveCandidates,
            TimeSpan requiredStability,
            DateTimeOffset observedAt,
            out string? confirmedMove)
        {
            confirmedMove = null;
            if (requiredStability < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(requiredStability));

            if (!HasMatchingCandidate(detectedMoveCandidates))
            {
                ResetObservation();
                return false;
            }

            _matchingMoveObservedSince ??= observedAt;
            _matchingMoveObservationCount++;
            if (_matchingMoveObservationCount < 2 ||
                observedAt - _matchingMoveObservedSince < requiredStability)
                return false;

            return CompleteConfirmation(out confirmedMove);
        }

        public void Cancel()
        {
            PendingMove = null;
            ResetObservation();
        }

        private bool HasMatchingCandidate(string? detectedMoveCandidates)
        {
            if (PendingMove == null || string.IsNullOrWhiteSpace(detectedMoveCandidates))
                return false;

            string expectedMove = PendingMove[..4];
            return detectedMoveCandidates
                .Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Any(candidate => string.Equals(
                    candidate, expectedMove, StringComparison.OrdinalIgnoreCase));
        }

        private bool CompleteConfirmation(out string? confirmedMove)
        {
            confirmedMove = PendingMove;
            if (confirmedMove == null)
                return false;

            PendingMove = null;
            ResetObservation();
            return true;
        }

        private void ResetObservation()
        {
            _matchingMoveObservedSince = null;
            _matchingMoveObservationCount = 0;
        }
    }
}
