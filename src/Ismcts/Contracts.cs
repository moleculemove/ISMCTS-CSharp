using System;
using System.Collections.Generic;

namespace Ismcts
{
    /// <summary>Closed-loop MCTS: deterministic games of perfect information.</summary>
    /// <seealso cref="Ismcts.ClosedLoop.RootParallel"/>
    /// <seealso cref="Ismcts.ClosedLoop.TreeParallel"/>
    public interface IMcts
    {
        /// <param name="numPlayers">The number of players in the game.</param>
        /// <param name="rootState">The state from which to begin the search. Must have at least one valid action.</param>
        /// <param name="parameters">The search parameters.</param>
        /// <param name="rand">A source of randomness used by the algorithm (not by game mechanics).</param>
        /// <param name="useTable">
        /// Whether to use a transposition table. If true, the state type must override Equals and GetHashCode.
        /// </param>
        SearchResults<TAction> Search<TSelf, TAction>(int numPlayers, TSelf rootState, SearchParameters parameters,
            Random rand, bool useTable)
            where TSelf : IVisibleState<TSelf, TAction>
            where TAction : IDeterministicAction<TSelf>;
    }

    /// <summary>Open-loop MCTS: stochastic games, non-discrete states, information hidden from everyone.</summary>
    /// <seealso cref="Ismcts.OpenLoop.RootParallel"/>
    /// <seealso cref="Ismcts.OpenLoop.TreeParallel"/>
    public interface IOlMcts
    {
        SearchResults<TAction> Search<TSelf, TAction>(int numPlayers, TSelf rootState, SearchParameters parameters,
            Random rand)
            where TSelf : IVisibleState<TSelf, TAction>
            where TAction : IStochasticAction<TSelf>;
    }

    /// <summary>Information set MCTS: imperfect information where every action is fully visible to everyone.</summary>
    /// <seealso cref="Ismcts.Upstream.SingleObserver.RootParallel"/>
    /// <seealso cref="Ismcts.Upstream.SingleObserver.TreeParallel"/>
    public interface IIsmcts
    {
        /// <param name="numPlayers">The number of players in the game.</param>
        /// <param name="infoSet">The information set of the player doing the search.</param>
        /// <param name="parameters">The search parameters.</param>
        /// <param name="rand">A source of randomness used by both the algorithm and game mechanics.</param>
        SearchResults<TAction> Search<TState, TAction>(int numPlayers, IInfoSet<TState, TAction> infoSet,
            SearchParameters parameters, Random rand)
            where TState : IState<TAction>
            where TAction : IStochasticAction<TState>;
    }

    /// <summary>
    /// Multiple-observer ISMCTS: imperfect information where players observe actions as moves, possibly seeing only
    /// part of them (hearts, cribbage, poker).
    /// </summary>
    /// <seealso cref="Ismcts.Upstream.MultiObserver.RootParallel"/>
    /// <seealso cref="Ismcts.Upstream.MultiObserver.TreeParallel"/>
    public interface IMoIsmcts
    {
        SearchResults<TAction> Search<TState, TAction>(int numPlayers, IInfoSet<TState, TAction> infoSet,
            SearchParameters parameters, Random rand)
            where TState : IState<TAction>
            where TAction : IObservableAction<TState>;
    }

    /// <summary>
    /// Information set MCTS over a state that can name every player's information set.
    /// </summary>
    /// <remarks>
    /// The difference from <see cref="IIsmcts"/> is the constraint: <c>IInformationState</c> lets the
    /// search key each node on the acting player's information set, so an opponent holding a different private card
    /// gets a different node. <see cref="IIsmcts"/> can only key on the sequence of moves, which merges those nodes.
    /// </remarks>
    /// <seealso cref="SingleObserver.RootParallel"/>
    /// <seealso cref="SingleObserver.TreeParallel"/>
    public interface ISingleObserverSearch
    {
        SearchResults<TAction> Search<TState, TAction>(int numPlayers, IInfoSet<TState, TAction> infoSet,
            SearchParameters parameters, Random rand)
            where TState : IInformationState<TAction>
            where TAction : IStochasticAction<TState>;
    }

    /// <summary>
    /// Multiple-observer ISMCTS over a state that can name every player's information set: one tree per player, each
    /// keyed on its owner's information sets.
    /// </summary>
    /// <remarks>
    /// The upstream algorithm builds one tree per player too, but seeds every root empty and keys its nodes on the
    /// observed move, so all the trees end up identical and the result equals plain ISMCTS. The README covers this
    /// under "Opponent-tree nodes".
    /// </remarks>
    /// <seealso cref="MultiObserver.RootParallel"/>
    /// <seealso cref="MultiObserver.TreeParallel"/>
    public interface IMultiObserverSearch
    {
        SearchResults<TAction> Search<TState, TAction>(int numPlayers, IInfoSet<TState, TAction> infoSet,
            SearchParameters parameters, Random rand)
            where TState : IInformationState<TAction>
            where TAction : IStochasticAction<TState>;
    }
}
