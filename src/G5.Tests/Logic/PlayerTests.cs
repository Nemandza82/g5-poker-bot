using G5.Logic;
using G5.Tests.Infrastructure;
using Xunit;

namespace G5.Tests.Logic
{
    public class PlayerTests
    {
        private static Player NewPlayer(int stack = 100) => new Player("P", stack, null);

        [Fact]
        public void Posts_MovesChipsFromStackToPot()
        {
            var p = NewPlayer(100);
            p.Posts(10);

            Assert.Equal(90, p.Stack);
            Assert.Equal(10, p.MoneyInPot);
            Assert.Equal(10, p.BetAmount);
            Assert.Equal(Status.ToAct, p.StatusInHand);
        }

        [Fact]
        public void Posts_MoreThanStack_PostsWhatIsLeftAndIsAllIn()
        {
            var p = NewPlayer(4);
            p.Posts(10);

            Assert.Equal(0, p.Stack);
            Assert.Equal(4, p.MoneyInPot);
            Assert.Equal(Status.AllIn, p.StatusInHand);
        }

        [Fact]
        public void Posts_ExactlyStack_IsAllIn()
        {
            var p = NewPlayer(10);
            p.Posts(10);

            Assert.Equal(0, p.Stack);
            Assert.Equal(Status.AllIn, p.StatusInHand);
        }

        [Fact]
        public void Calls_AddsToPot_AndMarksActed()
        {
            var p = NewPlayer(100);
            p.Calls(20);

            Assert.Equal(80, p.Stack);
            Assert.Equal(20, p.MoneyInPot);
            Assert.Equal(Status.Acted, p.StatusInHand);
            Assert.Equal(ActionType.Call, p.LastAction);
        }

        [Fact]
        public void BetsOrRaisesTo_IsHandCumulativeTarget()
        {
            var p = NewPlayer(100);
            p.Posts(10);
            p.BetsOrRaisesTo(30);

            Assert.Equal(30, p.MoneyInPot);
            Assert.Equal(70, p.Stack);
            Assert.Equal(20, p.BetAmount);
            Assert.Equal(ActionType.Raise, p.LastAction);
        }

        [Fact]
        public void GoesAllIn_PutsWholeStackIn()
        {
            var p = NewPlayer(100);
            p.Posts(10);
            p.GoesAllIn();

            Assert.Equal(0, p.Stack);
            Assert.Equal(100, p.MoneyInPot);
            Assert.Equal(Status.AllIn, p.StatusInHand);
            Assert.Equal(ActionType.AllIn, p.LastAction);
        }

        [Fact]
        public void Folds_MarksFolded()
        {
            var p = NewPlayer();
            p.Folds();

            Assert.Equal(Status.Folded, p.StatusInHand);
            Assert.Equal(ActionType.Fold, p.LastAction);
        }

        [Fact]
        public void NextStreet_RemembersPreviousAction_AndResetsRound()
        {
            var p = NewPlayer();
            p.Calls(10);
            Assert.Equal(1, p.Round());

            p.NextStreet();

            Assert.Equal(ActionType.Call, p.PrevStreetAction);
            Assert.Equal(ActionType.Fold, p.LastAction);
            Assert.Equal(0, p.BetAmount);
            Assert.Equal(0, p.Round());
        }

        [Fact]
        public void WinsHand_AddsToStack()
        {
            var p = NewPlayer(100);
            p.Calls(50);
            p.WinsHand(100);

            Assert.Equal(150, p.Stack);
            Assert.Equal(100, p.MoneyWon);
        }

        [Fact]
        public void ResetHand_ClearsHandState_KeepsStack()
        {
            var p = NewPlayer(100);
            p.Calls(30);
            p.ResetHand();

            Assert.Equal(70, p.Stack);
            Assert.Equal(0, p.MoneyInPot);
            Assert.Equal(0, p.MoneyWon);
            Assert.Equal(Status.ToAct, p.StatusInHand);
        }

#if DEBUG
        [Fact]
        public void ActingOutOfTurn_FailsDebugAssert()
        {
            // Also proves the test infrastructure turns Debug.Assert into an exception
            // instead of killing the test host.
            var p = NewPlayer();
            p.Folds();

            Assert.Throws<DebugAssertFailedException>(() => p.Checks());
        }
#endif
    }
}
