using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using G5.Logic;
using G5.Tests.Infrastructure;
using Xunit;

namespace G5.Tests.Logic
{
    /// <summary>
    /// Heads-up game-state bookkeeping and the hero decision mapping, with a fake estimator
    /// (no native library, no data files).
    /// </summary>
    public class BotGameStateTests
    {
        private const int BB = 10;

        private static BotGameState NewHeadsUp(FakeEstimator estimator, int stack0 = 1000, int stack1 = 1000,
            int heroInd = 0, int buttonInd = 0, bool rakeEnabled = true)
        {
            return new BotGameState(new[] { "P0", "P1" }, new[] { stack0, stack1 }, heroInd, buttonInd, BB,
                PokerClient.Chipzen, TableType.HeadsUp, estimator,
                loadPreFlopCharts: false, rakeEnabled: rakeEnabled);
        }

        private static BotGameState StartHand(FakeEstimator estimator, int stack0 = 1000, int stack1 = 1000,
            int heroInd = 0, int buttonInd = 0, bool rakeEnabled = true, string heroCards = "AsKh")
        {
            var bgs = NewHeadsUp(estimator, stack0, stack1, heroInd, buttonInd, rakeEnabled);
            bgs.startNewHand();
            bgs.dealHoleCards(new HoleCards(heroCards));
            return bgs;
        }

        private static Player P(BotGameState bgs, int i) => bgs.getPlayers()[i];

        private static List<Card> Cards(string s) => Card.StringToCards(s);

        // ---------------------------------------------------------------- blinds & positions

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void HeadsUp_ButtonPostsSmallBlind_AndActsFirstPreflop(int button)
        {
            var est = new FakeEstimator();
            var bgs = StartHand(est, buttonInd: button, heroInd: button);
            int bigBlind = 1 - button;

            Assert.Equal(button, bgs.smallBlindInd());
            Assert.Equal(bigBlind, bgs.bigBlindInd());
            Assert.Equal(BB / 2, P(bgs, button).MoneyInPot);
            Assert.Equal(BB, P(bgs, bigBlind).MoneyInPot);
            Assert.Equal(1000 - BB / 2, P(bgs, button).Stack);
            Assert.Equal(1000 - BB, P(bgs, bigBlind).Stack);
            Assert.Equal(button, bgs.getPlayerToActInd());
            Assert.Equal(Street.PreFlop, bgs.getStreet());
            Assert.Equal(0, bgs.getNumBets());
            Assert.Equal(1, est.NewHandCount);
        }

        [Fact]
        public void ShortStack_SmallBlind_PostsWhatIsLeft_AndDoesNotGetTheTurn()
        {
            var bgs = StartHand(new FakeEstimator(), stack0: 3);

            Assert.Equal(3, P(bgs, 0).MoneyInPot);
            Assert.Equal(0, P(bgs, 0).Stack);
            Assert.Equal(Status.AllIn, P(bgs, 0).StatusInHand);
            Assert.NotEqual(0, bgs.getPlayerToActInd());
        }

        [Fact]
        public void ShortStack_BigBlind_PostsWhatIsLeft()
        {
            var bgs = StartHand(new FakeEstimator(), stack1: 4);

            Assert.Equal(4, P(bgs, 1).MoneyInPot);
            Assert.Equal(0, P(bgs, 1).Stack);
            Assert.Equal(Status.AllIn, P(bgs, 1).StatusInHand);
            Assert.Equal(995, P(bgs, 0).Stack);
        }

        // ---------------------------------------------------------------- playerActs

        [Fact]
        public void Raise_IncrementsNumBets_AndGivesTurnToOpponent()
        {
            var est = new FakeEstimator();
            var bgs = StartHand(est);

            var result = bgs.playerActs(ActionType.Raise, 25);

            Assert.Equal(ActionType.Raise, result);
            Assert.Equal(30, P(bgs, 0).MoneyInPot);
            Assert.Equal(1, bgs.getNumBets());
            Assert.Equal(0, bgs.getNumCallers());
            Assert.Equal(1, bgs.getPlayerToActInd());
            Assert.Equal(20, bgs.getAmountToCall());
            Assert.Equal((ActionType.Raise, "P0"), est.Actions.Last());
        }

        [Fact]
        public void Call_AfterRaise_IncrementsNumCallers_AndClosesTheStreet()
        {
            var est = new FakeEstimator();
            var bgs = StartHand(est);
            bgs.playerActs(ActionType.Raise, 25);

            var result = bgs.playerActs(ActionType.Call, 20);

            Assert.Equal(ActionType.Call, result);
            Assert.Equal(30, P(bgs, 1).MoneyInPot);
            Assert.Equal(1, bgs.getNumCallers());
            Assert.Equal(-1, bgs.getPlayerToActInd());
            Assert.Equal((ActionType.Call, "P1"), est.Actions.Last());
        }

        [Fact]
        public void Limp_ThenCheck_ClosesThePreflop()
        {
            var est = new FakeEstimator();
            var bgs = StartHand(est);

            Assert.Equal(ActionType.Call, bgs.playerActs(ActionType.Call, 5));
            Assert.Equal(1, bgs.getPlayerToActInd());
            Assert.Equal(0, bgs.getAmountToCall());
            Assert.Equal(ActionType.Check, bgs.playerActs(ActionType.Check, 0));
            Assert.Equal(-1, bgs.getPlayerToActInd());
            Assert.Equal(new[] { ActionType.Call, ActionType.Check }, est.Actions.Select(a => a.Type));
        }

        [Fact]
        public void AllIn_ForMoreThanAmountToCall_IsARaise()
        {
            var est = new FakeEstimator();
            var bgs = StartHand(est);

            var result = bgs.playerActs(ActionType.AllIn, 995);

            Assert.Equal(ActionType.AllIn, result);
            Assert.Equal(1, bgs.getNumBets());
            Assert.Equal(Status.AllIn, P(bgs, 0).StatusInHand);
            Assert.Equal(1000, P(bgs, 0).MoneyInPot);
            Assert.Equal(1, bgs.getPlayerToActInd());
            Assert.Equal((ActionType.Raise, "P0"), est.Actions.Last());
        }

        [Fact]
        public void AllIn_ForLessThanAmountToCall_IsACall()
        {
            var est = new FakeEstimator();
            var bgs = StartHand(est, stack1: 50);
            bgs.playerActs(ActionType.Raise, 95); // P0 to 100

            var result = bgs.playerActs(ActionType.AllIn, 40); // P1 has 40 behind, 90 to call

            Assert.Equal(ActionType.AllIn, result);
            Assert.Equal(1, bgs.getNumBets());
            Assert.Equal(1, bgs.getNumCallers());
            Assert.Equal(Status.AllIn, P(bgs, 1).StatusInHand);
            Assert.Equal(50, P(bgs, 1).MoneyInPot);
            Assert.Equal(0, P(bgs, 1).Stack);
            Assert.Equal(-1, bgs.getPlayerToActInd());
            Assert.Equal((ActionType.Call, "P1"), est.Actions.Last());
        }

        [Fact]
        public void AllIn_ForExactlyAmountToCall_IsACall()
        {
            var est = new FakeEstimator();
            var bgs = StartHand(est, stack1: 100);
            bgs.playerActs(ActionType.Raise, 95); // P0 to 100, P1 must add 90 = whole stack

            bgs.playerActs(ActionType.AllIn, 90);

            Assert.Equal(1, bgs.getNumBets());
            Assert.Equal(100, P(bgs, 1).MoneyInPot);
            Assert.Equal((ActionType.Call, "P1"), est.Actions.Last());
        }

        // ---------------------------------------------------------------- streets

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void NextStreet_ResetsBetting_AndNonDealerActsFirst(int button)
        {
            var est = new FakeEstimator();
            var bgs = StartHand(est, buttonInd: button, heroInd: button);
            bgs.playerActs(ActionType.Call, 5);
            bgs.playerActs(ActionType.Check, 0);

            bgs.goToNextStreet(Cards("Qs7h3d"));

            Assert.Equal(Street.Flop, bgs.getStreet());
            Assert.Equal(3, bgs.getBoard().Count);
            Assert.Equal(0, bgs.getNumBets());
            Assert.Equal(0, bgs.getNumCallers());
            Assert.Equal(1 - button, bgs.getPlayerToActInd());
            Assert.All(bgs.getPlayers(), p => Assert.Equal(Status.ToAct, p.StatusInHand));
            Assert.Equal(1, est.FlopShownCount);

            bgs.playerActs(ActionType.Check, 0);
            bgs.playerActs(ActionType.Check, 0);
            bgs.goToNextStreet(new Card("Tc"));

            Assert.Equal(Street.Turn, bgs.getStreet());
            Assert.Equal(4, bgs.getBoard().Count);
            Assert.Equal(1 - button, bgs.getPlayerToActInd());
            Assert.Equal(1, est.FlopShownCount);
        }

        [Fact]
        public void NextStreet_AfterAllInAndCall_NobodyActs()
        {
            var bgs = StartHand(new FakeEstimator(), stack1: 2000);
            bgs.playerActs(ActionType.AllIn, 995); // P0 all in for 1000
            bgs.playerActs(ActionType.Call, 990);  // P1 covers

            bgs.goToNextStreet(Cards("Qs7h3d"));

            Assert.Equal(-1, bgs.getPlayerToActInd());
            Assert.Equal(Status.AllIn, P(bgs, 1).StatusInHand);
        }

        // ---------------------------------------------------------------- hero decision

        [Fact]
        public void Decision_NotHerosTurn_IsNoAction()
        {
            var bgs = StartHand(FakeEstimator.PreferRaise(), heroInd: 1, buttonInd: 0);

            var bd = bgs.calculateHeroAction();

            Assert.Equal(ActionType.NoAction, bd.actionType);
        }

        [Fact]
        public void Decision_PreferRaise_Preflop_RaisesPotPlusTwiceToCall()
        {
            var est = FakeEstimator.PreferRaise();
            var bgs = StartHand(est);

            var bd = bgs.calculateHeroAction();

            Assert.Equal(ActionType.Raise, bd.actionType);
            Assert.Equal(15 + 2 * 5, bd.byAmount);
            Assert.Equal(1, est.EstimateCount);
        }

        [Fact]
        public void Decision_PreferRaise_Postflop_BetsTwoThirdsPot()
        {
            var bgs = StartHand(FakeEstimator.PreferRaise(), heroInd: 1, buttonInd: 0);
            bgs.playerActs(ActionType.Raise, 25); // villain to 30
            bgs.playerActs(ActionType.Call, 20);  // hero calls, pot 60
            bgs.goToNextStreet(Cards("Qs7h3d"));  // hero (BB) acts first

            var bd = bgs.calculateHeroAction();

            Assert.Equal(ActionType.Raise, bd.actionType);
            Assert.Equal(40, bd.byAmount);
        }

        [Fact]
        public void Decision_PreferCall_FacingBet_Calls()
        {
            var bd = StartHand(FakeEstimator.PreferCall()).calculateHeroAction();

            Assert.Equal(ActionType.Call, bd.actionType);
            Assert.Equal(5, bd.byAmount);
        }

        [Fact]
        public void Decision_PreferCall_NothingToCall_Checks()
        {
            var bgs = StartHand(FakeEstimator.PreferCall(), heroInd: 1, buttonInd: 0);
            bgs.playerActs(ActionType.Call, 5); // villain limps

            var bd = bgs.calculateHeroAction();

            Assert.Equal(ActionType.Check, bd.actionType);
            Assert.Equal(0, bd.byAmount);
        }

        [Fact]
        public void Decision_NegativeEVs_FacingBet_Folds()
        {
            var bd = StartHand(FakeEstimator.PreferFold()).calculateHeroAction();

            Assert.Equal(ActionType.Fold, bd.actionType);
        }

        [Fact]
        public void Decision_NegativeEVs_NothingToCall_Checks()
        {
            var bgs = StartHand(FakeEstimator.PreferFold(), heroInd: 1, buttonInd: 0);
            bgs.playerActs(ActionType.Call, 5);

            Assert.Equal(ActionType.Check, bgs.calculateHeroAction().actionType);
        }

        [Fact]
        public void ShoveRule_LargeCall_IsNotTurnedIntoAllIn()
        {
            // Hero (BB) has 90 behind and faces 70 to call: 70 >= 2/3 of the stack. The old rule
            // shoved here even though check/call EV was the better one.
            var bgs = StartHand(FakeEstimator.PreferCall(), stack1: 100, heroInd: 1, buttonInd: 0);
            bgs.playerActs(ActionType.Raise, 75); // villain to 80

            var bd = bgs.calculateHeroAction();

            Assert.Equal(ActionType.Call, bd.actionType);
            Assert.Equal(70, bd.byAmount);
        }

        [Fact]
        public void ShoveRule_RaiseCloseToStack_BecomesAllIn()
        {
            var bgs = StartHand(FakeEstimator.PreferRaise(), stack1: 100, heroInd: 1, buttonInd: 0);
            bgs.playerActs(ActionType.Raise, 75);

            var bd = bgs.calculateHeroAction();

            Assert.Equal(ActionType.AllIn, bd.actionType);
            Assert.Equal(90, bd.byAmount);
        }

        [Fact]
        public void CallNeedingWholeStack_IsAllInCall()
        {
            var bgs = StartHand(FakeEstimator.PreferCall(), stack1: 100, heroInd: 1, buttonInd: 0);
            bgs.playerActs(ActionType.Raise, 195); // villain to 200, hero has only 90 behind

            var bd = bgs.calculateHeroAction();

            Assert.Equal(ActionType.AllIn, bd.actionType);
            Assert.Equal(90, bd.byAmount);
        }

        // ---------------------------------------------------------------- rake

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RakeFlag_IsExposed(bool rakeEnabled)
        {
            var bgs = NewHeadsUp(new FakeEstimator(), rakeEnabled: rakeEnabled);

            Assert.Equal(rakeEnabled, bgs.isRakeEnabled());
        }

        [Fact]
        public void RakeFlag_DefaultsToEnabled_ForBackwardCompatibility()
        {
            var bgs = new BotGameState(new[] { "P0", "P1" }, new[] { 1000, 1000 }, 0, 0, BB,
                PokerClient.G5, TableType.HeadsUp, new FakeEstimator(), loadPreFlopCharts: false);

            Assert.True(bgs.isRakeEnabled());
        }

        [Theory]
        [InlineData(true, 190f)]  // 200 pot, bb <= 10: rake = min(200 / 10, 10) = 10
        [InlineData(false, 200f)]
        public void PossibleWinnings_DeductRakeOnlyWhenEnabled(bool rakeEnabled, float expected)
        {
            var bgs = StartHand(new FakeEstimator(), rakeEnabled: rakeEnabled);
            bgs.playerActs(ActionType.Raise, 95); // to 100
            bgs.playerActs(ActionType.Call, 90);  // 100 each

            var method = typeof(BotGameState).GetMethod("getPossibleWinnings", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(method);
            var winnings = (float)method!.Invoke(bgs, new object[] { BB })!;

            Assert.Equal(expected, winnings);
        }

        // ---------------------------------------------------------------- end of hand

        [Fact]
        public void FinishHand_PaysWinner_AndRotatesButton()
        {
            var bgs = StartHand(new FakeEstimator());
            bgs.playerActs(ActionType.Raise, 25); // to 30
            bgs.playerActs(ActionType.Fold, 0);

            bgs.finishHand(new List<int> { 40, 0 });

            Assert.Equal(1010, P(bgs, 0).Stack);
            Assert.Equal(990, P(bgs, 1).Stack);
            Assert.Equal(1, bgs.getButtonInd());
        }
    }
}
