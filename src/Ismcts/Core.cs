using System;
using System.Collections.Generic;

namespace Ismcts
{
    /// <summary>
    /// A game at a point in time. It stores the persistent data, defines the actions available to the player about to
    /// act, and defines the scores each player receives if the state is terminal.
    /// </summary>
    /// <typeparam name="TAction">The type of actions taken in this state.</typeparam>
    public interface IState<TAction>
    {
        /// <summary>The player who must act in this state, numbered 0 to n-1.</summary>
        int ActivePlayer { get; }

        /// <summary>All valid actions for the active player. The game has ended if and only if this is empty.</summary>
        List<TAction> ValidActions();

        /// <summary>
        /// The score each player receives for this terminal state, or <c>null</c> if the state is not terminal.
        /// </summary>
        double[] Scores();
    }

    /// <summary>A game state that is fully visible to all players.</summary>
    /// <typeparam name="TSelf">The concrete state type (enables <see cref="Copy"/> to be strongly typed).</typeparam>
    /// <typeparam name="TAction">The type of actions taken in this state.</typeparam>
    public interface IVisibleState<TSelf, TAction> : IState<TAction>
        where TSelf : IVisibleState<TSelf, TAction>
    {
        /// <summary>
        /// A copy of this state. Any data that changes over a game must be deep-copied; immutable data may be shared.
        /// </summary>
        TSelf Copy();
    }

    /// <summary>
    /// An action with no randomness, fully visible to everyone, whose outcome is therefore completely predictable.
    /// </summary>
    /// <remarks>
    /// Implementations are used as dictionary keys, so <see cref="object.Equals(object)"/> and
    /// <see cref="object.GetHashCode"/> must be overridden (or the action should be a record).
    /// </remarks>
    public interface IDeterministicAction<TState>
    {
        /// <summary>
        /// Applies this action to <paramref name="state"/>. The state may be mutated; returning the mutated state is
        /// faster than allocating a new one.
        /// </summary>
        TState ApplyToState(TState state);
    }

    /// <summary>An action that may involve randomness.</summary>
    public interface IStochasticAction<TState>
    {
        /// <summary>Applies this action to <paramref name="state"/>, using <paramref name="rand"/> for game mechanics.</summary>
        TState ApplyToState(TState state, Random rand);
    }

    /// <summary>
    /// An action that may involve randomness and whose details may be partially or entirely hidden from other players.
    /// Two different actions may be indistinguishable from a given player's point of view, so actions are observed by
    /// players as <i>moves</i>.
    /// </summary>
    public interface IObservableAction<TState>
    {
        /// <summary>Applies this action to <paramref name="state"/>, using <paramref name="rand"/> for game mechanics.</summary>
        TState ApplyToState(TState state, Random rand);

        /// <summary>
        /// The move representing this action as seen by <paramref name="observer"/>. When the observer is the player
        /// performing the action, the move must represent it fully (a singleton). The returned object is used as a
        /// dictionary key, so it must override <see cref="object.Equals(object)"/> and <see cref="object.GetHashCode"/>.
        /// </summary>
        /// <param name="context">The state that generated this action. Must not be mutated.</param>
        /// <param name="observer">The player observing the action.</param>
        object Observe(TState context, int observer);
    }

    /// <summary>A player's knowledge of the game state.</summary>
    public interface IInfoSet<TState, TAction>
    {
        /// <summary>The player that owns this information set.</summary>
        int Owner { get; }

        /// <summary>
        /// A randomized state that could be the true game state given the knowledge in this information set. The
        /// returned state must not share mutable data with this information set, and this method must not mutate it.
        /// </summary>
        TState Determinize(Random rand);

        /// <summary>The valid actions for the owner of this information set.</summary>
        List<TAction> ValidActions();
    }

    /// <summary>
    /// A game state that can name each player's information set.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is what separates <c>Ismcts.SingleObserver</c> and <c>Ismcts.MultiObserver</c> from the fidelity port
    /// in <c>Ismcts.Upstream</c>: the upstream search keys its nodes on the sequence of observed moves, which is the
    /// same thing as the acting player's information set only when everyone's private information is public.
    /// </para>
    /// <para>
    /// <see cref="InfoSetKey"/> must return a string that is equal for two states if and only if <c>player</c>
    /// cannot tell them apart. It must therefore include everything that player has observed — typically the public
    /// history, any private cards or tiles they hold, and their own hidden resources — and nothing they have not.
    /// Within one search the same information set must always produce the same string, so the string is stable across
    /// determinizations; it is used as a dictionary key, so it is worth caching per state instance.
    /// </para>
    /// <para>
    /// The search computes this for <i>every</i> player, including the opponent, from a determinized state. That is
    /// intentional: an opponent node has to be keyed on the opponent's information set for the opponent's decision to
    /// be modelled at all. A player's own tree only ever reads nodes belonging to that player.
    /// </para>
    /// </remarks>
    /// <typeparam name="TAction">The type of actions taken in this state.</typeparam>
    public interface IInformationState<TAction> : IState<TAction>
    {
        /// <summary>
        /// A key that identifies <paramref name="player"/>'s information set at this state. See the type remarks for the
        /// exact contract; returning a constant string is always safe but collapses the search into the upstream
        /// behaviour.
        /// </summary>
        /// <param name="player">The player whose knowledge is being identified, numbered 0 to n-1.</param>
        string InfoSetKey(int player);
    }

    /// <summary>Upper confidence bound 1 applied to trees (UCT).</summary>
    public sealed class Uct
    {
        /// <summary>The recommended exploration parameter for scores in [0, 1].</summary>
        public static readonly double DefaultExploration = Math.Sqrt(2.0);

        /// <summary>UCT with the recommended defaults: sqrt(2) and <see cref="FavorUnexplored"/> enabled.</summary>
        public Uct() : this(DefaultExploration, true) { }

        /// <param name="explorationParam">
        /// Higher values explore more, lower values exploit more. Recommended value is sqrt(2) when scores are in
        /// [0, 1]; may be tuned for search quality.
        /// </param>
        /// <param name="favorUnexplored">
        /// If true, branches that have never been explored take priority over any other; ties are broken at random.
        /// Recommended unless the branching factor is very high.
        /// </param>
        public Uct(double explorationParam, bool favorUnexplored)
        {
            ExplorationParam = explorationParam;
            FavorUnexplored = favorUnexplored;
        }

        public double ExplorationParam { get; }
        public bool FavorUnexplored { get; }
    }

    /// <summary>
    /// Limits on the duration and iteration count of a search, plus the UCT policy and thread count.
    /// </summary>
    /// <remarks>
    /// Search continues until at least <see cref="MinTime"/> has passed even if it exceeds <see cref="MaxIters"/>.
    /// After that it stops once either <see cref="MaxTime"/> or <see cref="MaxIters"/> is reached. The actual duration
    /// may exceed <see cref="MaxTime"/> by however long the running iterations take to finish.
    /// </remarks>
    public sealed class SearchParameters
    {
        public SearchParameters(long minTime, long maxTime, int maxIters, Uct uct, int threadCount)
        {
            if (minTime < 0) throw new ArgumentOutOfRangeException(nameof(minTime), "time cannot be negative");
            if (minTime > maxTime) throw new ArgumentException("the minimum time cannot be larger than the maximum time", nameof(minTime));
            if (maxIters < 0) throw new ArgumentOutOfRangeException(nameof(maxIters), "iterations cannot be negative");
            if (threadCount < 1) throw new ArgumentOutOfRangeException(nameof(threadCount), "thread count must be at least 1");

            MinTime = minTime;
            MaxTime = maxTime;
            MaxIters = maxIters;
            Uct = uct ?? throw new ArgumentNullException(nameof(uct));
            ThreadCount = threadCount;
        }

        public long MinTime { get; }
        public long MaxTime { get; }
        public int MaxIters { get; }
        public Uct Uct { get; }
        public int ThreadCount { get; }
    }

    /// <summary>The results of a search.</summary>
    public sealed class SearchResults<TAction>
    {
        public SearchResults(TAction bestAction, double itersPerThread, long duration, int numNodes, int numStates,
            Dictionary<TAction, int> actionVisits = null, Dictionary<TAction, double> actionValues = null)
        {
            BestAction = bestAction;
            ItersPerThread = itersPerThread;
            Duration = duration;
            NumNodes = numNodes;
            NumStates = numStates;
            ActionVisits = actionVisits;
            ActionValues = actionValues;
        }

        /// <summary>The best action found by the search, or <c>default</c> if there were no valid actions.</summary>
        public TAction BestAction { get; }

        /// <summary>The average number of iterations performed per thread.</summary>
        public double ItersPerThread { get; }

        /// <summary>The time taken to complete the search, in milliseconds.</summary>
        public long Duration { get; }

        /// <summary>The number of nodes searched.</summary>
        public int NumNodes { get; }

        /// <summary>The number of unique states encountered; 0 when no transposition table was used.</summary>
        public int NumStates { get; }

        /// <summary>
        /// How often each action at the root was selected, or <c>null</c> when the algorithm does not report it.
        /// </summary>
        /// <remarks>
        /// This is the search's own distribution over actions: the visit shares are an estimate of the average strategy,
        /// which is a more useful thing to inspect than <see cref="BestAction"/> (the arg-max of a noisy estimate).
        /// </remarks>
        public Dictionary<TAction, int> ActionVisits { get; }

        /// <summary>
        /// The mean score the searching player expects from each root action, or <c>null</c> when the algorithm does
        /// not report it.
        /// </summary>
        /// <remarks>
        /// This is in the [0, 1] scale the search uses internally for UCT, not in the game's own score units: a game
        /// whose <see cref="IState{TAction}.Scores"/> returns net chips has to map it back itself.
        /// </remarks>
        public Dictionary<TAction, double> ActionValues { get; }
    }
}
