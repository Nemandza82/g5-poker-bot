using System;
using System.Diagnostics;
using System.IO;
using G5.Logic;
using G5.Logic.Estimators;
using Xunit;
using Xunit.Abstractions;

namespace G5.Tests.Native
{
    /// <summary>
    /// Loads the native decision making library and the heads-up opponent model once per test class.
    /// Requires (next to the test assembly, copied by G5.Tests.csproj when present):
    /// DecisionMaking.dll (= src/DecisionMaking/libdec_making.so), PreFlopEquities.txt, full_stats_list_hu.bin.
    /// </summary>
    public sealed class NativeFixture : IDisposable
    {
        public OpponentModeling OpponentModeling { get; }
        public DecisionMakingContext Context { get; }

        public NativeFixture()
        {
            string dir = AppContext.BaseDirectory;

            foreach (var file in new[] { "DecisionMaking.dll", "PreFlopEquities.txt", "full_stats_list_hu.bin" })
            {
                if (!File.Exists(Path.Combine(dir, file)))
                {
                    throw new InvalidOperationException(
                        $"Native test prerequisite '{file}' not found in {dir}. Build the native library first " +
                        "(make -C src/DecisionMaking, or scripts/test.sh) or run with --filter \"Category!=Native\".");
                }
            }

            OpponentModeling = new OpponentModeling(Path.Combine(dir, "full_stats_list_hu.bin"), TableType.HeadsUp,
                new OpponentModeling.Options { recentHandsCount = 1000 });
            Context = new DecisionMakingContext();
        }

        public void Dispose()
        {
            Context.Dispose();
        }
    }

    [Trait("Category", "Native")]
    public class NativeDecisionMakingTests : IClassFixture<NativeFixture>
    {
        private const int BB = 10;
        private readonly NativeFixture _fx;
        private readonly ITestOutputHelper _output;

        public NativeDecisionMakingTests(NativeFixture fx, ITestOutputHelper output)
        {
            _fx = fx;
            _output = output;
        }

        private BotGameState StartHand(string heroCards, bool rakeEnabled = false)
        {
            var bgs = new BotGameState(new[] { "Hero", "Villain" }, new[] { 1000, 1000 }, 0, 0, BB,
                PokerClient.Chipzen, TableType.HeadsUp,
                new ModelingEstimator(_fx.OpponentModeling, PokerClient.Chipzen, _fx.Context),
                loadPreFlopCharts: false, rakeEnabled: rakeEnabled);

            bgs.startNewHand(); // estimates player models
            bgs.dealHoleCards(new HoleCards(heroCards));
            return bgs;
        }

        private static (float cc, float br) EstimateEV(BotGameState bgs, bool rakeEnabled, DecisionMakingContext ctx)
        {
            DecisionMakingDll.Holdem_EstimateEV(out float cc, out float br, bgs.getButtonInd(), bgs.getHeroInd(),
                bgs.getHeroHoleCards(), bgs.getPlayers(), bgs.getBoard(), bgs.getStreet(), bgs.getNumBets(),
                bgs.getNumCallers(), bgs.getBigBlingSize(), rakeEnabled, ctx);
            return (cc, br);
        }

        [Fact]
        public void Preflop_Aces_HaveFinitePositiveEV_AndAreNotFolded()
        {
            using var bgs = StartHand("AhAs");

            var sw = Stopwatch.StartNew();
            var bd = bgs.calculateHeroAction();
            _output.WriteLine($"preflop decision {bd.actionType} cc={bd.checkCallEV:F2} br={bd.betRaiseEV:F2} in {sw.ElapsedMilliseconds} ms");

            Assert.True(float.IsFinite(bd.checkCallEV));
            Assert.True(float.IsFinite(bd.betRaiseEV));
            Assert.True(Math.Max(bd.checkCallEV, bd.betRaiseEV) > 0);
            Assert.NotEqual(ActionType.Fold, bd.actionType);
        }

        [Fact]
        public void RakeOff_GivesHigherEV_ThanRakeOn_ForTheSameState()
        {
            using var bgs = StartHand("AhAs");

            var withRake = EstimateEV(bgs, rakeEnabled: true, _fx.Context);
            var noRake = EstimateEV(bgs, rakeEnabled: false, _fx.Context);
            _output.WriteLine($"rake on: cc={withRake.cc:F3} br={withRake.br:F3}; rake off: cc={noRake.cc:F3} br={noRake.br:F3}");

            Assert.True(noRake.cc > withRake.cc, "check/call EV should be higher without rake");
            Assert.True(noRake.br > withRake.br, "bet/raise EV should be higher without rake");
        }

        [Fact]
        public void HeadsUpFlopDecision_Completes_AndReportsTiming()
        {
            // Heads-up on the flop the search goes all the way to showdown, which is the expensive
            // case for Chipzen's decision budget. This reports the time; the bound is only a sanity check.
            using var bgs = StartHand("AhKd");
            bgs.playerActs(ActionType.Call, 5);   // hero (SB) limps
            bgs.playerActs(ActionType.Check, 0);  // villain checks
            bgs.goToNextStreet(Card.StringToCards("Ks7h3d"));
            bgs.playerActs(ActionType.Check, 0);  // villain (BB) checks, hero to act

            var sw = Stopwatch.StartNew();
            var bd = bgs.calculateHeroAction();
            sw.Stop();
            _output.WriteLine($"HU flop decision {bd.actionType} cc={bd.checkCallEV:F2} br={bd.betRaiseEV:F2} in {sw.ElapsedMilliseconds} ms " +
                $"(cores: {Environment.ProcessorCount})");

            Assert.True(float.IsFinite(bd.checkCallEV));
            Assert.True(float.IsFinite(bd.betRaiseEV));
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(60), "flop decision took over 60 s");
        }
    }
}
