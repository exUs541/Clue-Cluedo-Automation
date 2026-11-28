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
                // Playing one match completes "play as" tasks, so they come first.
                var weight = task.Method == "PlayGamesAsSuspect" ? 2
                    : task.Method == "MakeSuggestionsAsSuspect" ? 1 : 0;
                if (weight == 0 || entry.ExtraData == null) continue;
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
