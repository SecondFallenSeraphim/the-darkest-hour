using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Skills;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Intel;

// Штабная разведка по образцу CMU/RMC: папки, диски, парольные терминалы. Очки командования — при сдаче
// на intel-компьютер или через переносной релей на метрополию (Империя / ОФСК). Код — DHIntelSystem.

/// <summary>Предмет разведки: сдаётся на intel-компьютер или homeworld-релей за очки командования.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHIntelItemComponent : Component
{
    /// <summary>Очки командования за сдачу (после чтения, если нужен <see cref="DHIntelReadableComponent"/>).</summary>
    [DataField, AutoNetworkedField]
    public int Points = 15;

    [DataField, AutoNetworkedField]
    public bool Submitted;

    /// <summary>Диски после расшифровки; папки/записки — после чтения.</summary>
    [DataField, AutoNetworkedField]
    public bool ReadyToSubmit;
}

/// <summary>Читаемый документ: do-after, затем подсказка (ключ диска / пароль терминала).</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHIntelReadableComponent : Component
{
    [DataField, AutoNetworkedField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    [DataField, AutoNetworkedField]
    public bool IsRead;

    /// <summary>Ключ/пароль, который документ открывает (заполняется при MapInit связкой).</summary>
    [DataField, AutoNetworkedField]
    public string RevealedCode = string.Empty;

    [DataField, AutoNetworkedField]
    public LocId? Clue;

    /// <summary>true — после чтения предмет готов к сдаче.</summary>
    [DataField, AutoNetworkedField]
    public bool SubmitAfterRead = true;
}

/// <summary>Шифрованный диск: ключ с папки, расшифровка на SIGINT-терминале.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHIntelDiskComponent : Component
{
    [DataField, AutoNetworkedField]
    public string EncryptionKey = string.Empty;

    [DataField, AutoNetworkedField]
    public bool Decrypted;

    /// <summary>Пароль терминала, который диск открывает после расшифровки (опционально).</summary>
    [DataField, AutoNetworkedField]
    public string TerminalPassword = string.Empty;
}

/// <summary>Папка с документами (цветной спрайт).</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHIntelFolderComponent : Component
{
    [DataField, AutoNetworkedField]
    public string ColorState = "folder";

    [DataField, AutoNetworkedField]
    public LocId ColorName = "dh-intel-color-white";
}

/// <summary>Intel-компьютер штаба: сдача предметов за очки.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHIntelComputerComponent : Component
{
    [DataField, AutoNetworkedField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2);

    /// <summary>Если задано — принимать сдачу только этой стороны; иначе — по бойцу.</summary>
    [DataField, AutoNetworkedField]
    public DHAssaultFaction? Faction;
}

/// <summary>SIGINT: слот диска + ввод ключа.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHIntelDiskReaderComponent : Component
{
    [DataField, AutoNetworkedField]
    public string ContainerId = "dh_intel_disk";
}

/// <summary>Парольный data-терминал на поверхности: upload → очки.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHIntelDataTerminalComponent : Component
{
    [DataField, AutoNetworkedField]
    public string Password = string.Empty;

    [DataField, AutoNetworkedField]
    public int Points = 40;

    [DataField, AutoNetworkedField]
    public bool Completed;

    [DataField, AutoNetworkedField]
    public TimeSpan UploadDelay = TimeSpan.FromSeconds(8);
}

/// <summary>Кандидат: при старте раунда часть получает <see cref="DHIntelDataTerminalComponent"/>.</summary>
[RegisterComponent]
public sealed partial class DHIntelDataTerminalCandidateComponent : Component;

/// <summary>Переносной релей на метрополию (сложенный): Империя / ОФСК сдают intel с поля.</summary>
[RegisterComponent]
public sealed partial class DHHomeworldRelayFoldedComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Deployed;

    [DataField]
    public TimeSpan DeployTime = TimeSpan.FromSeconds(6);
}

/// <summary>Развёрнутый homeworld-релей: сдача intel + связь с метрополией.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHHomeworldRelayComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public EntProtoId Folded;

    [DataField(required: true), AutoNetworkedField]
    public DHAssaultFaction Faction;

    [DataField, AutoNetworkedField]
    public TimeSpan FoldTime = TimeSpan.FromSeconds(6);

    [DataField, AutoNetworkedField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2);
}

[Serializable, NetSerializable]
public sealed partial class DHIntelReadDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHIntelSubmitDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHIntelUploadDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHHomeworldRelayDeployDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHHomeworldRelayFoldDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public enum DHIntelPasswordUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class DHIntelPasswordState(string prompt) : BoundUserInterfaceState
{
    public string Prompt = prompt;
}

[Serializable, NetSerializable]
public sealed class DHIntelPasswordMessage(string password) : BoundUserInterfaceMessage
{
    public string Password = password;
}

#region Каталог разведданных + сканер (CMU/RMC View Intel)

/// <summary>Тип улики в личном каталоге (вкладки UI).</summary>
[Serializable, NetSerializable]
public enum DHIntelClueKind : byte
{
    Document,
    DiskKey,
    TerminalPassword,
    Research,
}

/// <summary>Одна найденная улика: название источника, код, тип.</summary>
[DataDefinition]
[Serializable, NetSerializable]
public sealed partial class DHIntelClueEntry
{
    [DataField]
    public DHIntelClueKind Kind;

    [DataField]
    public string Title = string.Empty;

    [DataField]
    public string Code = string.Empty;

    [DataField]
    public string Source = string.Empty;
}

/// <summary>Личный каталог улик бойца (после чтения / скана / расшифровки диска).</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedDHIntelSystem))]
public sealed partial class DHIntelKnowledgeComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<DHIntelClueEntry> Clues = new();
}

/// <summary>
/// Как RMC <c>ViewIntelObjectives</c>: действие открывает окно найденных паролей/документов.
/// На развед-офицерах; на intel-компьютере <see cref="AddAction"/> = false — открытие рукой.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedDHIntelSystem))]
public sealed partial class DHViewIntelComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntProtoId ActionId = "DHActionViewIntel";

    [DataField, AutoNetworkedField]
    public bool AddAction = true;

    [DataField, AutoNetworkedField]
    public EntityUid? Action;
}

/// <summary>Карманный сканер документов: InteractUsing по <see cref="DHIntelReadableComponent"/>.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHDocumentScannerComponent : Component
{
    [DataField, AutoNetworkedField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2.5);

    /// <summary>Навык, ускоряющий скан; без него (у кого есть набор навыков) — медленнее / запрет при MinLevel.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<DHSkillPrototype> Skill = "DHSkillIntel";

    [DataField, AutoNetworkedField]
    public int MinSkillLevel = 1;
}

public sealed partial class DHViewIntelActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed partial class DHIntelScanDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public enum DHIntelReviewUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class DHIntelReviewState(List<DHIntelClueEntry> clues) : BoundUserInterfaceState
{
    public List<DHIntelClueEntry> Clues = clues;
}

[Serializable, NetSerializable]
public sealed class DHIntelReviewRefreshMessage : BoundUserInterfaceMessage;

#endregion

/// <summary>Общая логика каталога/скана; серверная реализация — <c>DHIntelSystem</c>.</summary>
public abstract partial class SharedDHIntelSystem : EntitySystem;
