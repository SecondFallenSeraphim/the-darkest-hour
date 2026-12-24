using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Medical.Trauma;

/// <summary>
/// Степень повреждения части тела на медсканере (кукла): зелёный / жёлтый / красный / чёрный.
/// </summary>
[Serializable, NetSerializable]
public enum DHAnalyzerPartSeverity : byte
{
    /// <summary>Зелёный — без травм.</summary>
    Ok = 0,

    /// <summary>Жёлтый — умеренные повреждения.</summary>
    Moderate = 1,

    /// <summary>Красный — тяжёлые травмы.</summary>
    Severe = 2,

    /// <summary>Чёрный — части нет.</summary>
    Missing = 3,
}

/// <summary>
/// Снимок одной зоны для UI медсканера: цвет на кукле + текст по выбранной части.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class DHAnalyzerPartStatus
{
    [DataField]
    public string Category = string.Empty;

    [DataField]
    public DHAnalyzerPartSeverity Severity;

    [DataField]
    public float Brute;

    [DataField]
    public float Burn;

    /// <summary>Локализованные находки (перелом, кровотечение, органы…).</summary>
    [DataField]
    public List<string> Findings = new();
}
