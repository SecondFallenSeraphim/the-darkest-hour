using System.Linq;
using Content.Shared._RMC14.Marines.Roles.Ranks;
using Content.Shared.Roles;

namespace Content.Client.Lobby.UI;

// DarkestHour: job description helpers (ranks). Favourite-squad UX removed from roles tabs.
public sealed partial class HumanoidProfileEditor
{
    /// <summary>
    /// Описание должности с её званиями, как в RMC (решение автора 2026-11-19): от младшего к старшему, с наигранным
    /// временем на должности, нужным для звания.
    /// </summary>
    private string? DHJobDescription(JobPrototype job)
    {
        var description = job.LocalizedDescription;
        if (job.Ranks is not { Count: > 0 } ranks)
            return description;

        var lines = new List<string>();
        foreach (var (rankId, requirements) in ranks.Reverse())
        {
            if (!_prototypeManager.TryIndex(rankId, out var rank))
                continue;

            var hours = requirements?.OfType<RoleTimeRequirement>().Select(r => r.Time.TotalHours).DefaultIfEmpty(0).Max() ?? 0;
            lines.Add(hours > 0
                ? Loc.GetString("dh-job-rank-line-time", ("rank", Loc.GetString(rank.Name)), ("hours", (int) hours))
                : Loc.GetString("dh-job-rank-line", ("rank", Loc.GetString(rank.Name))));
        }

        if (lines.Count == 0)
            return description;

        var ranksText = Loc.GetString("dh-job-ranks-header") + "\n" + string.Join("\n", lines);
        return string.IsNullOrEmpty(description) ? ranksText : description + "\n\n" + ranksText;
    }
}
