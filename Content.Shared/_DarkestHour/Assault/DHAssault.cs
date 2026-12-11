using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Assault;

// Режим «Штурм» (базовый режим, решение автора 2026-10-24): имперский десантный авианосец прыгает из соседней
// системы, штурмует военную базу Республики на планете и должен вывезти экспериментальный образец.

[Serializable, NetSerializable]
public enum DHAssaultFaction : byte
{
    Republic,
    Empire,

    /// <summary>ОФСК — «Восстание» (военпол «Восстания» — <see cref="Republic"/>).</summary>
    Front,
    Expedition,
}

/// <summary>Server → ghost client: reinforcement wave countdown and Ready state.</summary>
[Serializable, NetSerializable]
public sealed class DHAssaultReinforcementStatusEvent : EntityEventArgs
{
    public bool Available;
    public bool Ready;
    public int Tickets;
    public int SecondsUntilWave;
}

/// <summary>Ghost → server: mark (or clear) readiness for the next reinforcement wave.</summary>
[Serializable, NetSerializable]
public sealed class DHAssaultReinforcementReadyEvent : EntityEventArgs
{
    public bool Ready = true;
}

/// <summary>
/// Экспериментальный образец — цель Империи. Хранится в хранилище штаба базы. Вывезен, если находится на борту
/// авианосца, когда тот уходит из системы.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHExperimentalSampleComponent : Component;
