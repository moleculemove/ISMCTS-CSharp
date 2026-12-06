using System;
using System.Collections.Generic;
using Ismcts;
using Ismcts.Samples;
using Xunit;

namespace Ismcts.Tests
{
    /// <summary>
    /// Searches where the acting player is not player 0: the score that drives UCT must be the acting player's own.
    /// </summary>
    public class SecondPlayerTests
    {
        [Fact]
        public void KuhnKingFacingABet_CallsRatherThanFolds()
        {
            // Player 1 holds K and faces player 0's bet. Calling wins two chips, folding loses one, so the search must
            // call; this also checks that UCT reads player 1's score, not player 0's.
            var parameters = new SearchParameters(0, 60000, 2000, new Uct(), 1);
            var infoSet = new KuhnInfoSet(1, 2, "b");

            SearchResults<KuhnAction> results = new Ismcts.SingleObserver.RootParallel()
                .Search<KuhnState, KuhnAction>(2, infoSet, parameters, new Random(17));

            Assert.Equal(KuhnKind.Call, results.BestAction.Kind);
            Assert.True(results.ActionValues[new KuhnAction(KuhnKind.Call)]
                > results.ActionValues[new KuhnAction(KuhnKind.Fold)]);
        }

        [Fact]
        public void ClosedLoop_PlayerOneActing_TakesItsOwnWinningAction()
        {
            var parameters = new SearchParameters(0, 60000, 500, new Uct(), 1);

            SearchResults<SecondPlayerAction> results = new Ismcts.ClosedLoop.RootParallel()
                .Search<SecondPlayerState, SecondPlayerAction>(2, new SecondPlayerState(), parameters, new Random(3), false);

            // The winning action scores [0, 1]: only a search reading player 1's score can prefer it.
            Assert.Equal(SecondPlayerAction.TakeWin, results.BestAction);
        }

        private sealed class SecondPlayerState : IVisibleState<SecondPlayerState, SecondPlayerAction>
        {
            public double[] Result { get; set; }

            public int ActivePlayer => 1;

            public List<SecondPlayerAction> ValidActions() =>
                Result == null
                    ? new List<SecondPlayerAction> { SecondPlayerAction.TakeWin, SecondPlayerAction.TakeLoss }
                    : new List<SecondPlayerAction>();

            public double[] Scores() => Result;

            public SecondPlayerState Copy() => new SecondPlayerState { Result = Result };
        }

        private sealed class SecondPlayerAction : IDeterministicAction<SecondPlayerState>, IEquatable<SecondPlayerAction>
        {
            public static readonly SecondPlayerAction TakeWin = new SecondPlayerAction("win", new[] { 0.0, 1.0 });
            public static readonly SecondPlayerAction TakeLoss = new SecondPlayerAction("loss", new[] { 1.0, 0.0 });

            private readonly double[] _scores;

            private SecondPlayerAction(string name, double[] scores)
            {
                Name = name;
                _scores = scores;
            }

            public string Name { get; }

            public SecondPlayerState ApplyToState(SecondPlayerState state)
            {
                state.Result = _scores;
                return state;
            }

            public bool Equals(SecondPlayerAction other) => other != null && Name == other.Name;
            public override bool Equals(object obj) => Equals(obj as SecondPlayerAction);
            public override int GetHashCode() => Name.GetHashCode();
            public override string ToString() => Name;
        }
    }
}
