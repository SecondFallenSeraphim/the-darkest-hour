using Content.Shared._DarkestHour.Shuttles.Rift;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._DarkestHour.Assault;

/// <summary>
/// Walden sector conflict vote + lore Attacker/Defender (siege total overhaul §8 / §15).
/// Lobby vote picks one of VAL-18-E / VAL-7-B / VAL-24-2f before round start.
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

    /// <summary>Star system of the contested landable (DHSystemVAL7 / VAL18 / VAL24).</summary>
    [DataField(required: true)]
    public ProtoId<DHStarSystemPrototype> System;

    /// <summary>Celestial body id within <see cref="System"/> (B / E / P2F).</summary>
    [DataField(required: true)]
    public string Body = string.Empty;

    /// <summary>Transit Walden system where the assault carrier starts the round (VAL-1).</summary>
    [DataField(required: true)]
    public ProtoId<DHStarSystemPrototype> StartSystem;
    /// <summary>Walden sector-plot node id (VAL-7 / VAL-18 / VAL-24) for tabletop FoW.</summary>
    [DataField(required: true)]
    public string PlotId = string.Empty;

    [DataField]
    public ResPath? CarrierPath;

    [DataField]
    public EntProtoId? CarrierStation;

    [DataField]
    public LocId? CarrierName;

    [DataField]
    public ResPath? DropshipPath;

    [DataField]
    public List<LocId>? DropshipNames;
}

/// <summary>Round state for the chosen Walden conflict (set by vote or rule default).</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHWaldenConflictRuleComponent : Component
{
    /// <summary>Selected conflict proto id; null until vote resolves / default applied.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<DHWaldenConflictPrototype>? Conflict;

    /// <summary>When true, a lobby vote should run before round start.</summary>
    [DataField]
    public bool EnableVote = true;

    /// <summary>
    /// When to fire Black Queen / S.A.L.I.Z.A.I.N. / M.A.R.S. faction announces (round start + delay).
    /// Server-only; not networked / not map-serialized.
    /// </summary>
    [ViewVariables]
    public TimeSpan? WakeAt;

    /// <summary>True after the delayed faction wake announces have been sent this round.</summary>
    [ViewVariables]
    public bool WakeFired;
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
