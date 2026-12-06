using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace Ismcts
{
    /// <summary>A node in a search tree, storing visit statistics and its children.</summary>
    /// <typeparam name="TBranch">The type of object connecting nodes: an action, or an observed move.</typeparam>
    internal interface ISearchNode<TBranch>
    {
        int VisitCount { get; }
        double TotalScore(int activePlayer);
        ISearchNode<TBranch> GetChild(TBranch branch);
        int SelectCount(TBranch branch);
        int AvailableCount(TBranch branch);
        object StatsLock { get; }
    }

    /// <summary>
    /// A distribution of states reached via a particular sequence of actions. Each action leading from a node maps to a
    /// unique child node. Actions are used as dictionary keys, so they must override Equals and GetHashCode.
    /// </summary>
    internal sealed class ActionSeqNode<TAction> : ISearchNode<TAction>
    {
        private readonly object _statsLock = new object();
        private readonly object _childCreationLock = new object();
        private readonly ConcurrentDictionary<TAction, ActionSeqNode<TAction>> _children =
            new ConcurrentDictionary<TAction, ActionSeqNode<TAction>>();
        private readonly double[] _totalScores;

        private int _visitCount;
        private int _availableCount;

        public ActionSeqNode(int numPlayers)
        {
            _totalScores = new double[numPlayers];
        }

        public int VisitCount => Volatile.Read(ref _visitCount);

        /// <summary>The number of times this node has been available for selection by its parent.</summary>
        public int AvailableVisits => Volatile.Read(ref _availableCount);

        public double TotalScore(int activePlayer) => _totalScores[activePlayer];

        public object StatsLock => _statsLock;

        public ActionSeqNode<TAction> GetChild(TAction action)
        {
            if (action == null) return null;
            return _children.TryGetValue(action, out ActionSeqNode<TAction> child) ? child : null;
        }

        ISearchNode<TAction> ISearchNode<TAction>.GetChild(TAction branch) => GetChild(branch);

        public int SelectCount(TAction action)
        {
            ActionSeqNode<TAction> child = GetChild(action);
            return child == null ? 0 : child.VisitCount;
        }

        public int AvailableCount(TAction action)
        {
            ActionSeqNode<TAction> child = GetChild(action);
            return child == null ? 0 : child.AvailableVisits;
        }

        public void CreateChildIfNotPresent(TAction action)
        {
            if (_children.ContainsKey(action)) return;

            lock (_childCreationLock)
            {
                if (!_children.ContainsKey(action))
                    _children.TryAdd(action, new ActionSeqNode<TAction>(_totalScores.Length));
            }
        }

        public void UpdateScores(double[] scores)
        {
            lock (_statsLock)
            {
                _visitCount++;
                for (int i = 0; i < scores.Length; i++)
                    _totalScores[i] += scores[i];
            }
        }

        public void IncAvailableCount()
        {
            lock (_statsLock)
            {
                _availableCount++;
            }
        }

        public int NumNodes()
        {
            int num = 1;
            foreach (ActionSeqNode<TAction> child in _children.Values)
                num += child.NumNodes();
            return num;
        }

        public override string ToString() => $"ActionSeqNode{{visits={VisitCount}, available={AvailableVisits}}}";
    }

    /// <summary>
    /// A distribution of states reached via a particular sequence of moves. Each move leading from a node maps to a
    /// unique child node. Nodes of this type belong to a single player, since moves do too.
    /// </summary>
    /// <remarks>
    /// Children are keyed by the <c>object</c> returned from <c>IObservableAction.Observe</c>, which is a
    /// move and not necessarily the action type, hence the separate key type used inside.
    /// </remarks>
    /// <typeparam name="TAction">The action type of the player who owns this tree, used for branch selection.</typeparam>
    internal sealed class MoveSeqNode<TAction> : ISearchNode<TAction>
    {
        private readonly object _statsLock = new object();
        private readonly object _childCreationLock = new object();
        private readonly ConcurrentDictionary<object, MoveSeqNode<TAction>> _children =
            new ConcurrentDictionary<object, MoveSeqNode<TAction>>();

        private int _visitCount;
        private int _availableCount;
        private double _totalScore;

        public int VisitCount => Volatile.Read(ref _visitCount);

        /// <summary>The number of times this node has been available for selection by its parent.</summary>
        public int AvailableVisits => Volatile.Read(ref _availableCount);

        // The active player is irrelevant for this type of node: each node belongs to exactly one player.
        public double TotalScore(int activePlayer) => _totalScore;

        public object StatsLock => _statsLock;

        /// <summary>The child reached by the move that <paramref name="action"/> is observed as.</summary>
        public MoveSeqNode<TAction> GetChild(TAction action) => GetChild((object)action);

        public MoveSeqNode<TAction> GetChild(object move)
        {
            if (move == null) return null;
            return _children.TryGetValue(move, out MoveSeqNode<TAction> child) ? child : null;
        }

        ISearchNode<TAction> ISearchNode<TAction>.GetChild(TAction branch) => GetChild((object)branch);

        public int SelectCount(TAction action)
        {
            MoveSeqNode<TAction> child = GetChild((object)action);
            return child == null ? 0 : child.VisitCount;
        }

        public int AvailableCount(TAction action)
        {
            MoveSeqNode<TAction> child = GetChild((object)action);
            return child == null ? 0 : child.AvailableVisits;
        }

        public void CreateChildIfNotPresent(object move)
        {
            if (_children.ContainsKey(move)) return;

            lock (_childCreationLock)
            {
                if (!_children.ContainsKey(move))
                    _children.TryAdd(move, new MoveSeqNode<TAction>());
            }
        }

        public void IncAvailableCount()
        {
            lock (_statsLock)
            {
                _availableCount++;
            }
        }

        public void UpdateScore(double score)
        {
            lock (_statsLock)
            {
                _visitCount++;
                _totalScore += score;
            }
        }

        public int NumNodes()
        {
            int num = 1;
            foreach (MoveSeqNode<TAction> child in _children.Values)
                num += child.NumNodes();
            return num;
        }

        public override string ToString() =>
            $"MoveSeqNode{{visits={VisitCount}, available={AvailableVisits}, score={_totalScore}}}";
    }

    /// <summary>A node that represents a particular game state, with one child per action.</summary>
    internal sealed class StateNode<TSelf, TAction> : ISearchNode<TAction>
        where TSelf : IVisibleState<TSelf, TAction>
        where TAction : IDeterministicAction<TSelf>
    {
        private readonly object _statsLock = new object();
        private readonly object _childCreationLock = new object();
        private readonly ConcurrentDictionary<TAction, StateNode<TSelf, TAction>> _children =
            new ConcurrentDictionary<TAction, StateNode<TSelf, TAction>>();
        private readonly double[] _totalScores;

        private int _visitCount;

        public StateNode(int numPlayers, TSelf state)
        {
            State = state;
            _totalScores = new double[numPlayers];
        }

        public TSelf State { get; }

        public int VisitCount => Volatile.Read(ref _visitCount);

        public double TotalScore(int activePlayer) => _totalScores[activePlayer];

        public object StatsLock => _statsLock;

        public StateNode<TSelf, TAction> GetChild(TAction action)
        {
            if (action == null) return null;
            return _children.TryGetValue(action, out StateNode<TSelf, TAction> child) ? child : null;
        }

        ISearchNode<TAction> ISearchNode<TAction>.GetChild(TAction branch) => GetChild(branch);

        public int SelectCount(TAction action)
        {
            StateNode<TSelf, TAction> child = GetChild(action);
            return child == null ? 0 : child.VisitCount;
        }

        // In closed-loop MCTS a branch is available every time this node is visited, so the availability count of every
        // branch is the visit count of this node.
        public int AvailableCount(TAction action) => VisitCount;

        public void CreateChildIfNotPresent(TAction action, ITranspositionTable<TSelf, TAction> table)
        {
            if (_children.ContainsKey(action)) return;

            lock (_childCreationLock)
            {
                if (_children.ContainsKey(action)) return;

                TSelf state = action.ApplyToState(State.Copy());
                lock (table)
                {
                    if (table.Contains(state))
                    {
                        _children.TryAdd(action, table.Get(state));
                    }
                    else
                    {
                        var child = new StateNode<TSelf, TAction>(_totalScores.Length, state);
                        _children.TryAdd(action, child);
                        table.Put(state, child);
                    }
                }
            }
        }

        public List<TAction> ValidActions() => State.ValidActions();

        public double[] Scores() => State.Scores();

        public void UpdateScores(double[] scores)
        {
            lock (_statsLock)
            {
                _visitCount++;
                for (int i = 0; i < scores.Length; i++)
                    _totalScores[i] += scores[i];
            }
        }

        public int NumNodes()
        {
            int num = 1;
            foreach (StateNode<TSelf, TAction> child in _children.Values)
                num += child.NumNodes();
            return num;
        }

        public override string ToString() => $"StateNode{{visits={VisitCount}}}";
    }

    /// <summary>
    /// A record of all states encountered during a search, so the stats of states reached by different action paths are
    /// collated instead of kept separate. States are used as keys, so they must override Equals and GetHashCode.
    /// </summary>
    internal interface ITranspositionTable<TSelf, TAction>
        where TSelf : IVisibleState<TSelf, TAction>
        where TAction : IDeterministicAction<TSelf>
    {
        bool Contains(TSelf state);
        StateNode<TSelf, TAction> Get(TSelf state);
        void Put(TSelf state, StateNode<TSelf, TAction> node);
        int Count { get; }
    }

    /// <summary>A transposition table that does nothing, for code paths that must pass one but should not use it.</summary>
    internal sealed class DummyTable<TSelf, TAction> : ITranspositionTable<TSelf, TAction>
        where TSelf : IVisibleState<TSelf, TAction>
        where TAction : IDeterministicAction<TSelf>
    {
        public bool Contains(TSelf state) => false;
        public StateNode<TSelf, TAction> Get(TSelf state) => null;
        public void Put(TSelf state, StateNode<TSelf, TAction> node) { }
        public int Count => 0;
    }

    /// <summary>A real transposition table.</summary>
    internal sealed class RealTable<TSelf, TAction> : ITranspositionTable<TSelf, TAction>
        where TSelf : IVisibleState<TSelf, TAction>
        where TAction : IDeterministicAction<TSelf>
    {
        private readonly Dictionary<TSelf, StateNode<TSelf, TAction>> _table =
            new Dictionary<TSelf, StateNode<TSelf, TAction>>();

        public bool Contains(TSelf state) => _table.ContainsKey(state);

        public StateNode<TSelf, TAction> Get(TSelf state) =>
            _table.TryGetValue(state, out StateNode<TSelf, TAction> node) ? node : null;

        public void Put(TSelf state, StateNode<TSelf, TAction> node) => _table[state] = node;

        public int Count => _table.Count;

        public override string ToString() => "size = " + _table.Count;
    }
}
