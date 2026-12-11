using G5.Logic;
using G5.Tests.Infrastructure;
using Xunit;

namespace G5.Tests.Logic
{
    public class CardTests
    {
        [Theory]
        [InlineData("Ah", Card.Rank.Ace, Card.Suite.Hearts)]
        [InlineData("Td", Card.Rank.Ten, Card.Suite.Diamonds)]
        [InlineData("2c", Card.Rank.Deuce, Card.Suite.Clubs)]
        [InlineData("Ks", Card.Rank.King, Card.Suite.Spades)]
        [InlineData("9h", Card.Rank.Nine, Card.Suite.Hearts)]
        [InlineData("Jc", Card.Rank.Jack, Card.Suite.Clubs)]
        [InlineData("Qd", Card.Rank.Queen, Card.Suite.Diamonds)]
        public void Parses_ChipzenCardNotation(string text, Card.Rank rank, Card.Suite suite)
        {
            var card = new Card(text);

            Assert.Equal(rank, card.rank);
            Assert.Equal(suite, card.suite);
            Assert.Equal(text, card.ToString());
        }

        [Fact]
        public void Parses_ThreeCharacterTen()
        {
            var card = new Card("10h");

            Assert.Equal(Card.Rank.Ten, card.rank);
            Assert.Equal(Card.Suite.Hearts, card.suite);
        }

        [Theory]
        [InlineData("Ac", 0)]
        [InlineData("As", 3)]
        [InlineData("Kc", 4)]
        [InlineData("2c", 48)]
        [InlineData("2s", 51)]
        public void ToInt_MatchesNativeIndexing(string text, int expected)
        {
            Assert.Equal(expected, new Card(text).ToInt());
        }

        [Fact]
        public void AllCards_RoundTripThroughIntAndString()
        {
            for (int i = 0; i < 52; i++)
            {
                var card = new Card(i);
                Assert.Equal(i, card.ToInt());
                Assert.Equal(i, new Card(card.ToString()).ToInt());
            }
        }

        [Fact]
        public void StringToCards_SplitsConcatenatedCards()
        {
            var cards = Card.StringToCards("AhKd7c");

            Assert.Equal(3, cards.Count);
            Assert.Equal("Ah", cards[0].ToString());
            Assert.Equal("Kd", cards[1].ToString());
            Assert.Equal("7c", cards[2].ToString());
        }

#if DEBUG
        [Fact]
        public void InvalidCard_FailsDebugAssert()
        {
            Assert.Throws<DebugAssertFailedException>(() => new Card("Xx"));
        }
#endif
    }

    public class HoleCardsTests
    {
        [Theory]
        [InlineData("AhKd", "AhKd")]
        [InlineData("KdAh", "AhKd")] // sorted by card index regardless of input order
        [InlineData("2c3c", "3c2c")]
        public void ParsesAndSorts(string text, string expected)
        {
            Assert.Equal(expected, new HoleCards(text).ToString());
        }

        [Fact]
        public void ChipzenHoleCards_ConcatenatedStrings_Parse()
        {
            // ChipzenGame builds hole cards as your_hole_cards[0] + your_hole_cards[1].
            var hc = new HoleCards("As" + "Kh");

            Assert.Equal(Card.Rank.Ace, hc.Card0.rank);
            Assert.Equal(Card.Rank.King, hc.Card1.rank);
        }

        [Fact]
        public void Index_RoundTrips_ForAllSortedPairs()
        {
            for (int i = 0; i < 51; i++)
            {
                for (int j = i + 1; j < 52; j++)
                {
                    int index = i * 52 + j;
                    Assert.Equal(index, new HoleCards(index).ToInt());
                }
            }
        }
    }

    public class BoardTests
    {
        [Fact]
        public void ParsesFlopTurnRiver()
        {
            var board = new Board("Qs7h3dTc2s");

            Assert.Equal(5, board.Count);
            Assert.Equal("Qs7h3d", string.Join("", board.Flop));
            Assert.Equal("Tc", board.Turn.ToString());
            Assert.Equal("2s", board.River.ToString());
            Assert.Equal("Qs7h3dTc2s", board.ToString());
        }

        [Fact]
        public void AddCard_GrowsBoard()
        {
            var board = new Board();
            board.AddCard(new Card("Qs"));
            board.AddCard(new Card("7h"));
            board.AddCard(new Card("3d"));

            Assert.Equal(3, board.Count);
        }
    }
}
