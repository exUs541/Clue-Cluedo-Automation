using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace ClueTempoMod;

// Handles the hotkeys, applies the speed and draws the status overlay in the top left corner.
public class ModController : MonoBehaviour
{
    public ModController(IntPtr pointer) : base(pointer) { }

    private int _level;
    private bool _speedKeyWasDown;
    private bool _aiKeyWasDown;
    private AiState _ai = AiState.NoMatch;
    private float _nextRefresh;
    private string _notice;
    private float _noticeUntil;
    private GUIStyle _style;
    private bool _overlayFailed;
    private bool _refreshFailed;
    private bool _playFailed;
    private bool _modeKeyWasDown;
    private AiMode _mode = AiMode.Win;
    private bool _autoKeyWasDown;
    private bool _autoStarted;
    private readonly FullAuto _auto = new();

    private void Update()
    {
        var focused = GameHasFocus();
        if (Pressed(Plugin.SpeedKey, focused, ref _speedKeyWasDown)) CycleSpeed();
        if (Pressed(Plugin.AiKey, focused, ref _aiKeyWasDown)) ToggleAi();
        if (Pressed(Plugin.ModeKey, focused, ref _modeKeyWasDown)) ToggleMode();
        if (Pressed(Plugin.AutoKey, focused, ref _autoKeyWasDown)) ToggleAuto();
        if (Plugin.AutoAtStart && !_autoStarted && OnlineGuard.BlockReason() == null)
        {
            _autoStarted = true;
            ToggleAuto();
        }

        // Every frame: at high speed the AI decides within a fraction of a second.
        if (_ai == AiState.Ai) PlayAiTurn();
        if (_auto.Active) RunFullAuto();

        // Unscaled time, so the overlay stays current while the game is paused.
        if (Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + 0.25f;
        RefreshAiState();
    }

    // Runs after the game scripts: if the game resets the speed, the selected level is
    // applied again. A pause (0) is left alone. At 1x the mod does not interfere at all.
    private void LateUpdate()
    {
        if (_level == 0) return;

        var blocked = OnlineGuard.BlockReason();
        if (blocked != null)
        {
            SetLevel(0, blocked);
            return;
        }

        var target = Plugin.Speeds[_level];
        var current = Time.timeScale;
        if (current > 0f && Math.Abs(current - target) > 0.001f) Time.timeScale = target;
    }

    private void OnGUI()
    {
        if (_overlayFailed) return;
        try
        {
            DrawOverlay();
        }
        catch (Exception error)
        {
            // Report once instead of flooding the log every frame.
            _overlayFailed = true;
            Plugin.Logger.LogError($"Overlay disabled: {error}");
        }
    }

    [HideFromIl2Cpp]
    private void DrawOverlay()
    {
        _style ??= new GUIStyle { alignment = TextAnchor.MiddleLeft };

        var scale = Math.Max(1f, Screen.height / 1080f);
        var showNotice = _notice != null && Time.unscaledTime < _noticeUntil;
        var x = 12f * scale;
        var y = 12f * scale;
        var lineHeight = 34f * scale;
        var width = (showNotice ? 520f : 320f) * scale;
        var lines = showNotice ? 5 : 4;

        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.DrawTexture(new Rect(x, y, width, lines * lineHeight + 8f * scale), Texture2D.whiteTexture);
        GUI.color = new Color(1f, 1f, 1f, 1f);
        _style.fontSize = (int)(23f * scale);

        var off = new Color(0.75f, 0.75f, 0.75f, 1f);
        var speedText = _level == 0
            ? "SPEED OFF"
            : $"SPEED ON  {Plugin.Speeds[_level].ToString(CultureInfo.InvariantCulture)}x";
        var speedColor = _level == 0 ? off : new Color(0.35f, 1f, 0.45f, 1f);

        var aiText = _ai switch
        {
            AiState.Ai => "AI PLAYS FOR YOU",
            AiState.Human => "AI OFF",
            _ => "AI OFF (no match)"
        };
        var aiColor = _ai == AiState.Ai ? new Color(1f, 0.65f, 0.2f, 1f) : off;

        var left = x + 10f * scale;
        DrawLine(left, y + 4f * scale, width, lineHeight, $"{speedText}   [{KeyName(Plugin.SpeedKey)}]", speedColor);
        DrawLine(left, y + 4f * scale + lineHeight, width, lineHeight, $"{aiText}   [{KeyName(Plugin.AiKey)}]", aiColor);
        var modeText = _mode == AiMode.Win ? "MODE: WIN" : "MODE: TASKS";
        var modeColor = _mode == AiMode.Win ? off : new Color(0.45f, 0.8f, 1f, 1f);
        DrawLine(left, y + 4f * scale + 2f * lineHeight, width, lineHeight, $"{modeText}   [{KeyName(Plugin.ModeKey)}]", modeColor);
        var autoText = _auto.Active ? "FULL AUTO ON" : "FULL AUTO OFF";
        var autoColor = _auto.Active ? new Color(1f, 0.45f, 0.85f, 1f) : off;
        DrawLine(left, y + 4f * scale + 3f * lineHeight, width, lineHeight, $"{autoText}   [{KeyName(Plugin.AutoKey)}]", autoColor);
        if (showNotice)
        {
            DrawLine(left, y + 4f * scale + 4f * lineHeight, width, lineHeight, _notice, new Color(1f, 0.9f, 0.3f, 1f));
        }
    }

    [HideFromIl2Cpp]
    private void DrawLine(float x, float y, float width, float height, string text, Color color)
    {
        _style.normal.textColor = color;
        GUI.Label(new Rect(x, y, width, height), new GUIContent(text), _style);
    }

    [HideFromIl2Cpp]
    private void CycleSpeed()
    {
        var blocked = OnlineGuard.BlockReason();
        if (blocked == null)
        {
            SetLevel((_level + 1) % Plugin.Speeds.Length, "key");
            return;
        }
        Notify($"Speed blocked: {blocked}");
    }

    [HideFromIl2Cpp]
    private void SetLevel(int level, string reason)
    {
        _level = level;
        if (Time.timeScale > 0f) Time.timeScale = Plugin.Speeds[level];
        Plugin.Logger.LogInfo($"Speed {Plugin.Speeds[level]}x ({reason})");
    }

    [HideFromIl2Cpp]
    private void ToggleAi()
    {
        var blocked = OnlineGuard.BlockReason();
        if (blocked != null)
        {
            Notify($"AI blocked: {blocked}");
            return;
        }

        try
        {
            Notify(AiTakeover.Toggle());
        }
        catch (Exception error)
        {
            Plugin.Logger.LogError($"AI takeover failed: {error}");
            Notify("AI takeover failed, see log");
        }
        RefreshAiState();
    }

    [HideFromIl2Cpp]
    private void ToggleMode()
    {
        _mode = _mode == AiMode.Win ? AiMode.Tasks : AiMode.Win;
        Notify(_mode == AiMode.Win ? "Mode: win the match" : "Mode: work on tasks");
    }

    // Full auto works on tasks at the highest speed. F8 and F10 can still change both.
    [HideFromIl2Cpp]
    private void ToggleAuto()
    {
        if (_auto.Active)
        {
            _auto.Stop();
            Notify("Full auto off");
            return;
        }

        var blocked = OnlineGuard.BlockReason();
        if (blocked != null)
        {
            Notify($"Full auto blocked: {blocked}");
            return;
        }

        _mode = AiMode.Tasks;
        SetLevel(Plugin.Speeds.Length - 1, "full auto");
        _auto.Start();
        Notify("Full auto on");
    }

    [HideFromIl2Cpp]
    private void RunFullAuto()
    {
        var blocked = OnlineGuard.BlockReason();
        if (blocked != null)
        {
            _auto.Stop();
            Notify($"Full auto stopped: {blocked}");
            return;
        }

        try
        {
            var message = _auto.Tick();
            if (message != null) Notify(message);
            else if (!_auto.Active) Notify("Full auto off: no open task left");
        }
        catch (Exception error)
        {
            _auto.Stop();
            Plugin.Logger.LogError($"Full auto failed: {error}");
            Notify("Full auto failed, see log");
        }
    }

    [HideFromIl2Cpp]
    private void PlayAiTurn()
    {
        if (OnlineGuard.BlockReason() != null) return;
        try
        {
            var message = AiPlayer.Tick(_mode);
            if (message != null) Notify(message);
        }
        catch (Exception error)
        {
            // The game's AI keeps playing on its own. Stop until the next refresh.
            _ai = AiState.NoMatch;
            if (_playFailed) return;
            _playFailed = true;
            Plugin.Logger.LogWarning($"Could not steer the AI: {error}");
        }
    }

    [HideFromIl2Cpp]
    private void RefreshAiState()
    {
        // In online matches the mod leaves the game completely alone.
        if (OnlineGuard.BlockReason() != null)
        {
            _ai = AiState.NoMatch;
            return;
        }

        try
        {
            if (AiTakeover.ReturnSeatAfterMatch()) Notify("Match over, you play again");
            _ai = AiTakeover.Refresh();
        }
        catch (Exception error)
        {
            // Expected while the game is between two states (loading, leaving a match).
            // Reported once, in case it is something else.
            _ai = AiState.NoMatch;
            if (_refreshFailed) return;
            _refreshFailed = true;
            Plugin.Logger.LogWarning($"Could not read the AI state: {error}");
        }
    }

    [HideFromIl2Cpp]
    private void Notify(string message)
    {
        _notice = message;
        _noticeUntil = Time.unscaledTime + 4f;
        Plugin.Logger.LogInfo(message);
    }

    private static bool Pressed(int key, bool focused, ref bool wasDown)
    {
        var down = focused && (GetAsyncKeyState(key) & 0x8000) != 0;
        var pressed = down && !wasDown;
        wasDown = down;
        return pressed;
    }

    private static string KeyName(int key) =>
        key >= 0x70 && key <= 0x87 ? $"F{key - 0x6F}" : $"key {key}";

    private static bool GameHasFocus()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var processId);
        return processId == (uint)Environment.ProcessId;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
