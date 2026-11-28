using Cluedo;
using Cluedo.Action;
using Cluedo.Data;
using Cluedo.DataStore;
using Cluedo.Logic.Player;
using Cluedo.UI.MenuSystem;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace ClueTempoMod;

// Plays match after match on its own: walks the menus, sets up an offline match that fits
// the open tasks, hands the seat to the AI and closes the result screens. Each step calls
// what the matching button calls. It never buys anything and never discards a saved match.
internal sealed class FullAuto
{
    private const float StepSeconds = 1f;
    private const float AfterActionSeconds = 2.5f;
    private const float StuckSeconds = 90f;
    private const int MinimumPlayers = 3;

    private MatchSetup _setup;
    private float _nextStep;
    private float _lastProgress;
    private string _screen;
    private string _aiStartedFor;
    private string _waitingFor;
    private int _suspectAttempts;
    private bool _ranInBackground;

    internal bool Active { get; private set; }

    internal void Start()
    {
        // Keep playing while you use another window.
        _ranInBackground = Application.runInBackground;
        Application.runInBackground = true;
        _waitingFor = null;
        Active = true;
        _setup = null;
        _screen = null;
        _aiStartedFor = null;
        _suspectAttempts = 0;
        _nextStep = 0f;
        _lastProgress = Time.unscaledTime;
    }

    internal void Stop()
    {
        if (Active) Application.runInBackground = _ranInBackground;
        Active = false;
    }

    // Called every frame while active. Returns a message for the overlay, or null.
    internal string Tick()
    {
        var now = Time.unscaledTime;
        if (now < _nextStep) return null;
        _nextStep = now + StepSeconds;

        var app = AppController.s_Instance;
        if (app == null) return Wait(now, "the game to start");

        // The title screen comes before the game's startup tasks count as finished.
        var menu = MenuManager.Instance?.GetActiveMenu();
        var title = menu?.TryCast<TitleScreen>();
        if (title != null && Usable(title.m_TextButton))
        {
            title.m_TextButton.onClick.Invoke();
            return Done("starting the game");
        }

        if (GameController.IsSceneLoading) return Wait(now, "a scene to load");
        if (title == null && (app.AppTaskController == null || !app.AppTaskController.IsFinished()))
            return Wait(now, "the game's startup tasks");

        var loading = app.FrontendController?.m_LoadingScreenView;
        if (loading != null && Usable(loading.m_ContinueButton) && loading.ContinueEvent != null)
        {
            loading._OnContinueButtonPressed();
            return Done("leaving the loading screen");
        }

        var context = app.m_GameController?.m_GameContext;
        if (menu != null)
        {
            var screen = menu.GetIl2CppType().Name;
            if (screen != _screen)
            {
                _screen = screen;
                _lastProgress = now;
                Plugin.Logger.LogInfo($"Full auto sees {screen}");
            }
            if (menu.CanAcceptInput())
            {
                var message = UseMenu(menu, screen, context);
                if (message != null || !Active) return message;
            }
        }

        if (context?.GameData != null && context.GameLogic != null)
        {
            switch (context.GameLogic.GetCurrentPhaseType())
            {
                case EPhase.Board:
                    _lastProgress = now;
                    return PlayMatch(context);
                case EPhase.PostGameAnalysis:
                    var message = CloseResults();
                    if (message != null) return message;
                    break;
            }
        }

        if (now - _lastProgress < StuckSeconds) return null;
        Stop();
        return $"Full auto stopped, stuck at {_screen ?? "an unknown screen"}";
    }

    // Returns what it did, or null if this menu needs nothing right now.
    private string UseMenu(Menu menu, string screen, GameContext context)
    {
        var main = menu.TryCast<MainMenu>();
        if (main != null)
        {
            if (!ChooseSetup()) return null;
            main._OnClickPlayButton();
            return Done("opening Play");
        }

        var play = menu.TryCast<PlayMenu>();
        if (play != null)
        {
            play._OnSinglePlayerModePressed();
            return Done("single player");
        }

        var resume = menu.TryCast<ResumeGamePopup>();
        if (resume != null)
        {
            resume._OnResumePressed();
            return Done("resuming the saved match");
        }

        var themes = menu.TryCast<ThemeSelectionMenu>();
        if (themes != null)
        {
            if (_setup == null && !ChooseSetup()) return null;
            themes.PickTheme(_setup.ThemeId);
            themes._AdvanceFlow();
            return Done($"location {_setup.ThemeId}");
        }

        var modes = menu.TryCast<GameModesMenu>();
        if (modes != null)
        {
            if (_setup == null && !ChooseSetup()) return null;
            _suspectAttempts = 0;
            modes.OpenLobbyMenu(_setup.Mode);
            return Done($"game mode {_setup.Mode}");
        }

        var lobby = menu.TryCast<LobbyMenu>();
        if (lobby != null) return SetUpLobby(lobby, context);

        var wrong = menu.TryCast<PostWrongAccusationPopup>();
        if (wrong != null)
        {
            wrong._OnSpectatePressed();
            return Done("watching the rest of the match");
        }

        var progress = menu.TryCast<CaseFileProgressMenu>();
        if (progress != null)
        {
            progress.ClickToContinue();
            return Done("closing the case file progress");
        }

        var reward = menu.TryCast<GrantProductPopup>();
        if (reward != null)
        {
            reward.GrantProductAndCloseMenu();
            return Done("collecting a reward");
        }

        // Tutorial messages during a match and in the menus.
        var tip = menu.TryCast<Cluedo.FTUE.FTUEMsgInGame>();
        if (tip != null)
        {
            if (!Usable(tip.m_ConfirmButton)) return null;
            tip.m_ConfirmButton.onClick.Invoke();
            return Done("closing a tutorial message");
        }

        var hint = menu.TryCast<Cluedo.FTUE.FTUEPopup>();
        if (hint != null)
        {
            if (!Usable(hint.m_CloseButton)) return null;
            hint.m_CloseButton.onClick.Invoke();
            return Done("closing a tutorial popup");
        }

        // Store offers are only ever dismissed.
        var offer = menu.TryCast<IAPPopup>();
        if (offer != null)
        {
            offer.OnBackPressed();
            return Done("dismissing a store offer");
        }

        // The "rate this app" popups.
        if (screen.StartsWith("RTA", System.StringComparison.Ordinal))
        {
            MenuManager.Instance.CloseMenu(menu, false);
            return Done("closing a rating popup");
        }

        return null;
    }

    private bool ChooseSetup()
    {
        _setup = TaskPicker.Choose();
        if (_setup == null)
        {
            Stop();
            Plugin.Logger.LogInfo("Full auto: no open task left to work on");
            return false;
        }
        Plugin.Logger.LogInfo(
            $"Full auto plan: {_setup.ThemeId}, suspect {_setup.SuspectId ?? "unchanged"}, {_setup.Mode}");
        return true;
    }

    private string SetUpLobby(LobbyMenu lobby, GameContext context)
    {
        if (context?.GameData == null || context.GameData.IsOnlineGame) return null;
        var player = AiTakeover.OnlyHuman(context);
        if (player == null) return null;

        // Only act while the lobby waits for this player's choices.
        var state = context.GameLogic.GetPlayerLogic(player.PlayerId)?.GetState();
        if (state?.TryCast<HLobbyState>() == null) return null;

        if (_setup?.SuspectId != null && player.SuspectId != _setup.SuspectId && _suspectAttempts < 3)
        {
            _suspectAttempts++;
            var token = Token.GetDefaultTokenForSuspect(_setup.SuspectId);
            context.GameLogic.RegisterAction(context,
                new ActionSetLobbyPlayerSuspect(player.PlayerId, _setup.SuspectId, token), true);
            return Done($"suspect {_setup.SuspectId}");
        }

        if (CountPlayers(context) < MinimumPlayers)
        {
            lobby.LobbyView._OnAddCPU(0, null);
            return Done("adding a computer player");
        }

        lobby.LobbyView._OnReadyPressed();
        return Done("starting the match");
    }

    private string PlayMatch(GameContext context)
    {
        // Once per match, so that F9 can still take the seat back.
        if (_aiStartedFor == context.GameData.GameId) return null;
        var state = AiTakeover.Refresh();
        if (state == AiState.NoMatch) return null;

        _aiStartedFor = context.GameData.GameId;
        return state == AiState.Human ? Done(AiTakeover.Toggle()) : null;
    }

    // The mod has already given the seat back, so the result buttons react.
    private string CloseResults()
    {
        var overview = Find<Cluedo.View.GameScoreView>();
        if (overview != null && Usable(overview.m_MainMenuButton))
        {
            overview.m_MainMenuButton.onClick.Invoke();
            return Done("continuing from the final score");
        }

        var score = Find<PlayerScoreView>();
        if (score == null) return null;
        if (Usable(score.m_ContinueButton))
        {
            score.m_ContinueButton.onClick.Invoke();
            return Done("continuing from your score");
        }
        if (Usable(score.m_ExitButton))
        {
            score.m_ExitButton.onClick.Invoke();
            return Done("leaving the match");
        }
        return null;
    }

    // Loading does not count as being stuck. The reason is logged once per change.
    private string Wait(float now, string reason)
    {
        _lastProgress = now;
        if (reason == _waitingFor) return null;
        _waitingFor = reason;
        Plugin.Logger.LogInfo($"Full auto waits for {reason}");
        return null;
    }

    private string Done(string what)
    {
        _lastProgress = Time.unscaledTime;
        _nextStep = _lastProgress + AfterActionSeconds;
        // The overlay notice also writes it to the log.
        return $"Auto: {what}";
    }

    private static int CountPlayers(GameContext context)
    {
        var players = context.GameData.Players;
        var count = 0;
        for (var i = 0; i < players.Length; i++)
        {
            if (players[i] != null && players[i].PlayerType != EPlayerType.None) count++;
        }
        return count;
    }

    private static T Find<T>() where T : Il2CppObjectBase =>
        Object.FindObjectOfType(Il2CppType.Of<T>())?.TryCast<T>();

    private static bool Usable(UnityEngine.UI.Selectable button) =>
        button != null && button.gameObject.activeInHierarchy && button.interactable;
}
