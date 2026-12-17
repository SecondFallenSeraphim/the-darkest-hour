using System.Diagnostics.CodeAnalysis;
using Content.Server.Chat.Systems;
using Content.Shared._DarkestHour.Medical.Blood;
using Content.Shared._DarkestHour.Medical.IV;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Medical.IV;

/// <summary>DarkestHour: переливание через капельницу и пакеты крови (порт RMC-14 IVDripSystem + CM-SS13 ABO).</summary>
public sealed partial class DHIVDripSystem : SharedDHIVDripSystem
{
    private static readonly ProtoId<ReagentPrototype> BloodReagent = "Blood";
    private static readonly ProtoId<DamageTypePrototype> Poison = "Poison";

    [Dependency] private readonly BloodstreamSystem _bloodstream = default!;
    [Dependency] private readonly DHBloodTypeSystem _bloodType = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly ItemSlotsSystem _itemSlots = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    /// <summary>Не спамить popup гемолиза на каждом тике переливания.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _rejectPopupAt = new();

    private bool TryGetBloodstream(EntityUid attachedTo,
        [NotNullWhen(true)] out Entity<SolutionComponent>? solEnt,
        [NotNullWhen(true)] out Solution? solution)
    {
        solEnt = default;
        solution = default;
        return TryComp(attachedTo, out BloodstreamComponent? stream) &&
               _solutionContainer.TryGetSolution(attachedTo, stream.BloodSolutionName, out solEnt, out solution);
    }

    protected override void DoRip(DamageSpecifier? damage, EntityUid attached, EntityUid? user,
        ProtoId<EmotePrototype> ripEmote, bool predict)
    {
        base.DoRip(damage, attached, user, ripEmote, predict);
        _chat.TryEmoteWithoutChat(attached, ripEmote);
    }

    /// <summary>
    /// Перелить порцию. Кровь (Blood) идёт через матрицу ABO+Rh (CM <c>inject_blood</c>):
    /// совместимо → <see cref="BloodstreamSystem.TryModifyBloodLevel"/>; иначе Poison ×0.5, без объёма.
    /// Прочие реагенты — как раньше, в кровоток.
    /// </summary>
    private void Transfer(EntityUid pack, DHBloodPackComponent packComp, EntityUid attachedTo, bool injecting,
        FixedPoint2 amount)
    {
        if (!_solutionContainer.TryGetSolution(pack, packComp.Solution, out var packSolEnt, out var packSol) ||
            !TryGetBloodstream(attachedTo, out var streamSolEnt, out var streamSol))
        {
            return;
        }

        if (injecting)
        {
            if (streamSol.Volume >= streamSol.MaxVolume)
                return;

            var remaining = amount;
            var bloodQty = packSol.GetTotalPrototypeQuantity(BloodReagent);
            var bloodTransfer = FixedPoint2.Min(remaining, bloodQty);

            if (bloodTransfer > 0)
            {
                _solutionContainer.RemoveReagent(packSolEnt.Value, BloodReagent, bloodTransfer);
                remaining -= bloodTransfer;

                var donorType = packComp.BloodType;
                var recipientType = _bloodType.GetBloodType(attachedTo);

                if (DHBloodTypes.CanReceive(recipientType, donorType))
                {
                    // Свой DNA / эталонный Blood — без Poison 0.2 от чужой метки.
                    _bloodstream.TryModifyBloodLevel(attachedTo, bloodTransfer);
                }
                else
                {
                    ApplyHemolyticReaction(attachedTo, bloodTransfer);
                }
            }

            if (remaining > 0 && packSol.Volume > 0)
            {
                // Физраствор / лекарства — без ABO-гейта.
                if (packComp.TransferableReagents.Length == 0)
                {
                    _solutionContainer.TryTransferSolution(streamSolEnt.Value, packSol, remaining);
                }
                else
                {
                    var excluded = packSol.SplitSolutionWithout(packSol.MaxVolume, packComp.TransferableReagents);
                    _solutionContainer.TryTransferSolution(streamSolEnt.Value, packSol, remaining);
                    _solutionContainer.TryAddSolution(packSolEnt.Value, excluded);
                }
            }

            Dirty(packSolEnt.Value);
        }
        else if (packSol.Volume < packSol.MaxVolume)
        {
            var beforeBlood = packSol.GetTotalPrototypeQuantity(BloodReagent);
            _solutionContainer.TryTransferSolution(packSolEnt.Value, streamSol, amount);
            Dirty(streamSolEnt.Value);

            // Забор: метка группы с донора (как CM get_blood_data).
            StampDrawnBloodType(pack, packComp, attachedTo, beforeBlood);
        }
    }

    private void StampDrawnBloodType(EntityUid pack, DHBloodPackComponent packComp, EntityUid donor,
        FixedPoint2 bloodBefore)
    {
        if (!_solutionContainer.TryGetSolution(pack, packComp.Solution, out _, out var packSol))
            return;

        var bloodAfter = packSol.GetTotalPrototypeQuantity(BloodReagent);
        if (bloodAfter <= bloodBefore)
            return;

        var donorType = _bloodType.GetBloodType(donor);
        if (string.IsNullOrEmpty(donorType))
            return;

        if (bloodBefore <= FixedPoint2.Zero || string.IsNullOrEmpty(packComp.BloodType))
        {
            packComp.BloodType = donorType;
            Dirty(pack, packComp);
            return;
        }

        // Смесь разных групп — снимаем метку (CM untyped → объём, без токсина по матрице).
        if (packComp.BloodType != donorType)
        {
            packComp.BloodType = string.Empty;
            Dirty(pack, packComp);
        }
    }

    private void ApplyHemolyticReaction(EntityUid patient, FixedPoint2 bloodAmount)
    {
        var poison = bloodAmount.Float() * DHBloodTypes.IncompatiblePoisonPerUnit;
        if (poison <= 0f)
            return;

        var spec = new DamageSpecifier();
        spec.DamageDict[Poison] = FixedPoint2.New(poison);
        _damageable.TryChangeDamage(patient, spec, ignoreResistances: true, interruptsDoAfters: false);

        var now = _timing.CurTime;
        if (_rejectPopupAt.TryGetValue(patient, out var next) && now < next)
            return;

        _rejectPopupAt[patient] = now + TimeSpan.FromSeconds(8);
        _popup.PopupEntity(Loc.GetString("dh-blood-transfusion-reject"), patient, patient, PopupType.SmallCaution);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var time = _timing.CurTime;
        var ivs = EntityQueryEnumerator<DHIVDripComponent>();
        while (ivs.MoveNext(out var ivId, out var ivComp))
        {
            if (ivComp.AttachedTo is not { } attachedTo)
                continue;

            if (!Exists(attachedTo) || !InRange(ivId, attachedTo, ivComp.Range))
            {
                DetachIV((ivId, ivComp), null, Exists(attachedTo), false);
                continue;
            }

            if (time < ivComp.TransferAt)
                continue;

            ivComp.TransferAt = time + ivComp.TransferDelay;

            if (_itemSlots.GetItemOrNull(ivId, ivComp.Slot) is not { } pack ||
                !TryComp(pack, out DHBloodPackComponent? packComp))
            {
                continue;
            }

            Transfer(pack, packComp, attachedTo, ivComp.Injecting, ivComp.TransferAmount);
            Dirty(ivId, ivComp);
            UpdateIVVisuals((ivId, ivComp));
            UpdatePackVisuals((pack, packComp));
        }

        var packs = EntityQueryEnumerator<DHBloodPackComponent>();
        while (packs.MoveNext(out var packId, out var packComp))
        {
            if (packComp.AttachedTo is not { } attachedTo)
                continue;

            if (!Exists(attachedTo) || !InRange(packId, attachedTo, packComp.Range))
            {
                DetachPack((packId, packComp), null, Exists(attachedTo), false);
                continue;
            }

            if (time < packComp.TransferAt)
                continue;

            packComp.TransferAt = time + packComp.TransferDelay;
            Transfer(packId, packComp, attachedTo, packComp.Injecting, packComp.TransferAmount);
            Dirty(packId, packComp);
            UpdatePackVisuals((packId, packComp));
        }
    }
}
