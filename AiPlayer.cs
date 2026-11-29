using Cluedo;
using Cluedo.Action;
using Cluedo.Data;
using Cluedo.Logic.Player;

namespace ClueTempoMod;

internal enum AiMode { Win, Tasks }

// Takes some decisions from the game's AI, just before the AI would take them itself.
// Win mode only orders the accusation. Task mode also picks rooms and suggestions and
// plays on for a few turns before it accuses, unless a task needs this match won.
internal static class AiPlayer
{
    private const int SolutionCards = 3;

    private static MatchGoals _goals;
    private static bool _moved;
    private static bool _suggested;
    private static bool _inTurnEnd;
    private static bool _announced;
    private static bool _guessReported;
    private static int _turnsSinceSolved;
    private static int _reportedCards = -1;
    private static string _lastStep;

    // Called every frame while the AI plays. Returns a message for the overlay, or null.
    internal static string Tick(AiMode mode)
    {
        if (!AiTakeover.TryGetAiSeat(out var context, out var player)) return null;

        var goals = Goals(context, player);
        goals.RecordRoom(context, player);

        if (mode == AiMode.Tasks && !_announced)
        {
            _announced = true;
            return $"Tasks here: {goals.Summary()}";
        }

        var state = context.GameLogic.GetPlayerLogic(player.PlayerId)?.GetState();
        if (state == null) return null;

        var turnEnd = state.TryCast<APickTurnEndOptionState>();
        var newTurnEnd = turnEnd != null && !_inTurnEnd;
        _inTurnEnd = turnEnd != null;
        var moving = state.TryCast<AMoveState>() != null;
        if (!moving) _moved = false;
        var suggesting = state.TryCast<APickSuggestionState>();
        if (suggesting == null) _suggested = false;
        Trace(state, player, moving, suggesting != null);

        if (turnEnd != null) return EndTurn(mode, context, player, goals, turnEnd, newTurnEnd);
        // A match that has to be won is left to the game's AI: no detours for other tasks.
        if (mode != AiMode.Tasks || goals.MustWin) return null;

        // No next step queued means the AI has not acted in this one yet.
        var undecided = player.NextState == EPlayerState.Idle;
        if (moving && !_moved && undecided)
        {
            _moved = true;
            return Move(context, player, goals);
        }
        if (suggesting != null && !_suggested && undecided)
        {
            _suggested = true;
            Suggest(context, player, goals, suggesting);
        }
        return null;
    }

    // Writes each change of your seat's step to the log, to follow what the AI does.
    private static void Trace(PlayerState state, PlayerData player, bool moving, bool suggesting)
    {
        var name = moving ? "move" : suggesting ? "suggestion" : state.GetIl2CppType().Name;
        var step = $"{name} (next {player.NextState})";
        if (step == _lastStep) return;
        _lastStep = step;
        Plugin.Logger.LogInfo($"Seat step: {step}");
    }

    private static MatchGoals Goals(GameContext context, PlayerData player)
    {
        if (_goals != null && _goals.GameId == context.GameData.GameId) return _goals;

        _goals = MatchGoals.Load(context, player);
        _turnsSinceSolved = 0;
        _reportedCards = -1;
        _announced = false;
        return _goals;
    }

    private static string Move(GameContext context, PlayerData player, MatchGoals goals)
    {
        var room = goals.PickRoom(context, player, out var target);
        if (room == null)
        {
            Plugin.Logger.LogInfo("No task room in reach, the AI chooses");
            return null;
        }

        context.GameLogic.RegisterAction(context, new ActionMove(player.PlayerId, target), true);
        Plugin.Logger.LogInfo($"Task move to {room.CardId}");
        return $"Task: going to {room.Name}";
    }

    private static void Suggest(GameContext context, PlayerData player, MatchGoals goals,
        APickSuggestionState state)
    {
        if (!goals.WantsCards) return;

        var picked = state._DetermineSuggestion(context)?.TryCast<ActionSuggest>();
        if (picked == null)
        {
            Plugin.Logger.LogInfo("The AI offered no suggestion to adjust");
            return;
        }

        var cards = goals.Adjust(context, player, picked.Suggestion);
        var deck = context.GameData.CardDeck;
        if (!deck.IsValidSuggestionSet(cards))
        {
            Plugin.Logger.LogInfo("Adjusted suggestion is not valid, the AI chooses");
            return;
        }

        context.GameLogic.RegisterAction(context, new ActionSuggest(player.PlayerId, cards), true);
        goals.RecordSuggestion(context, cards);
        var ids = cards.Unpack();
        var names = new string[ids.Count];
        for (var i = 0; i < ids.Count; i++) names[i] = deck.GetCardIdByGameCardId(new GameCardId(ids[i]));
        Plugin.Logger.LogInfo($"Task suggestion: {string.Join(", ", names)}");
    }

    // The game's AI weighs risk and does not always accuse in time. Once all three cards
    // are certain there is no risk left, so the accusation is ordered at the end of the
    // turn, the same way the game orders it itself.
    private static string EndTurn(AiMode mode, GameContext context, PlayerData player, MatchGoals goals,
        APickTurnEndOptionState turnEnd, bool firstFrame)
    {
        var sheet = player.AIClueSheet;
        if (sheet == null) return null;

        // Only cards the game has deduced for certain, never the hidden solution itself.
        var solution = sheet.Envelope.GetHas();
        var known = solution.GetNumCards();
        if (known != _reportedCards)
        {
            _reportedCards = known;
            Plugin.Logger.LogInfo($"AI knows {known} of {SolutionCards} solution cards");
        }
        var solved = known == SolutionCards && context.GameData.CardDeck.IsValidSuggestionSet(solution);

        if (firstFrame) _guessReported = false;
        var mustWin = mode == AiMode.Tasks && goals.MustWin;
        // A wrong accusation loses for certain, so a match that has to be won is never guessed.
        if (mustWin && !solved)
        {
            var guessing = turnEnd.m_DoAccusation;
            turnEnd.m_DoAccusation = false;
            if (!guessing || _guessReported) return null;
            _guessReported = true;
            return "Guess held back, this match has to be won";
        }

        if (mode == AiMode.Tasks && !mustWin && goals.Pending(context))
        {
            if (solved && firstFrame) _turnsSinceSolved++;
            if (!solved || _turnsSinceSolved <= Plugin.ExtraTurns)
            {
                // Play on, and never guess while tasks are open.
                turnEnd.m_DoAccusation = false;
                var left = Plugin.ExtraTurns - _turnsSinceSolved;
                return solved && firstFrame ? $"Case solved, tasks first ({left} more turns)" : null;
            }
        }

        if (!solved || turnEnd.m_DoAccusation) return null;

        sheet.SetAccusationHypothesis(solution);
        turnEnd.m_DeducedSolution = solution;
        turnEnd.m_DoAccusation = true;
        return "Case solved, AI accuses";
    }
}
