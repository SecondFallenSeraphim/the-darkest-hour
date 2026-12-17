using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._DarkestHour.Roles;

/// <summary>
/// One High priority slot per subdivision (ИМП / КРА / ЭК) for siege factions.
/// Other departments share a single global High slot. Siege total overhaul §15 / lobby tabs.
/// </summary>
public static class DHJobPriorityGroups
{
    public const string Global = "global";

    /// <summary>High-priority group id for a job (department subdivision / side, else global).</summary>
    public static string GetGroup(ProtoId<JobPrototype> jobId, IPrototypeManager? proto)
    {
        if (proto == null)
            return Global;

        DepartmentPrototype? best = null;
        foreach (var department in proto.EnumeratePrototypes<DepartmentPrototype>())
        {
            if (!department.Roles.Contains(jobId))
                continue;

            if (best == null || department.Weight > best.Weight)
                best = department;
        }

        if (best == null)
            return Global;

        // Subdivision (dhSide) is the High slot boundary for Empire / Republic / ONC.
        if (best.DHSide is { } side)
            return side.Id;

        if (best.DHMode is { } mode)
            return mode.Id;

        return Global;
    }

    public static bool SameGroup(ProtoId<JobPrototype> jobId, string group, IPrototypeManager? proto)
    {
        return GetGroup(jobId, proto) == group;
    }
}
