using Robust.Shared.GameStates;
using Robust.Shared.Random;

namespace Content.Shared._DarkestHour.Medical.Blood;

/// <summary>
/// Группа крови персонажа (CMU/RuCM / CM-SS13: ABO+Rh на жетонах и в медицине).
/// Веса как в cmss13 human Initialize: O−7 O+38 A−6 A+34 B−2 B+9 AB−1 AB+3.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHBloodTypeComponent : Component
{
    /// <summary>Строка ABO+Rh, например <c>O+</c>. Пусто — ещё не назначена.</summary>
    [DataField, AutoNetworkedField]
    public string BloodType = string.Empty;
}

/// <summary>Назначение, раздача и совместимость групп крови (CM-SS13 <c>get_safe_blood</c>).</summary>
public static class DHBloodTypes
{
    /// <summary>CM-SS13: toxin per unit of incompatible blood transfused.</summary>
    public const float IncompatiblePoisonPerUnit = 0.5f;

    /// <summary>CM-SS13 weighted pick (sum 100).</summary>
    private static readonly (string Type, int Weight)[] Weights =
    [
        ("O-", 7),
        ("O+", 38),
        ("A-", 6),
        ("A+", 34),
        ("B-", 2),
        ("B+", 9),
        ("AB-", 1),
        ("AB+", 3),
    ];

    public static string Pick(IRobustRandom random)
    {
        var roll = random.Next(100);
        var acc = 0;
        foreach (var (type, weight) in Weights)
        {
            acc += weight;
            if (roll < acc)
                return type;
        }

        return "O+";
    }

    /// <summary>
    /// Доноры, безопасные для получателя (CM-SS13 <c>get_safe_blood</c>).
    /// Пустой/неизвестный тип получателя → пустой список (см. <see cref="CanReceive"/>).
    /// </summary>
    public static IReadOnlyList<string> GetSafeDonors(string? recipientType)
    {
        return recipientType switch
        {
            "A-" => ["A-", "O-"],
            "A+" => ["A-", "A+", "O-", "O+"],
            "B-" => ["B-", "O-"],
            "B+" => ["B-", "B+", "O-", "O+"],
            "AB-" => ["A-", "B-", "O-", "AB-"],
            "AB+" => ["A-", "A+", "B-", "B+", "O-", "O+", "AB-", "AB+"],
            "O-" => ["O-"],
            "O+" => ["O-", "O+"],
            _ => [],
        };
    }

    /// <summary>
    /// Можно ли переливать кровь донора получателю.
    /// Как CM: нет метки группы на пакете → объём восстанавливается; иначе матрица ABO+Rh.
    /// Нет группы у получателя (животные / без компонента) → не режем переливание.
    /// </summary>
    public static bool CanReceive(string? recipientType, string? donorType)
    {
        if (string.IsNullOrEmpty(donorType))
            return true;

        if (string.IsNullOrEmpty(recipientType))
            return true;

        var safe = GetSafeDonors(recipientType);
        for (var i = 0; i < safe.Count; i++)
        {
            if (safe[i] == donorType)
                return true;
        }

        return false;
    }
}
