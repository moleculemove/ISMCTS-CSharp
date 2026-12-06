using System;
using System.Threading.Tasks;
using Ismcts.Samples;
using Xunit;

namespace Ismcts.Tests
{
    public class NodeTests
    {
        [Fact]
        public void ActionSeqNode_NewNode_StartsEmpty()
        {
            var node = new ActionSeqNode<string>(2);

            Assert.Equal(0, node.VisitCount);
            Assert.Equal(0, node.AvailableVisits);
            Assert.Equal(1, node.NumNodes());
        }

        [Fact]
        public void ActionSeqNode_CreateChild_IsIdempotentAndCountsNodes()
        {
            var node = new ActionSeqNode<string>(2);

            node.CreateChildIfNotPresent("a");
            node.CreateChildIfNotPresent("a");

            Assert.NotNull(node.GetChild("a"));
            Assert.Null(node.GetChild(null));
            Assert.Equal(2, node.NumNodes());
            Assert.Equal(0, node.SelectCount("missing"));
            Assert.Equal(0, node.AvailableCount("missing"));
        }

        [Fact]
        public void ActionSeqNode_UpdateScores_AccumulatesPerPlayerScores()
        {
            var node = new ActionSeqNode<string>(3);

            node.UpdateScores(new[] { 1.0, 2.0, 3.0 });
            node.UpdateScores(new[] { 0.5, 0.5, 0.5 });

            Assert.Equal(2, node.VisitCount);
            Assert.Equal(1.5, node.TotalScore(0), 12);
            Assert.Equal(2.5, node.TotalScore(1), 12);
            Assert.Equal(3.5, node.TotalScore(2), 12);
        }

        [Fact]
        public void ActionSeqNode_IncAvailableCount_DoesNotChangeVisitCount()
        {
            var node = new ActionSeqNode<string>(2);

            node.IncAvailableCount();
            node.IncAvailableCount();

            Assert.Equal(2, node.AvailableVisits);
            Assert.Equal(0, node.VisitCount);

            node.CreateChildIfNotPresent("a");
            node.GetChild("a").UpdateScores(new[] { 1.0, 0.0 });

            Assert.Equal(1, node.SelectCount("a"));
        }

        [Fact]
        public void ActionSeqNode_ParallelUpdateScores_CountsEveryIteration()
        {
            var node = new ActionSeqNode<string>(1);

            Parallel.For(0, 1000, _ => node.UpdateScores(new[] { 1.0 }));

            Assert.Equal(1000, node.VisitCount);
            Assert.Equal(1000.0, node.TotalScore(0), 9);
        }

        [Fact]
        public void ActionSeqNode_ParallelCreateChild_CreatesSingleChild()
        {
            var node = new ActionSeqNode<string>(2);

            Parallel.For(0, 100, _ => node.CreateChildIfNotPresent("x"));

            Assert.Equal(2, node.NumNodes());
            Assert.NotNull(node.GetChild("x"));
        }

        [Fact]
        public void MoveSeqNode_NewNode_StartsEmpty()
        {
            var node = new MoveSeqNode<string>();

            Assert.Equal(0, node.VisitCount);
            Assert.Equal(0, node.AvailableVisits);
            Assert.Equal(1, node.NumNodes());
        }

        [Fact]
        public void MoveSeqNode_GetChild_UsesArbitraryObjectKey()
        {
            var node = new MoveSeqNode<string>();
            object move = Tuple.Create(1, 2);

            node.CreateChildIfNotPresent(move);
            node.CreateChildIfNotPresent(move);

            Assert.NotNull(node.GetChild(Tuple.Create(1, 2)));
            Assert.Null(node.GetChild(Tuple.Create(9, 9)));
            Assert.Equal(2, node.NumNodes());
        }

        [Fact]
        public void MoveSeqNode_UpdateScore_AccumulatesIgnoringPlayer()
        {
            var node = new MoveSeqNode<string>();

            node.UpdateScore(0.25);
            node.UpdateScore(0.25);

            Assert.Equal(2, node.VisitCount);
            Assert.Equal(0.5, node.TotalScore(0), 12);
            Assert.Equal(0.5, node.TotalScore(7), 12);
        }

        [Fact]
        public void StateNode_NewNode_HasInitialGameProperties()
        {
            var node = new StateNode<MancalaState, ChooseHole>(2, new MancalaState());

            Assert.Equal(0, node.VisitCount);
            Assert.Equal(1, node.NumNodes());
            Assert.Equal(6, node.ValidActions().Count);
            Assert.Null(node.Scores());
            foreach (ChooseHole action in node.ValidActions())
                Assert.Equal(node.VisitCount, node.AvailableCount(action));
        }

        [Fact]
        public void StateNode_DummyTable_CreatesChildPerAction()
        {
            var node = new StateNode<MancalaState, ChooseHole>(2, new MancalaState());
            var table = new DummyTable<MancalaState, ChooseHole>();

            node.CreateChildIfNotPresent(new ChooseHole(0), table);
            node.CreateChildIfNotPresent(new ChooseHole(1), table);

            Assert.NotNull(node.GetChild(new ChooseHole(0)));
            Assert.NotNull(node.GetChild(new ChooseHole(1)));
            Assert.Equal(3, node.NumNodes());

            // Creating the same action again does not add a node.
            node.CreateChildIfNotPresent(new ChooseHole(0), table);
            Assert.Equal(3, node.NumNodes());
        }

        [Fact]
        public void StateNode_RealTable_StoresAndRetrievesNodes()
        {
            var table = new RealTable<MancalaState, ChooseHole>();
            var state = new MancalaState();

            Assert.False(table.Contains(state));
            Assert.Null(table.Get(state));
            Assert.Equal(0, table.Count);

            var node = new StateNode<MancalaState, ChooseHole>(2, state);
            table.Put(state, node);

            Assert.True(table.Contains(state));
            Assert.Same(node, table.Get(state));
            Assert.Equal(1, table.Count);

            // Putting an equal state again updates the existing entry rather than growing the table.
            table.Put(new MancalaState(), node);
            Assert.Equal(1, table.Count);
        }

        [Fact]
        public void StateNode_RealTable_ReusesNodeForEqualState()
        {
            var action = new ChooseHole(0);
            var afterState = action.ApplyToState(new MancalaState());

            var table = new RealTable<MancalaState, ChooseHole>();
            var existing = new StateNode<MancalaState, ChooseHole>(2, afterState);
            table.Put(afterState, existing);

            // Applying the same action to an equal starting state must land on the node already in the table.
            var root = new StateNode<MancalaState, ChooseHole>(2, new MancalaState());
            root.CreateChildIfNotPresent(action, table);

            Assert.Same(existing, root.GetChild(action));
            Assert.Equal(1, table.Count);
        }

        [Fact]
        public void DummyTable_AlwaysMissesAndHoldsNothing()
        {
            var table = new DummyTable<MancalaState, ChooseHole>();
            var state = new MancalaState();
            var node = new StateNode<MancalaState, ChooseHole>(2, state);

            Assert.False(table.Contains(state));
            Assert.Null(table.Get(state));

            table.Put(state, node);

            Assert.False(table.Contains(state));
            Assert.Null(table.Get(state));
            Assert.Equal(0, table.Count);
        }
    }
}
