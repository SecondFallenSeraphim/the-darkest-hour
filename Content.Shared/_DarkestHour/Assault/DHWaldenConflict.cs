using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Assault;

/// <summary>
/// Walden sector conflict vote + lore Attacker/Defender stubs (siege total overhaul §8 / §15).
/// Full lobby vote UI is deferred; roles and Atk/Def slot mapping can already key off this.
/// </summary>
[Prototype("dhWaldenConflict")]
public sealed partial class DHWaldenConflictPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public LocId? Description;

    /// <summary>Attacking subdivision / faction for this conflict.</summary>
    [DataField(required: true)]
    public DHAssaultFaction Attacker;

    /// <summary>Defending subdivision / faction for this conflict.</summary>
    [DataField(required: true)]
    public DHAssaultFaction Defender;
}

/// <summary>Round state for the chosen Walden conflict (set by vote or rule default).</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHWaldenConflictRuleComponent : Component
{
    /// <summary>Selected conflict proto id; null until vote resolves / default applied.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<DHWaldenConflictPrototype>? Conflict;

    /// <summary>When true, a lobby vote should run before round start (UI stub).</summary>
    [DataField]
    public bool EnableVote = true;
}

[Serializable, NetSerializable]
public sealed class DHWaldenConflictVoteStartedEvent(List<string> conflictIds) : EntityEventArgs
{
    public readonly List<string> ConflictIds = conflictIds;
}

[Serializable, NetSerializable]
public sealed class DHWaldenConflictSelectedEvent(string conflictId) : EntityEventArgs
{
    public readonly string ConflictId = conflictId;
}
