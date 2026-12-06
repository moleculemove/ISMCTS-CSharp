using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Ismcts;
using Ismcts.Samples;
using Xunit;

namespace Ismcts.Tests
{
    /// <summary>
    /// Checks the node layout the information-set-keyed procedures actually build, as opposed to the results they
    /// return: opponent nodes must be split by the opponent's own information set, each player's tree must only hold
    /// that player's nodes, and the summary must read the owner's score.
    /// </summary>
    public class InfoSetStructureTests
    {
        private static readonly Uct Exploration = new Uct();

        [Fact]
        public void SingleObserver_SplitsOpponentNodesByTheOpponentsInformationSet()
        {
            // Player 0 holds J and has checked, so player 1 acts holding either Q or K. The two opponent hands are
            // different information sets for player 1 and must therefore land in different nodes.
            var infoSet = new KuhnInfoSet(0, 0, "k");
            var nodes = new ConcurrentDictionary<(int Player, string Key), ActionSeqNode<KuhnAction>>();
            var rand = new Random(5);

            for (int i = 0; i < 300; i++)
                InfoSetProcedures.IterSingleObserver(infoSet, 2, nodes, Exploration, rand);

            Assert.Contains((1, "1|Q|k"), nodes.Keys);
            Assert.Contains((1, "1|K|k"), nodes.Keys);

            // Both opponent nodes must have been expanded, otherwise no decision would ever be modelled there.
            Assert.NotNull(nodes[(1, "1|Q|k")].GetChild(new KuhnAction(KuhnKind.Check)));
            Assert.NotNull(nodes[(1, "1|K|k")].GetChild(new KuhnAction(KuhnKind.Bet)));
        }

        [Fact]
        public void MultiObserver_KeepsOneTreePerPlayerKeyedOnThatPlayersInformationSets()
        {
            var infoSet = new KuhnInfoSet(0, 0, "");
            var trees = new List<ConcurrentDictionary<string, ActionSeqNode<KuhnAction>>>
            {
                new ConcurrentDictionary<string, ActionSeqNode<KuhnAction>>(),
                new ConcurrentDictionary<string, ActionSeqNode<KuhnAction>>(),
            };
            var rand = new Random(6);

            for (int i = 0; i < 300; i++)
                InfoSetProcedures.IterMultiObserver(infoSet, 2, trees, Exploration, rand);

            // Player 0's tree holds only player 0's keys, and vice versa.
            Assert.NotEmpty(trees[0]);
            Assert.NotEmpty(trees[1]);
            Assert.All(trees[0].Keys, key => Assert.StartsWith("0|", key));
            Assert.All(trees[1].Keys, key => Assert.StartsWith("1|", key));

            // Player 0 starts with J; the opponent is Q or K, so both of its keys must appear in its own tree.
            Assert.Contains("0|J|", trees[0].Keys);
            Assert.Contains(trees[1].Keys, key => key.Contains("|Q|"));
            Assert.Contains(trees[1].Keys, key => key.Contains("|K|"));
        }

        [Fact]
        public void Summarize_ReadsTheRequestedOwnersScore()
        {
            var check = new KuhnAction(KuhnKind.Check);
            var bet = new KuhnAction(KuhnKind.Bet);
            var validActions = new List<KuhnAction> { check, bet };

            var root = new ActionSeqNode<KuhnAction>(2);
            root.CreateChildIfNotPresent(check);
            root.CreateChildIfNotPresent(bet);
            root.GetChild(check).UpdateScores(new[] { 0.25, 0.75 });
            root.GetChild(bet).UpdateScores(new[] { 0.5, 0.5 });

            SearchResults<KuhnAction> asPlayerOne = InfoSetProcedures.Summarize(
                new List<ActionSeqNode<KuhnAction>> { root }, 1, validActions, new SearchStats(2, 1), 1, new Random(7));
            SearchResults<KuhnAction> asPlayerZero = InfoSetProcedures.Summarize(
                new List<ActionSeqNode<KuhnAction>> { root }, 0, validActions, new SearchStats(2, 1), 1, new Random(7));

            Assert.Equal(0.75, asPlayerOne.ActionValues[check], 12);
            Assert.Equal(0.50, asPlayerOne.ActionValues[bet], 12);
            Assert.Equal(0.25, asPlayerZero.ActionValues[check], 12);
            Assert.Equal(0.50, asPlayerZero.ActionValues[bet], 12);
        }
    }
}
