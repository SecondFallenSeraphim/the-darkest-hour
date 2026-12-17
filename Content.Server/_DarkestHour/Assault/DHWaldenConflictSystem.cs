using Content.Shared._DarkestHour.Assault;
using Robust.Shared.Prototypes;

namespace Content.Server._DarkestHour.Assault;

/// <summary>
/// Stub: selects a default Walden conflict and exposes Attacker/Defender for job-slot mapping.
/// Full lobby vote UI is intentionally not implemented here.
/// </summary>
public sealed class DHWaldenConflictSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;

    /// <summary>Default conflict when no vote has run (VAL-7: Imp atk / Rep def — matches current Military Base).</summary>
    public static readonly ProtoId<DHWaldenConflictPrototype> DefaultConflict = "DHWaldenVAL7";

    public bool TryGetSelected(EntityUid rule, out DHWaldenConflictPrototype conflict,
        DHWaldenConflictRuleComponent? comp = null)
    {
        conflict = default!;
        if (!Resolve(rule, ref comp, false))
            return false;

        var id = comp.Conflict ?? DefaultConflict;
        return _proto.TryIndex(id, out conflict!);
    }

    public void EnsureDefault(EntityUid rule, DHWaldenConflictRuleComponent? comp = null)
    {
        if (!Resolve(rule, ref comp, false))
            return;

        if (comp.Conflict != null)
            return;

        comp.Conflict = DefaultConflict;
        Dirty(rule, comp);
        RaiseLocalEvent(new DHWaldenConflictSelectedEvent(DefaultConflict));
    }

    /// <summary>Whether <paramref name="faction"/> is defending in the selected conflict.</summary>
    public bool IsDefending(EntityUid rule, DHAssaultFaction faction, DHWaldenConflictRuleComponent? comp = null)
    {
        return TryGetSelected(rule, out var conflict, comp) && conflict.Defender == faction;
    }
}
