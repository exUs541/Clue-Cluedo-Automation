using System;
using System.Collections.Generic;
using Cluedo;
using Cluedo.Data;
using Cluedo.DataStore;
using Cluedo.Utils;

namespace ClueTempoMod;

// The open case file tasks the AI can work on in the current match, and how far this
// match has got with them. Progress is counted from the moment the AI is watching.
internal sealed class MatchGoals
{
    private readonly HashSet<string> _visited = new();
    private readonly Dictionary<long, int> _suggested = new();
    private readonly HashSet<ECardCategory> _ownCards = new();
    private readonly Dictionary<ECardCategory, int> _sameCard = new();
    private readonly HashSet<ECardCategory> _allCards = new();
    private readonly Dictionary<long, HashSet<long>> _suspectsByRoom = new();
    private int _rooms;
    private int _suspectsInOneRoom;
    private bool _suggestOften;

    internal string GameId { get; private set; }

    // True if winning this match completes a task. Winning then comes before everything else.
    internal bool MustWin { get; private set; }

    // True if a task asks for particular cards in a suggestion.
    internal bool WantsCards =>
        _ownCards.Count > 0 || _sameCard.Count > 0 || _allCards.Count > 0 || _suspectsInOneRoom > 0;

    internal static MatchGoals Load(GameContext context, PlayerData player)
    {
        var goals = new MatchGoals { GameId = context.GameData.GameId };
        var tasks = AppController.s_Instance.CaseFiles
            .GetActiveTasksForCaseFile(context.GameData.ThemeId, true);
        var unsupported = new List<string>();
        for (var i = 0; i < tasks.Length; i++)
        {
            if (!goals.Add(tasks[i], player)) unsupported.Add(Describe(tasks[i]));
        }
        Plugin.Logger.LogInfo($"Tasks for {context.GameData.ThemeId} as {player.SuspectId}: {goals.Summary()}");
        if (unsupported.Count > 0)
            Plugin.Logger.LogInfo($"Open here without steering: {string.Join(", ", unsupported)}");
        return goals;
    }

    // True while playing on can still bring a task forward.
    internal bool Pending(GameContext context)
    {
        // These count across matches, so every further turn helps.
        if (_ownCards.Count > 0 || _suggestOften) return true;
        if (_visited.Count < _rooms || SuspectsMissing) return true;
        foreach (var category in _allCards)
        {
            var ids = CategoryCards(context, category).Unpack();
            for (var i = 0; i < ids.Count; i++)
            {
                if (!_suggested.ContainsKey(ids[i])) return true;
            }
        }
        foreach (var goal in _sameCard)
        {
            if (MostSuggested(CategoryCards(context, goal.Key)) < goal.Value) return true;
        }
        return false;
    }

    internal string Summary()
    {
        var parts = new List<string>();
        if (MustWin) parts.Add("win this match");
        foreach (var category in _ownCards) parts.Add($"own {category}");
        foreach (var goal in _sameCard) parts.Add($"same {goal.Key} {goal.Value}x");
        foreach (var category in _allCards) parts.Add($"all {category}s");
        if (_suspectsInOneRoom > 0) parts.Add($"{_suspectsInOneRoom} suspects per room");
        if (_rooms > 0) parts.Add($"{_rooms} rooms");
        if (_suggestOften) parts.Add("suggestions");
        return parts.Count == 0 ? "none" : string.Join(", ", parts);
    }

    internal void RecordRoom(GameContext context, PlayerData player)
    {
        var room = RoomAt(context, player.BoardPosition);
        if (room != null) _visited.Add(room.CardId);
    }

    internal void RecordSuggestion(GameContext context, GameCardSet cards)
    {
        var ids = cards.Unpack();
        for (var i = 0; i < ids.Count; i++)
        {
            _suggested.TryGetValue(ids[i], out var times);
            _suggested[ids[i]] = times + 1;
        }

        var room = FirstCard(cards.Intersection(CategoryCards(context, ECardCategory.Room)));
        var suspect = FirstCard(cards.Intersection(CategoryCards(context, ECardCategory.Suspect)));
        if (room == 0 || suspect == 0) return;
        if (!_suspectsByRoom.TryGetValue(room, out var seen)) _suspectsByRoom[room] = seen = new HashSet<long>();
        seen.Add(suspect);
    }

    // The reachable room that helps a task most, or null to leave the choice to the AI.
    internal GameBoard.Location PickRoom(GameContext context, PlayerData player, out Coord target)
    {
        target = default;
        GameBoard.Location best = null;
        var bestScore = 0;
        var rooms = context.GameData.GameBoard.Locations;

        for (var i = 0; i < rooms.Length; i++)
        {
            var room = rooms[i];
            if (room == null || string.IsNullOrEmpty(room.CardId)) continue;

            var score = Score(context, room);
            if (score <= bestScore) continue;

            // The same target and legality check the game's AI uses.
            var door = room.GetClosestDoor(player.BoardPosition, true);
            if (!context.GameData.IsValidPosition(door, player.PlayerId, context)) continue;

            best = room;
            bestScore = score;
            target = door;
        }
        return best;
    }

    // Swaps cards in the AI's suggestion where a task asks for it. The room stays.
    internal GameCardSet Adjust(GameContext context, PlayerData player, GameCardSet suggestion)
    {
        var room = FirstCard(suggestion.Intersection(CategoryCards(context, ECardCategory.Room)));
        foreach (var category in new[] { ECardCategory.Suspect, ECardCategory.Weapon })
        {
            var cards = CategoryCards(context, category);
            var repeat = _sameCard.TryGetValue(category, out var times) && MostSuggested(cards) < times;

            GameCardId card = default;
            var found = _ownCards.Contains(category) &&
                        TryMostSuggested(player.CardHand.Intersection(cards), 0, out card);
            if (!found && _allCards.Contains(category)) found = TryLeastSuggested(cards, out card);
            if (!found && category == ECardCategory.Suspect && SuspectsMissing)
                found = TryNewSuspect(cards, room, out card);
            // Without an earlier suggestion the AI's card becomes the one to repeat.
            if (!found && repeat) found = TryMostSuggested(cards, 1, out card);

            if (found) suggestion = suggestion.Subtract(suggestion.Intersection(cards)).Add(card);
        }
        return suggestion;
    }

    // False for a location task the AI cannot work towards on purpose.
    private bool Add(SCaseFileTask entry, PlayerData player)
    {
        var task = entry.TaskData;
        if (task == null) return true;
        var parameters = task.MethodParameters;

        switch (task.Method)
        {
            case "SuggestOwnCards":
                if (TryCategory(parameters, 0, out var own)) _ownCards.Add(own);
                break;
            case "SuggestSameCard":
                if (TryCategory(parameters, 0, out var same) && TryNumber(parameters, 1, out var times))
                    _sameCard[same] = times;
                break;
            case "EnterRooms":
                if (TryNumber(parameters, 0, out var rooms)) _rooms = Math.Max(_rooms, rooms);
                break;
            case "SuggestedAll":
                if (TryCategory(parameters, 0, out var all)) _allCards.Add(all);
                break;
            case "SuggestDifferentSuspectsSameRoom":
                if (TryNumber(parameters, 0, out var suspects))
                    _suspectsInOneRoom = Math.Max(_suspectsInOneRoom, suspects);
                break;
            case "MakeSuggestionsAsSuspect":
                if (entry.ExtraData == player.SuspectId) _suggestOften = true;
                break;
            case "WinGamesAsSuspect":
                if (entry.ExtraData == player.SuspectId) MustWin = true;
                break;
            default:
                return task.Page == ECaseFilePage.Suspects;
        }
        return true;
    }

    private static string Describe(SCaseFileTask entry)
    {
        var task = entry.TaskData;
        var parameters = new List<string>();
        for (var i = 0; task.MethodParameters != null && i < task.MethodParameters.Length; i++)
            parameters.Add(task.MethodParameters[i]);
        return $"{task.Method}({string.Join(", ", parameters)}) x{task.Target}";
    }

    private int Score(GameContext context, GameBoard.Location room)
    {
        if (_visited.Count < _rooms && !_visited.Contains(room.CardId)) return 100;

        var card = context.GameData.CardDeck.GetGameCardIdForCardId(room.CardId);
        // A room card is only suggested from inside that room.
        if (_allCards.Contains(ECardCategory.Room) && !_suggested.ContainsKey(card.Value)) return 50;
        // Back to a room where a further suspect completes the task.
        if (SuspectsMissing && _suspectsByRoom.TryGetValue(card.Value, out var seen)) return 20 + seen.Count;

        if (!_sameCard.TryGetValue(ECardCategory.Room, out var times)) return 0;
        _suggested.TryGetValue(card.Value, out var count);
        return count > 0 && count < times ? 10 + count : 0;
    }

    private bool SuspectsMissing
    {
        get
        {
            if (_suspectsInOneRoom == 0) return false;
            foreach (var seen in _suspectsByRoom.Values)
            {
                if (seen.Count >= _suspectsInOneRoom) return false;
            }
            return true;
        }
    }

    // The id of the first card in a set, or zero for an empty set.
    private static long FirstCard(GameCardSet cards)
    {
        var ids = cards.Unpack();
        return ids.Count == 0 ? 0 : ids[0];
    }

    private bool TryNewSuspect(GameCardSet suspects, long room, out GameCardId card)
    {
        card = default;
        if (!_suspectsByRoom.TryGetValue(room, out var seen)) return false;
        var ids = suspects.Unpack();
        for (var i = 0; i < ids.Count; i++)
        {
            if (seen.Contains(ids[i])) continue;
            card = new GameCardId(ids[i]);
            return true;
        }
        return false;
    }

    private bool TryLeastSuggested(GameCardSet cards, out GameCardId card)
    {
        card = default;
        var best = int.MaxValue;
        var ids = cards.Unpack();
        for (var i = 0; i < ids.Count; i++)
        {
            _suggested.TryGetValue(ids[i], out var times);
            if (times >= best) continue;
            best = times;
            card = new GameCardId(ids[i]);
        }
        return best != int.MaxValue;
    }

    private int MostSuggested(GameCardSet cards)
    {
        var most = 0;
        var ids = cards.Unpack();
        for (var i = 0; i < ids.Count; i++)
        {
            if (_suggested.TryGetValue(ids[i], out var times) && times > most) most = times;
        }
        return most;
    }

    private bool TryMostSuggested(GameCardSet cards, int atLeast, out GameCardId card)
    {
        card = default;
        var best = atLeast - 1;
        var found = false;
        var ids = cards.Unpack();
        for (var i = 0; i < ids.Count; i++)
        {
            _suggested.TryGetValue(ids[i], out var times);
            if (times <= best) continue;
            best = times;
            card = new GameCardId(ids[i]);
            found = true;
        }
        return found;
    }

    private static GameBoard.Location RoomAt(GameContext context, Coord position)
    {
        var room = context.GameData.GameBoard.GetBoardLocation(position);
        return room == null || string.IsNullOrEmpty(room.CardId) ? null : room;
    }

    private static GameCardSet CategoryCards(GameContext context, ECardCategory wanted)
    {
        var deck = context.GameData.CardDeck;
        var categories = deck.Categories;
        for (var i = 0; i < categories.Length; i++)
        {
            var cards = categories[i].CardSet;
            var ids = cards.Unpack();
            if (ids.Count == 0) continue;
            var sample = deck.GetCardByGameCardId(AppController.s_Instance.DataStore, new GameCardId(ids[0]));
            if (sample.Category == wanted) return cards;
        }
        throw new InvalidOperationException($"No {wanted} cards in this deck");
    }

    private static bool TryCategory(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStringArray parameters,
        int index, out ECardCategory category)
    {
        category = default;
        return parameters != null && index < parameters.Length &&
               Enum.TryParse(parameters[index], true, out category);
    }

    private static bool TryNumber(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStringArray parameters,
        int index, out int number)
    {
        number = 0;
        return parameters != null && index < parameters.Length && int.TryParse(parameters[index], out number);
    }
}
