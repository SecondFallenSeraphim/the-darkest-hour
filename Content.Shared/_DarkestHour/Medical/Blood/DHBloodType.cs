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

/// <summary>Назначение и раздача групп крови.</summary>
public static class DHBloodTypes
{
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
}
