using Cluedo;
using Cluedo.AI;
using Cluedo.Data;
using Cluedo.DataStore;

namespace ClueTempoMod;

internal enum AiState { NoMatch, Human, Ai }

// Hands your seat to the computer player, using the takeover switch the game has for
// inactive online players. Offline matches only: the caller checks OnlineGuard first.
internal static class AiTakeover
{
    private const EAIStrategy Strategy = EAIStrategy.Example_Hard;

    // Reads the current state and keeps the game from taking the seat back.
    internal static AiState Refresh()
    {
        var context = MatchContext();
        if (context == null) return AiState.NoMatch;

        var player = SingleHuman(context, out _);
        if (player == null) return AiState.NoMatch;
        if (!player.AITakeover) return AiState.Human;

        TrackInactivity(context, false);
        return AiState.Ai;
    }

    // Returns a short message for the overlay.
    internal static string Toggle()
    {
        var context = MatchContext();
        if (context == null) return "Start an offline match first";

        var player = SingleHuman(context, out var humans);
        if (player == null) return $"AI needs exactly 1 human player (found {humans})";

        var enable = !player.AITakeover;
        Switch(context, player, enable);

        if (player.AITakeover != enable) return "The game did not accept the AI switch";
        return enable ? "AI takes over your turns" : "You play again";
    }

    // Only the human player logic listens to the buttons on the result screens, so the
    // seat goes back to you as soon as the match is over. Returns true if it did.
    internal static bool ReturnSeatAfterMatch()
    {
        var context = LoadedGame();
        if (context == null) return false;

        var phase = context.GameLogic.GetCurrentPhaseType();
        if (phase != EPhase.PostGameAnalysis && phase != EPhase.Lobby) return false;

        var player = SingleHuman(context, out _);
        if (player == null || !player.AITakeover) return false;

        Switch(context, player, false);
        return true;
    }

    // The running match and your seat in it, while the AI plays that seat.
    internal static bool TryGetAiSeat(out GameContext context, out PlayerData player)
    {
        context = MatchContext();
        player = context == null ? null : SingleHuman(context, out _);
        return player != null && player.AITakeover;
    }

    // The flag is set directly. Registering the game's takeover action would also open
    // the "Are you still there?" popup, and closing that popup hands the seat back.
    private static void Switch(GameContext context, PlayerData player, bool enable)
    {
        TrackInactivity(context, !enable);
        if (enable) UseStrongAi(context, player);
        player.ACTION_SetAITakeOver(enable);
        context.GameLogic.ReaffirmAllPlayerLogicTypes(context);
    }

    // Your seat gets the game's hard AI, so it draws more conclusions from what it has
    // seen. Its notes are worked through again right away, also after a late takeover.
    private static void UseStrongAi(GameContext context, PlayerData player)
    {
        if (player.AIClueSheet == null || AIStrategyManager.GetAIStrategy(Strategy) == null) return;

        Plugin.Logger.LogInfo($"AI strategy: {player.AIStrat} -> {Strategy}");
        player.ACTION_SetAIStrategy(Strategy);
        AIClueSheet.Evaluate(context.GameData, player.AIClueSheet, Strategy);
    }

    // While the game tracks inactivity, any key press or click ends an AI takeover.
    private static void TrackInactivity(GameContext context, bool track)
    {
        var inactivity = context.GameLogic.m_PhaseLogic?.m_InactivityLogic;
        if (inactivity != null) inactivity.m_TrackingInactivity = track;
    }

    // The running match on the board, or null in menus, the lobby and the result screens.
    private static GameContext MatchContext()
    {
        var context = LoadedGame();
        if (context == null) return null;
        return context.GameLogic.GetCurrentPhaseType() == EPhase.Board ? context : null;
    }

    // The current game in any phase, or null if none is loaded.
    private static GameContext LoadedGame()
    {
        var context = AppController.s_Instance?.m_GameController?.m_GameContext;
        return context?.GameData == null || context.GameLogic == null ? null : context;
    }

    internal static PlayerData OnlyHuman(GameContext context) => SingleHuman(context, out _);

    // With several human players the mod would play for someone else, so it returns null.
    private static PlayerData SingleHuman(GameContext context, out int humans)
    {
        humans = 0;
        PlayerData found = null;
        var players = context.GameData.Players;
        if (players == null) return null;

        for (var i = 0; i < players.Length; i++)
        {
            var player = players[i];
            if (player == null || player.PlayerType != EPlayerType.Human) continue;
            humans++;
            found = player;
        }
        return humans == 1 ? found : null;
    }
}
