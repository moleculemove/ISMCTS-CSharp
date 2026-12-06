using System.Collections.Generic;

namespace Ismcts
{
    internal static class Vote
    {
        /// <summary>Picks the action with the most votes; ties are broken arbitrarily.</summary>
        public static TAction Pick<TAction>(Dictionary<TAction, int> votes)
        {
            TAction best = default(TAction);
            int bestCount = -1;
            foreach (KeyValuePair<TAction, int> vote in votes)
            {
                if (vote.Value > bestCount)
                {
                    bestCount = vote.Value;
                    best = vote.Key;
                }
            }
            return best;
        }

        public static void Add<TAction>(Dictionary<TAction, int> votes, TAction action)
        {
            votes[action] = votes.TryGetValue(action, out int count) ? count + 1 : 1;
        }
    }
}
