using Content.Server._DarkestHour.Supply;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Distress;

namespace Content.Server._DarkestHour.Distress;

/// <summary>
/// Очки командования Экспедиционного Корпуса ОНК: зеркало <see cref="DHCommandPointsSystem"/> для стороны
/// <see cref="DHAssaultFaction.Expedition"/> (каталог <c>DHSupplyExpedition</c>, древо, пополнение разделов).
/// </summary>
public sealed partial class DHExpeditionPointsSystem : EntitySystem
{
    [Dependency] private DHCommandPointsSystem _commandPoints = default!;

    public void Sync(Entity<DHExpeditionPointsComponent> ent)
    {
        ent.Comp.Points = _commandPoints.Points(DHAssaultFaction.Expedition);
        Dirty(ent);
    }

    public bool TrySpend(Entity<DHExpeditionPointsComponent> ent, int cost)
    {
        if (!_commandPoints.TrySpend(DHAssaultFaction.Expedition, cost))
            return false;

        Sync(ent);
        return true;
    }

    public void Award(Entity<DHExpeditionPointsComponent> ent, int amount)
    {
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount));

        _commandPoints.Add(DHAssaultFaction.Expedition, amount);
        Sync(ent);
    }

    /// <summary>Принудительно выставить баланс (тесты / админ).</summary>
    public void Set(Entity<DHExpeditionPointsComponent> ent, int points)
    {
        if (points < 0)
            throw new ArgumentOutOfRangeException(nameof(points));

        _commandPoints.Set(DHAssaultFaction.Expedition, points);
        Sync(ent);
    }
}
