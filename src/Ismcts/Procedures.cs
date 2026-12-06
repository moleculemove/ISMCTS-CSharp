using System;
using System.Collections.Generic;

namespace Ismcts
{
    /// <summary>The iteration procedures shared by all the algorithms.</summary>
    internal static class Procedures
    {
        /// <summary>Does one iteration of closed-loop MCTS (selection, expansion, simulation, backpropagation).</summary>
        public static void IterMcts<TSelf, TAction>(
            StateNode<TSelf, TAction> rootNode,
            Uct uct,
            Random rand,
            ITranspositionTable<TSelf, TAction> table)
            where TSelf : IVisibleState<TSelf, TAction>
            where TAction : IDeterministicAction<TSelf>
        {
            // The path of traversal through the search tree.
            var nodePath = new List<StateNode<TSelf, TAction>> { rootNode };
            StateNode<TSelf, TAction> currentNode = rootNode;

            // Selection and expansion - descend by UCT, expanding where necessary.
            bool continueSelection = true;
            while (currentNode.Scores() == null && continueSelection)
            {
                TAction selectedAction = UctSelection<TAction>(currentNode, currentNode.ValidActions(),
                    currentNode.State.ActivePlayer, uct, rand);

                currentNode.CreateChildIfNotPresent(selectedAction, table);
                StateNode<TSelf, TAction> selectedChild = currentNode.GetChild(selectedAction);

                if (selectedChild.VisitCount == 0) continueSelection = false;

                currentNode = selectedChild;
                nodePath.Add(currentNode);
            }

            // Simulation - choose random actions until the game is decided.
            TSelf simulatedState = currentNode.State.Copy();
            while (simulatedState.Scores() == null)
            {
                List<TAction> validActions = simulatedState.ValidActions();
                TAction action = validActions[rand.Next(validActions.Count)];
                simulatedState = action.ApplyToState(simulatedState);
            }

            // Backpropagation - update every node on the path with the simulation result.
            double[] scores = simulatedState.Scores();
            for (int i = nodePath.Count - 1; i >= 0; i--)
                nodePath[i].UpdateScores(scores);
        }

        /// <summary>Does one iteration of open-loop MCTS.</summary>
        public static void IterOlmcts<TSelf, TAction>(
            TSelf rootState,
            ActionSeqNode<TAction> rootNode,
            Uct uct,
            Random rand)
            where TSelf : IVisibleState<TSelf, TAction>
            where TAction : IStochasticAction<TSelf>
        {
            IterActionSeq(rootState.Copy(), rootNode, uct, rand);
        }

        /// <summary>Does one iteration of ISMCTS.</summary>
        public static void IterIsmcts<TState, TAction>(
            IInfoSet<TState, TAction> infoSet,
            ActionSeqNode<TAction> rootNode,
            Uct uct,
            Random rand)
            where TState : IState<TAction>
            where TAction : IStochasticAction<TState>
        {
            // Search a randomly determinized state that is consistent with the searcher's information set.
            IterActionSeq(infoSet.Determinize(rand), rootNode, uct, rand);
        }

        /// <summary>Does one iteration of MO-ISMCTS.</summary>
        public static void IterMoismcts<TState, TAction>(
            IInfoSet<TState, TAction> infoSet,
            List<MoveSeqNode<TAction>> rootNodes,
            Uct uct,
            Random rand)
            where TState : IState<TAction>
            where TAction : IObservableAction<TState>
        {
            // The path of traversal through each player's tree. The first element is the root nodes, the second is the
            // nodes one level down, and so on.
            var nodeLevels = new List<List<MoveSeqNode<TAction>>> { rootNodes };
            List<MoveSeqNode<TAction>> currentNodes = rootNodes;

            // The current node in the tree of the player doing the search.
            MoveSeqNode<TAction> activeNode = currentNodes[infoSet.Owner];

            TState simulatedState = infoSet.Determinize(rand);

            // These are singleton moves from the point of view of the active player.
            List<TAction> validActions = simulatedState.ValidActions();
            int activePlayer = simulatedState.ActivePlayer;

            // Selection and expansion - descend by UCT, expanding in every player's tree as we go.
            bool continueSelection = true;
            while (simulatedState.Scores() == null && continueSelection)
            {
                TAction selectedAction = UctSelection<TAction>(activeNode, validActions, activePlayer, uct, rand);

                foreach (TAction action in validActions)
                {
                    // Children are created under the action object itself here, while the descent below creates them
                    // under whatever Observe() returns. The two are the same child only when a player observes their
                    // own action as itself, which IObservableAction asks for but the type does not enforce. This
                    // matches the Java original and is left as-is for bit-for-bit comparison; Ismcts.MultiObserver
                    // keys on (player, information set) instead.
                    activeNode.CreateChildIfNotPresent(action);
                    activeNode.GetChild(action).IncAvailableCount();
                }

                MoveSeqNode<TAction> selectedChild = activeNode.GetChild(selectedAction);
                if (selectedChild.VisitCount == 0) continueSelection = false;

                // Use the selected action to descend through every player's tree.
                var nextLevel = new List<MoveSeqNode<TAction>>(currentNodes.Count);
                nodeLevels.Add(nextLevel);
                for (int pov = 0; pov < currentNodes.Count; pov++)
                {
                    object move = selectedAction.Observe(simulatedState, pov);
                    MoveSeqNode<TAction> node = currentNodes[pov];
                    node.CreateChildIfNotPresent(move);
                    nextLevel.Add(node.GetChild(move));
                }
                currentNodes = nextLevel;

                // Set up for the next selection.
                simulatedState = selectedAction.ApplyToState(simulatedState, rand);
                validActions = simulatedState.ValidActions();
                activePlayer = simulatedState.ActivePlayer;
                activeNode = currentNodes[activePlayer];
            }

            // Simulation - choose random actions until the game is decided.
            while (simulatedState.Scores() == null)
            {
                TAction action = validActions[rand.Next(validActions.Count)];
                simulatedState = action.ApplyToState(simulatedState, rand);
                validActions = simulatedState.ValidActions();
            }

            // Backpropagation - update every node on every player's path.
            double[] scores = simulatedState.Scores();
            for (int level = nodeLevels.Count - 1; level >= 0; level--)
            {
                List<MoveSeqNode<TAction>> nodeLevel = nodeLevels[level];
                for (int pov = 0; pov < nodeLevel.Count; pov++)
                    nodeLevel[pov].UpdateScore(scores[pov]);
            }
        }

        /// <summary>Selects a branch from a node using UCT, breaking ties at random.</summary>
        public static TBranch UctSelection<TBranch>(
            ISearchNode<TBranch> parent,
            List<TBranch> branches,
            int activePlayer,
            Uct uct,
            Random rand)
        {
            if (parent.VisitCount == 0)
                return branches[rand.Next(branches.Count)];

            List<TBranch> maxBranches = null;
            double maxUctValue = double.NegativeInfinity;

            lock (parent.StatsLock)
            {
                foreach (TBranch branch in branches)
                {
                    ISearchNode<TBranch> child = parent.GetChild(branch);
                    double uctValue;

                    if (child == null || child.VisitCount == 0
                        || parent.AvailableCount(branch) == 0
                        || parent.SelectCount(branch) == 0)
                    {
                        uctValue = uct.FavorUnexplored
                            ? double.PositiveInfinity
                            : parent.TotalScore(activePlayer) / parent.VisitCount;
                    }
                    else
                    {
                        double exploitation;
                        lock (child.StatsLock)
                        {
                            exploitation = child.TotalScore(activePlayer) / child.VisitCount;
                        }
                        double exploration = uct.ExplorationParam *
                            Math.Sqrt(Math.Log(parent.AvailableCount(branch)) / parent.SelectCount(branch));
                        uctValue = exploitation + exploration;
                    }

                    if (uctValue == maxUctValue)
                    {
                        maxBranches.Add(branch);
                    }
                    else if (uctValue > maxUctValue)
                    {
                        maxUctValue = uctValue;
                        maxBranches = new List<TBranch> { branch };
                    }
                }
            }

            return maxBranches[rand.Next(maxBranches.Count)];
        }

        /// <summary>The most visited child of <paramref name="node"/>, with ties broken at random.</summary>
        public static TBranch MostVisited<TBranch>(ISearchNode<TBranch> node, List<TBranch> branches, Random rand)
        {
            List<TBranch> maxBranches = null;
            int maxVisits = 0;

            foreach (TBranch branch in branches)
            {
                ISearchNode<TBranch> child = node.GetChild(branch);
                int visitCount = child?.VisitCount ?? 0;

                if (visitCount > maxVisits)
                {
                    maxVisits = visitCount;
                    maxBranches = new List<TBranch> { branch };
                }
                else if (visitCount == maxVisits)
                {
                    (maxBranches ??= new List<TBranch>()).Add(branch);
                }
            }

            if (maxBranches == null || maxBranches.Count == 0)
                return branches[rand.Next(branches.Count)];

            return maxBranches[rand.Next(maxBranches.Count)];
        }

        /// <summary>Shared by OLMCTS and ISMCTS: one iteration over an action-sequence tree.</summary>
        private static void IterActionSeq<TState, TAction>(
            TState simulatedState,
            ActionSeqNode<TAction> rootNode,
            Uct uct,
            Random rand)
            where TState : IState<TAction>
            where TAction : IStochasticAction<TState>
        {
            var nodePath = new List<ActionSeqNode<TAction>> { rootNode };
            ActionSeqNode<TAction> currentNode = rootNode;

            List<TAction> validActions = simulatedState.ValidActions();

            // Selection and expansion.
            bool continueSelection = true;
            while (simulatedState.Scores() == null && continueSelection)
            {
                TAction selectedAction = UctSelection<TAction>(currentNode, validActions, simulatedState.ActivePlayer, uct, rand);

                // Every branch taken from this node counts as available once.
                foreach (TAction action in validActions)
                {
                    currentNode.CreateChildIfNotPresent(action);
                    currentNode.GetChild(action).IncAvailableCount();
                }

                ActionSeqNode<TAction> selectedChild = currentNode.GetChild(selectedAction);
                if (selectedChild.VisitCount == 0) continueSelection = false;

                simulatedState = selectedAction.ApplyToState(simulatedState, rand);
                validActions = simulatedState.ValidActions();

                currentNode = selectedChild;
                nodePath.Add(currentNode);
            }

            // Simulation.
            while (simulatedState.Scores() == null)
            {
                TAction action = validActions[rand.Next(validActions.Count)];
                simulatedState = action.ApplyToState(simulatedState, rand);
                validActions = simulatedState.ValidActions();
            }

            // Backpropagation.
            double[] scores = simulatedState.Scores();
            for (int i = nodePath.Count - 1; i >= 0; i--)
                nodePath[i].UpdateScores(scores);
        }
    }
}
