using Content.Client.Items;
using Content.Shared._DarkestHour.Clothing.ModularArmor;

namespace Content.Client._DarkestHour.Clothing;

/// <summary>
/// Wires vest plates and modular armour modules into the held-item status strip (integrity %).
/// </summary>
public sealed class DHArmorIntegrityItemStatusSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        Subs.ItemStatus<DHArmorPlateComponent>(ent =>
            new DHArmorIntegrityStatusControl(ent.Owner, EntityManager));
        Subs.ItemStatus<DHArmorModuleComponent>(ent =>
            new DHArmorIntegrityStatusControl(ent.Owner, EntityManager));
    }
}
