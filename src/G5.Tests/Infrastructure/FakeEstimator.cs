using System;
using System.Collections.Generic;
using G5.Logic;
using G5.Logic.Estimators;

namespace G5.Tests.Infrastructure
{
    /// <summary>
    /// IActionEstimator without any native code or data files. Returns configured EVs and records
    /// every callback so tests can assert what BotGameState told the estimator.
    /// </summary>
    public sealed class FakeEstimator : IActionEstimator
    {
        public float CheckCallEV { get; set; } = 1.0f;
        public float BetRaiseEV { get; set; } = 0.0f;

        /// <summary>Optional per-call override: (gameState) => (checkCallEV, betRaiseEV).</summary>
        public Func<BotGameState, (float cc, float br)>? EvFunc { get; set; }

        /// <summary>Action types passed to newAction, in order, with the actor's name.</summary>
        public List<(ActionType Type, string Player)> Actions { get; } = new List<(ActionType, string)>();

        public int NewHandCount { get; private set; }
        public int FlopShownCount { get; private set; }
        public int EstimateCount { get; private set; }
        public bool Disposed { get; private set; }

        public void newAction(ActionType actionType, BotGameState gameState)
        {
            Actions.Add((actionType, gameState.getPlayerToAct().Name));
        }

        public void flopShown(Board board, HoleCards holeCards)
        {
            FlopShownCount++;
        }

        public void newHand(BotGameState gameState)
        {
            NewHandCount++;
        }

        public void estimateEV(out float checkCallEV, out float betRaiseEV, BotGameState gameState)
        {
            EstimateCount++;

            if (EvFunc != null)
            {
                var (cc, br) = EvFunc(gameState);
                checkCallEV = cc;
                betRaiseEV = br;
                return;
            }

            checkCallEV = CheckCallEV;
            betRaiseEV = BetRaiseEV;
        }

        public void Dispose()
        {
            Disposed = true;
        }

        public static FakeEstimator PreferCall() => new FakeEstimator { CheckCallEV = 5.0f, BetRaiseEV = 1.0f };
        public static FakeEstimator PreferRaise() => new FakeEstimator { CheckCallEV = 1.0f, BetRaiseEV = 5.0f };
        public static FakeEstimator PreferFold() => new FakeEstimator { CheckCallEV = -1.0f, BetRaiseEV = -2.0f };
    }
}
