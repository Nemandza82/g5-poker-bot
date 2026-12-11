using System;
using System.IO;
using System.Linq;
using G5.Chipzen;
using G5.Logic;
using G5.Tests.Infrastructure;
using Xunit;

namespace G5.Tests.Chipzen
{
    /// <summary>
    /// ChipzenGame (Layer 2 adapter) driven by Chipzen wire messages, with a fake estimator.
    /// Message shapes follow thirdparty/chipzen-sdk/docs/protocol/POKER-GAME-STATE-PROTOCOL.md.
    /// </summary>
    public class ChipzenGameTests
    {
        private sealed class Harness
        {
            public FakeEstimator Estimator { get; }
            public ChipzenGame Game { get; }
            public int FactoryCalls { get; private set; }
            public int HandsFinished { get; private set; }

            public Harness(FakeEstimator estimator)
            {
                Estimator = estimator;
                Game = new ChipzenGame(() => { FactoryCalls++; return Estimator; }, _ => HandsFinished++);
            }

            public BotGameState State => Game.GameState ?? throw new InvalidOperationException("no game state yet");
            public Player Seat(int i) => State.getPlayers()[i];
        }

        private static Harness StartHand(FakeEstimator estimator, int heroSeat, int dealerSeat,
            int stack0 = 1000, int stack1 = 1000, string c0 = "As", string c1 = "Kh")
        {
            var h = new Harness(estimator);
            ChipzenDriver.Play(h.Game, new[]
            {
                Msg.MatchStart(heroSeat),
                Msg.RoundStart(1, dealerSeat, c0, c1, stack0, stack1),
            });
            return h;
        }

        // ------------------------------------------------------------------ baseline: protocol doc §4

        [Fact]
        public void DocExampleHand_ProducesTheDocumentedActions_AndFinalStacks()
        {
            var h = new Harness(FakeEstimator.PreferRaise());

            var actions = ChipzenDriver.Play(h.Game, ChipzenDriver.LoadFixture("doc_example_seat0.json"));

            // G5's own sizing reproduces the worked example exactly:
            // preflop pot + 2 * to_call = 25 more (raise to 30), flop 2/3 pot = 40.
            Assert.Equal(2, actions.Count);
            Assert.Equal("raise", actions[0].Action);
            Assert.Equal(30, actions[0].Amount);
            Assert.Equal("raise", actions[1].Action);
            Assert.Equal(40, actions[1].Amount);

            // round_result.result.stacks in the doc: [1030, 970]
            Assert.Equal(1030, h.Seat(0).Stack);
            Assert.Equal(970, h.Seat(1).Stack);

            Assert.Equal(
                new[] { (ActionType.Raise, "Hero"), (ActionType.Call, "Villain"), (ActionType.Check, "Villain"), (ActionType.Bet, "Hero") },
                h.Estimator.Actions.ToArray());

            Assert.Equal(1, h.HandsFinished);
            Assert.Equal(1, h.FactoryCalls);
            Assert.Equal(2, h.Estimator.EstimateCount);
        }

        [Fact]
        public void SecondHand_UsesServerStacksAndDealer_AndKeepsTheSameEstimator()
        {
            var h = new Harness(FakeEstimator.PreferCall());
            ChipzenDriver.Play(h.Game, ChipzenDriver.LoadFixture("doc_example_seat0.json"));

            ChipzenDriver.Play(h.Game, new[] { Msg.RoundStart(2, dealerSeat: 1, "7c", "7d", 1030, 970) });

            // Seat 1 is now dealer = small blind and acts first; stacks come from round_start (pre-blinds).
            Assert.Equal(1, h.State.getPlayerToActInd());
            Assert.Equal(1030 - 10, h.Seat(0).Stack);
            Assert.Equal(970 - 5, h.Seat(1).Stack);
            Assert.Equal(1, h.FactoryCalls);
            Assert.Equal(2, h.Estimator.NewHandCount);
        }

        // ------------------------------------------------------------------ seats & positions

        [Fact]
        public void HeroInSeat1_AsDealer_ActsFirstPreflop()
        {
            var h = StartHand(FakeEstimator.PreferRaise(), heroSeat: 1, dealerSeat: 1);

            Assert.Equal(1, h.State.getHeroInd());
            Assert.Equal(1, h.State.getPlayerToActInd());

            var action = ChipzenDriver.Ask(h.Game, Msg.TurnRequest(1, Msg.FoldCallRaiseAllIn, toCall: 5, minRaise: 20, maxRaise: 995));

            Assert.Equal("raise", action.Action);
            Assert.Equal(30, action.Amount);
        }

        // ------------------------------------------------------------------ decision -> wire action

        [Fact]
        public void CheckCallDecision_WithNothingToCall_SendsCheck()
        {
            var h = StartHand(FakeEstimator.PreferCall(), heroSeat: 1, dealerSeat: 0);
            ChipzenDriver.Play(h.Game, new[] { Msg.TurnResult(0, "call", 5) }); // villain limps

            var action = ChipzenDriver.Ask(h.Game, Msg.TurnRequest(1, Msg.CheckRaiseAllIn, toCall: 0, minRaise: 20, maxRaise: 990));

            Assert.Equal("check", action.Action);
            Assert.Null(action.Amount);
        }

        [Fact]
        public void CheckCallDecision_FacingBet_SendsCall()
        {
            var h = StartHand(FakeEstimator.PreferCall(), heroSeat: 0, dealerSeat: 0);

            var action = ChipzenDriver.Ask(h.Game, Msg.TurnRequest(0, Msg.FoldCallRaiseAllIn, toCall: 5));

            Assert.Equal("call", action.Action);
            Assert.Null(action.Amount);
        }

        [Fact]
        public void FoldDecision_FacingBet_SendsFold()
        {
            var h = StartHand(FakeEstimator.PreferFold(), heroSeat: 0, dealerSeat: 0);

            Assert.Equal("fold", ChipzenDriver.Ask(h.Game, Msg.TurnRequest(0, Msg.FoldCallRaiseAllIn, toCall: 5)).Action);
        }

        [Fact]
        public void FoldDecision_WhenCheckIsFree_SendsCheck()
        {
            var h = StartHand(FakeEstimator.PreferFold(), heroSeat: 1, dealerSeat: 0);
            ChipzenDriver.Play(h.Game, new[] { Msg.TurnResult(0, "call", 5) });

            Assert.Equal("check", ChipzenDriver.Ask(h.Game, Msg.TurnRequest(1, Msg.CheckRaiseAllIn)).Action);
        }

        [Fact]
        public void Raise_BelowMinRaise_IsClampedUp()
        {
            var h = StartHand(FakeEstimator.PreferRaise(), heroSeat: 0, dealerSeat: 0);

            // G5 wants to raise to 30; the server says the minimum total is 50.
            var action = ChipzenDriver.Ask(h.Game, Msg.TurnRequest(0, Msg.FoldCallRaiseAllIn, toCall: 5, minRaise: 50, maxRaise: 995));

            Assert.Equal("raise", action.Action);
            Assert.Equal(50, action.Amount);
        }

        [Fact]
        public void Raise_AtOrAboveMaxRaise_BecomesAllIn()
        {
            var h = StartHand(FakeEstimator.PreferRaise(), heroSeat: 0, dealerSeat: 0);

            var action = ChipzenDriver.Ask(h.Game, Msg.TurnRequest(0, Msg.FoldCallRaiseAllIn, toCall: 5, minRaise: 20, maxRaise: 25));

            Assert.Equal("all_in", action.Action);
            Assert.Null(action.Amount);
        }

        [Fact]
        public void Raise_WhenRaiseIsNotValid_FallsBackToALegalAction()
        {
            // Current behavior: call if possible. (Arguably all_in would be better when the stack is
            // below min_raise -- see report; this test pins that the answer is at least legal.)
            var h = StartHand(FakeEstimator.PreferRaise(), heroSeat: 0, dealerSeat: 0);

            var action = ChipzenDriver.Ask(h.Game, Msg.TurnRequest(0, Msg.FoldCallAllIn, toCall: 5, minRaise: 0, maxRaise: 0));

            Assert.Contains(action.Action, Msg.FoldCallAllIn);
            Assert.Equal("call", action.Action);
        }

        [Fact]
        public void TurnRequest_WhenInternalStateSaysNotOurTurn_SendsSafeFallback()
        {
            // Dealer (seat 0) is to act, but the server asks hero (seat 1): state disagreement.
            var h = StartHand(FakeEstimator.PreferRaise(), heroSeat: 1, dealerSeat: 0);

            Assert.Equal("check", ChipzenDriver.Ask(h.Game, Msg.TurnRequest(1, Msg.CheckRaiseAllIn)).Action);
            Assert.Equal("fold", ChipzenDriver.Ask(h.Game, Msg.TurnRequest(1, Msg.FoldCallRaiseAllIn, toCall: 5)).Action);
        }

        [Fact]
        public void ActionRejected_RetriesWithASafeLegalAction()
        {
            var h = StartHand(FakeEstimator.PreferRaise(), heroSeat: 0, dealerSeat: 0);

            Assert.Equal("fold", ChipzenDriver.Ask(h.Game, Msg.ActionRejected(new[] { "fold", "call" })).Action);
            Assert.Equal("check", ChipzenDriver.Ask(h.Game, Msg.ActionRejected(new[] { "check", "raise" })).Action);
            Assert.Equal("check", ChipzenDriver.Ask(h.Game, Msg.ActionRejected(null)).Action); // older server: no valid_actions
        }

        // ------------------------------------------------------------------ opponent actions

        [Fact]
        public void TurnResult_ForSeatThatIsNotToAct_Throws()
        {
            var h = StartHand(new FakeEstimator(), heroSeat: 0, dealerSeat: 0);

            Assert.Throws<InvalidOperationException>(() => ChipzenDriver.Play(h.Game, new[] { Msg.TurnResult(1, "call", 5) }));
        }

        [Fact]
        public void OpponentRaise_AmountIsStreetTotal()
        {
            var h = StartHand(new FakeEstimator(), heroSeat: 1, dealerSeat: 0);

            ChipzenDriver.Play(h.Game, new[] { Msg.TurnResult(0, "raise", 30) }); // SB had 5 in: raise to 30

            Assert.Equal(30, h.Seat(0).MoneyInPot);
            Assert.Equal(970, h.Seat(0).Stack);
            Assert.Equal(1, h.State.getNumBets());
            Assert.Equal(20, h.State.getAmountToCall());
        }

        [Fact]
        public void OpponentAllIn_ForMoreThanToCall_IsRecordedAsRaise()
        {
            var h = StartHand(new FakeEstimator(), heroSeat: 0, dealerSeat: 0);

            ChipzenDriver.Play(h.Game, new[]
            {
                Msg.TurnResult(0, "raise", 30),
                Msg.TurnResult(1, "all_in", 1000), // street total: whole 1000 stack
            });

            Assert.Equal(0, h.Seat(1).Stack);
            Assert.Equal(1000, h.Seat(1).MoneyInPot);
            Assert.Equal(Status.AllIn, h.Seat(1).StatusInHand);
            Assert.Equal(2, h.State.getNumBets());
            Assert.Equal((ActionType.Raise, "Villain"), h.Estimator.Actions.Last());
            Assert.Equal(0, h.State.getPlayerToActInd());
        }

        [Theory]
        [InlineData(50)] // amount reported as street total (10 blind + 40 behind)
        [InlineData(40)] // amount reported as chips added
        public void OpponentAllIn_ForLessThanToCall_IsRecordedAsCall_WhicheverWayAmountIsReported(int reportedAmount)
        {
            var h = StartHand(new FakeEstimator(), heroSeat: 0, dealerSeat: 0, stack1: 50);

            ChipzenDriver.Play(h.Game, new[]
            {
                Msg.TurnResult(0, "raise", 100),
                Msg.TurnResult(1, "all_in", reportedAmount),
            });

            Assert.Equal(0, h.Seat(1).Stack);
            Assert.Equal(50, h.Seat(1).MoneyInPot);
            Assert.Equal(Status.AllIn, h.Seat(1).StatusInHand);
            Assert.Equal(1, h.State.getNumBets());
            Assert.Equal(1, h.State.getNumCallers());
            Assert.Equal((ActionType.Call, "Villain"), h.Estimator.Actions.Last());
            Assert.Equal(-1, h.State.getPlayerToActInd());
        }

        [Fact]
        public void OpponentAllIn_WithUnexpectedAmount_UsesStack_AndWarns()
        {
            var h = StartHand(new FakeEstimator(), heroSeat: 0, dealerSeat: 0, stack1: 50);
            ChipzenDriver.Play(h.Game, new[] { Msg.TurnResult(0, "raise", 100) });

            var originalOut = Console.Out;
            var captured = new StringWriter();
            Console.SetOut(TextWriter.Synchronized(captured));
            try
            {
                ChipzenDriver.Play(h.Game, new[] { Msg.TurnResult(1, "all_in", 7) });
            }
            finally
            {
                Console.SetOut(originalOut);
            }

            Assert.Contains("WARNING: all_in amount 7", captured.ToString());
            Assert.Equal(50, h.Seat(1).MoneyInPot);
            Assert.Equal(0, h.Seat(1).Stack);
        }

        // ------------------------------------------------------------------ blinds

        [Fact]
        public void ShortStackBigBlind_StreetContributionUsesWhatWasActuallyPosted()
        {
            // Villain (BB) has only 4 chips: posts 4 (not 10) and is all-in from the start.
            var h = StartHand(new FakeEstimator(), heroSeat: 0, dealerSeat: 0, stack1: 4);

            Assert.Equal(4, h.Seat(1).MoneyInPot);
            Assert.Equal(Status.AllIn, h.Seat(1).StatusInHand);
        }

        [Fact]
        public void ShortStackSmallBlind_PostsWhatIsLeft()
        {
            var h = StartHand(new FakeEstimator(), heroSeat: 0, dealerSeat: 0, stack0: 3);

            Assert.Equal(3, h.Seat(0).MoneyInPot);
            Assert.Equal(0, h.Seat(0).Stack);
            Assert.Equal(Status.AllIn, h.Seat(0).StatusInHand);
        }

        // ------------------------------------------------------------------ full hands / payouts

        [Fact]
        public void CheckedDownHand_SplitPot_ReturnsStacksToStart()
        {
            var h = StartHand(new FakeEstimator(), heroSeat: 0, dealerSeat: 0);

            ChipzenDriver.Play(h.Game, new[]
            {
                Msg.TurnResult(0, "call", 5),
                Msg.TurnResult(1, "check", 0),
                Msg.PhaseChange("flop", "Qs", "7h", "3d"),
                Msg.TurnResult(1, "check", 0),
                Msg.TurnResult(0, "check", 0),
                Msg.PhaseChange("turn", "Qs", "7h", "3d", "Tc"),
                Msg.TurnResult(1, "check", 0),
                Msg.TurnResult(0, "check", 0),
                Msg.PhaseChange("river", "Qs", "7h", "3d", "Tc", "2s"),
                Msg.TurnResult(1, "check", 0),
                Msg.TurnResult(0, "check", 0),
                Msg.RoundResult((0, 10), (1, 10)),
            });

            Assert.Equal(Street.River, h.State.getStreet());
            Assert.Equal(5, h.State.getBoard().Count);
            Assert.Equal(1000, h.Seat(0).Stack);
            Assert.Equal(1000, h.Seat(1).Stack);
            Assert.Equal(1, h.HandsFinished);
            Assert.Equal(1, h.Estimator.FlopShownCount);
        }

        [Fact]
        public void PhaseChange_WithNoNewCards_IsIgnored()
        {
            var h = StartHand(new FakeEstimator(), heroSeat: 0, dealerSeat: 0);
            ChipzenDriver.Play(h.Game, new[]
            {
                Msg.TurnResult(0, "call", 5),
                Msg.TurnResult(1, "check", 0),
                Msg.PhaseChange("flop", "Qs", "7h", "3d"),
                Msg.PhaseChange("flop", "Qs", "7h", "3d"),
            });

            Assert.Equal(Street.Flop, h.State.getStreet());
            Assert.Equal(3, h.State.getBoard().Count);
        }

        [Fact]
        public void Dispose_DisposesTheEstimator()
        {
            var h = StartHand(new FakeEstimator(), heroSeat: 0, dealerSeat: 0);

            h.Game.Dispose();

            Assert.True(h.Estimator.Disposed);
        }
    }
}
