using System;
using System.Collections.Generic;
using Cluedo;
using Cluedo.Data;
using Cluedo.DataStore;
using Cluedo.Utils;

namespace ClueTempoMod;

internal sealed class MatchSetup
{
    internal string ThemeId;
    internal string SuspectId; // null: keep whatever the lobby suggests
    internal EVisualGameMode Mode;
}

// Chooses location, suspect and game mode for the next match from the open case file tasks.
internal static class TaskPicker
{
    // Null if no owned location or suspect has an open task.
    internal static MatchSetup Choose()
    {
        var app = AppController.s_Instance;
        var themes = U.GetOwnedThemeIds();
        var suspects = new Dictionary<string, int>();
        var keySuspects = new HashSet<string>();
        var open = new SortedSet<string>(StringComparer.Ordinal);
        string theme = null;
        var themeTasks = 0;
        var themeNeedsKey = false;

        for (var t = 0; t < themes.Length; t++)
        {
            var id = themes[t];
            var tasks = app.CaseFiles.GetActiveTasksForCaseFile(id, true);
            var count = 0;
            var needsKey = false;
            for (var i = 0; i < tasks.Length; i++)
            {
                var entry = tasks[i];
                var task = entry.TaskData;
                if (task == null) continue;
                if (task.Page != ECaseFilePage.Suspects)
                {
                    count++;
                    needsKey |= NeedsKeyMode(task, app.DataStore.GetThemeById(id), null);
                    continue;
                }
                if (entry.ExtraData == null) continue;
                open.Add($"{entry.ExtraData} {task.Method}");
                var weight = SuspectWeight(task.Method);
                if (weight == 0) continue;
                if (!suspects.TryGetValue(entry.ExtraData, out var known) || weight > known)
                    suspects[entry.ExtraData] = weight;
                if (NeedsKeyMode(task, null, app.DataStore.GetSuspectById(entry.ExtraData)))
                    keySuspects.Add(entry.ExtraData);
            }
            if (count <= themeTasks) continue;
            theme = id;
            themeTasks = count;
            themeNeedsKey = needsKey;
        }

        string suspect = null;
        string suspectTheme = null;
        var best = 0;
        var available = app.DataStore.GetSuspectsAvailableForPlayer(app.ProductCatalog, false);
        for (var i = 0; i < available.Count; i++)
        {
            var candidate = available[i];
            if (!suspects.TryGetValue(candidate.UniqueId, out var weight)) continue;
            var score = weight * 2 + (candidate.ThemeId == theme ? 1 : 0);
            if (score <= best) continue;
            best = score;
            suspect = candidate.UniqueId;
            suspectTheme = candidate.ThemeId;
        }

        Plugin.Logger.LogInfo($"Open suspect tasks: {(open.Count == 0 ? "none" : string.Join(", ", open))}");

        if (theme == null && suspectTheme != null && U.IsThemeOwned(suspectTheme)) theme = suspectTheme;
        if (theme == null) return null;

        var key = themeNeedsKey || (suspect != null && keySuspects.Contains(suspect));
        return new MatchSetup
        {
            ThemeId = theme,
            SuspectId = suspect,
            // Clue Cards unless a task is about key questions.
            Mode = key ? EVisualGameMode.Variant : EVisualGameMode.ClueCards
        };
    }

    // Each suspect has three tasks in a row: play as, suggest as, win as. The surer one
    // match is to move a task on, the sooner that suspect is picked.
    private static int SuspectWeight(string method) => method switch
    {
        "PlayGamesAsSuspect" => 3,
        "MakeSuggestionsAsSuspect" => 2,
        "WinGamesAsSuspect" => 1,
        _ => 0
    };

    private static bool NeedsKeyMode(CaseFileTask task, Theme theme, Suspect suspect)
    {
        if (task.Method != null && task.Method.Contains("FollowUp")) return true;
        try
        {
            var text = suspect != null ? task.LocalizeTaskDescription(suspect)
                : theme != null ? task.LocalizeTaskDescription(theme) : null;
            return text != null && text.IndexOf("key question", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        catch (Exception)
        {
            // No description for this task: the method name decided already.
            return false;
        }
    }
}
