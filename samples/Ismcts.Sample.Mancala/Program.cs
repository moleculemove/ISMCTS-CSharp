using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Ismcts;

namespace Ismcts.Samples
{
    /// <summary>
    /// One game of mancala: player 0 searches with MCTS, player 1 plays uniformly at random.
    /// Run with: dotnet run -c Release --project samples/Ismcts.Sample.Mancala
    /// </summary>
    internal static class Program
    {
        private const int MoveTimeMs = 100;

        private static void Main()
        {
            var rand = new Random(7);
            var state = new MancalaState();
            var parameters = new SearchParameters(0, MoveTimeMs, 500000, new Uct(), 1);
            var mcts = new Ismcts.ClosedLoop.RootParallel();

            Console.WriteLine("player 0: MCTS (" + MoveTimeMs + " ms per move)   player 1: uniform random");
            Console.WriteLine("board: [store 0] holes 0-5 | holes 7-12 [store 1]");
            Console.WriteLine();
            Console.WriteLine("  -  start        " + Board(state.Holes));

            for (int move = 1; move <= 80; move++)
            {
                double[] terminal = state.Scores();
                if (terminal != null)
                {
                    ShowResult(state, terminal);
                    return;
                }

                List<ChooseHole> actions = state.ValidActions();
                if (actions.Count == 0) break;

                int player = state.ActivePlayer;
                ChooseHole chosen;
                string note;

                if (player == 0)
                {
                    SearchResults<ChooseHole> results = mcts
                        .Search<MancalaState, ChooseHole>(2, state.Copy(), parameters, rand, false);
                    chosen = results.BestAction;
                    note = "mcts " + (long)results.ItersPerThread + " iters";
                }
                else
                {
                    chosen = actions[rand.Next(actions.Count)];
                    note = "random";
                }

                chosen.ApplyToState(state);
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "{0,3}  P{1} {2,-8} {3}   {4}", move, player, chosen, Board(state.Holes), note).TrimEnd());
            }

            double[] final = state.Scores();
            if (final != null) ShowResult(state, final);
            else Console.WriteLine("stopped after 80 moves without a result");
        }

        private static void ShowResult(MancalaState state, double[] scores)
        {
            Console.WriteLine();
            Console.WriteLine("final  " + Board(state.Holes));
            Console.WriteLine("stores: player 0 = " + state.Holes[6] + ", player 1 = " + state.Holes[13]);
            Console.WriteLine(scores[0] > scores[1] ? "player 0 wins"
                : scores[1] > scores[0] ? "player 1 wins"
                : "draw");
        }

        private static string Board(int[] holes)
        {
            var line = new StringBuilder();
            line.Append('[').Append(holes[6].ToString("D2", CultureInfo.InvariantCulture)).Append("] ");

            for (int i = 0; i < 6; i++)
                line.Append(holes[i].ToString("D2", CultureInfo.InvariantCulture)).Append(' ');

            line.Append("| ");

            for (int i = 7; i < 13; i++)
                line.Append(holes[i].ToString("D2", CultureInfo.InvariantCulture)).Append(' ');

            line.Append('[').Append(holes[13].ToString("D2", CultureInfo.InvariantCulture)).Append(']');
            return line.ToString();
        }
    }
}
