using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using G5.Chipzen;

namespace G5.Tests.Infrastructure
{
    /// <summary>
    /// Builders for Chipzen wire messages (shapes per thirdparty/chipzen-sdk/docs/protocol/*.md) and a
    /// small driver that dispatches a message sequence to an IChipzenGame the way ChipzenClient does.
    /// </summary>
    public static class Msg
    {
        public static JsonObject MatchStart(int heroSeat, int smallBlind = 5, int bigBlind = 10, int startingStack = 1000) =>
            new JsonObject
            {
                ["type"] = "match_start",
                ["match_id"] = "m_test",
                ["seats"] = new JsonArray(
                    new JsonObject { ["seat"] = 0, ["participant_id"] = "p0", ["display_name"] = "Seat0", ["is_self"] = heroSeat == 0 },
                    new JsonObject { ["seat"] = 1, ["participant_id"] = "p1", ["display_name"] = "Seat1", ["is_self"] = heroSeat == 1 }),
                ["game_config"] = new JsonObject
                {
                    ["variant"] = "nlhe",
                    ["starting_stack"] = startingStack,
                    ["small_blind"] = smallBlind,
                    ["big_blind"] = bigBlind,
                    ["ante"] = 0,
                },
                ["turn_timeout_ms"] = 5000,
            };

        /// <summary>round_start; stacks are "before blinds are posted" per the protocol.</summary>
        public static JsonObject RoundStart(int handNumber, int dealerSeat, string card0, string card1, int stack0, int stack1) =>
            new JsonObject
            {
                ["type"] = "round_start",
                ["match_id"] = "m_test",
                ["round_id"] = "r_" + handNumber,
                ["round_number"] = handNumber,
                ["state"] = new JsonObject
                {
                    ["hand_number"] = handNumber,
                    ["dealer_seat"] = dealerSeat,
                    ["your_hole_cards"] = new JsonArray(card0, card1),
                    ["stacks"] = new JsonArray(stack0, stack1),
                    ["deck_commitment"] = "",
                },
            };

        public static JsonObject TurnRequest(int seat, string[] validActions, int toCall = 0, int minRaise = 20, int maxRaise = 1000,
            string requestId = "req_1") =>
            new JsonObject
            {
                ["type"] = "turn_request",
                ["match_id"] = "m_test",
                ["seat"] = seat,
                ["request_id"] = requestId,
                ["timeout_ms"] = 5000,
                ["valid_actions"] = new JsonArray(validActions.Select(a => (JsonNode)a).ToArray()),
                ["state"] = new JsonObject
                {
                    ["to_call"] = toCall,
                    ["min_raise"] = minRaise,
                    ["max_raise"] = maxRaise,
                },
            };

        public static JsonObject TurnResult(int seat, string action, int amount) =>
            new JsonObject
            {
                ["type"] = "turn_result",
                ["match_id"] = "m_test",
                ["seat"] = seat,
                ["details"] = new JsonObject { ["seat"] = seat, ["action"] = action, ["amount"] = amount },
            };

        public static JsonObject PhaseChange(string phase, params string[] board) =>
            new JsonObject
            {
                ["type"] = "phase_change",
                ["match_id"] = "m_test",
                ["state"] = new JsonObject
                {
                    ["phase"] = phase,
                    ["board"] = new JsonArray(board.Select(c => (JsonNode)c).ToArray()),
                },
            };

        public static JsonObject RoundResult(params (int seat, int amount)[] payouts) =>
            new JsonObject
            {
                ["type"] = "round_result",
                ["match_id"] = "m_test",
                ["result"] = new JsonObject
                {
                    ["payouts"] = new JsonArray(payouts
                        .Select(p => (JsonNode)new JsonObject { ["seat"] = p.seat, ["amount"] = p.amount })
                        .ToArray()),
                },
            };

        public static JsonObject ActionRejected(string[]? validActions, string requestId = "req_1")
        {
            var msg = new JsonObject
            {
                ["type"] = "action_rejected",
                ["match_id"] = "m_test",
                ["request_id"] = requestId,
                ["message"] = "test rejection",
            };
            if (validActions != null)
                msg["valid_actions"] = new JsonArray(validActions.Select(a => (JsonNode)a).ToArray());
            return msg;
        }

        public static readonly string[] FoldCallRaiseAllIn = { "fold", "call", "raise", "all_in" };
        public static readonly string[] CheckRaiseAllIn = { "check", "raise", "all_in" };
        public static readonly string[] FoldCallAllIn = { "fold", "call", "all_in" };
    }

    public static class ChipzenDriver
    {
        /// <summary>
        /// Dispatches messages to the game exactly like ChipzenClient.RunAsync does and returns the
        /// actions the game produced for turn_request / action_rejected messages, in order.
        /// </summary>
        public static List<ChipzenAction> Play(IChipzenGame game, IEnumerable<JsonObject> messages)
        {
            var actions = new List<ChipzenAction>();

            foreach (var msg in messages)
            {
                switch ((string?)msg["type"])
                {
                    case "match_start": game.OnMatchStart(msg); break;
                    case "round_start": game.OnRoundStart(msg); break;
                    case "turn_request": actions.Add(game.OnTurnRequest(msg)); break;
                    case "turn_result": game.OnTurnResult(msg); break;
                    case "phase_change": game.OnPhaseChange(msg); break;
                    case "round_result": game.OnRoundResult(msg); break;
                    case "action_rejected": actions.Add(game.OnActionRejected(msg)); break;
                    case "match_end": game.OnMatchEnd(msg); break;
                    default: break; // ping, unknown: ignored by the game layer
                }
            }

            return actions;
        }

        /// <summary>Sends a single turn_request / action_rejected and returns the game's answer.</summary>
        public static ChipzenAction Ask(IChipzenGame game, JsonObject message) =>
            Play(game, new[] { message }).Single();

        /// <summary>Loads a fixture: a JSON array of wire messages, from Fixtures/chipzen/{name}.</summary>
        public static List<JsonObject> LoadFixture(string name)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "chipzen", name);
            var array = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
            return array.Select(n => n!.AsObject()).ToList();
        }
    }
}
