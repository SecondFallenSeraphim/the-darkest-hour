using System.Collections.Generic;
using System.Numerics;
using Content.Server.Actions;
using Content.Server.Chat.Managers;
using Content.Server.Mind;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared.Body;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stealth;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._DarkestHour.Rastar;

/// <summary>
/// Растар (решение автора 2026-12-04, claude/distress-signal.md). Покров растёт от ядра и узлов
/// (<see cref="DHRastarSystem.Cover"/>), Сознание строит за очки биомассы (<c>.Mind</c>), споры заражают и превращают
/// людей в Поражённых (<c>.Infection</c>), переработчик поднимает трупы и даёт эволюцию (<c>.Processor</c>).
/// </summary>
public sealed partial class DHRastarSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private GunSystem _guns = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private Content.Shared.Maps.TurfSystem _turf = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedStealthSystem _stealth = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    /// <summary>Такт роста покрова и лечения на нём.</summary>
    private static readonly TimeSpan GrowthTick = TimeSpan.FromSeconds(2);
    private static readonly SoundSpecifier BuildSound = new SoundPathSpecifier("/Audio/Voice/Slime/slime_squish.ogg",
        AudioParams.Default.WithVolume(-7f).WithMaxDistance(8f));
    private static readonly SoundSpecifier ProcessSound = new SoundPathSpecifier("/Audio/Effects/Fluids/splat.ogg",
        AudioParams.Default.WithVolume(-7f).WithMaxDistance(8f));
    /// <summary>
    /// Word of the Mind sting — tgstation aliens.ogg (CC-BY-SA-3.0), bio/lifeform threat, not the vanilla announce beep.
    /// </summary>
    private static readonly SoundSpecifier HiveAnnounceSound = new SoundPathSpecifier("/Audio/Announcements/aliens.ogg");
    private static readonly Color HiveAnnounceColor = Color.FromHex("#8fb35a");

    private TimeSpan _nextGrowth;
    private TimeSpan _nextSecond;

    public override void Initialize()
    {
        base.Initialize();
        InitializeMind();
        InitializeUnlockGrow();
        InitializeInfection();
        InitializeEvolution();
        InitializeSubclasses();
        InitializeHunter();
        InitializeNest();
        InitializeVisibility();
        InitializeMindSupport();
        InitializeGasWallsMindChat();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        UpdateMind(frameTime, now);

        if (now >= _nextSecond)
        {
            _nextSecond = now + TimeSpan.FromSeconds(1);
            UpdateInfection(now);
            UpdateSporeGasExposure();
            UpdateSporangia(now);
            UpdateProcessors(now);
            UpdateEvolutionMenus();
            UpdateBuildMenus();
            UpdatePersonalBiomass();
            ExpirePheromones(now);
            ExpireBreaches(now);
            ExpirePounces(now);
            UpdateHunterHide();
        }

        if (now >= _nextGrowth)
        {
            _nextGrowth = now + GrowthTick;
            UpdateCover();
        }

        if (now >= _nextWallGrowth)
        {
            _nextWallGrowth = now + WallGrowthTick;
            UpdateWallGrowths();
        }
    }

    /// <summary>Сообщение всем телам Растара и Сознанию (общий разум).</summary>
    public void Broadcast(string message, PopupType type = PopupType.Medium)
    {
        var query = EntityQueryEnumerator<DHRastarComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!HasComp<ActorComponent>(uid))
                continue;

            _popup.PopupEntity(message, uid, uid, type);
        }
    }

    /// <summary>
    /// Word of the Mind broadcast to possessed Rastar only: popup, biomass-styled chat wrap,
    /// bio-threat sound, and on-screen announce. Does not use vanilla station announce chrome.
    /// </summary>
    public void AnnounceHive(string message, PopupType popup = PopupType.LargeCaution, SoundSpecifier? sound = null,
        Color? color = null, bool onScreen = true)
    {
        Broadcast(message, popup);

        var sessions = new HashSet<ICommonSession>();
        var query = EntityQueryEnumerator<DHRastarComponent, ActorComponent>();
        while (query.MoveNext(out _, out _, out var actor))
            sessions.Add(actor.PlayerSession);

        if (sessions.Count == 0)
            return;

        var filter = Filter.Empty().AddPlayers(sessions);
        var announceColor = color ?? HiveAnnounceColor;
        var sender = Loc.GetString("dh-rastar-announce-sender");
        var wrapped = Loc.GetString("dh-rastar-announce-wrap",
            ("sender", FormattedMessage.EscapeText(sender)),
            ("message", FormattedMessage.EscapeText(message)));
        _chat.ChatMessageToManyFiltered(filter, ChatChannel.Radio, message, wrapped, EntityUid.Invalid, false, true,
            announceColor);
        _audio.PlayGlobal(sound ?? HiveAnnounceSound, filter, true, AudioParams.Default.WithVolume(-2f));

        if (onScreen)
        {
            RaiseNetworkEvent(
                new Content.Shared._DarkestHour.Overwatch.DHScreenAnnouncementEvent(sender, message, announceColor),
                filter);
        }
    }

    /// <summary>Единственное Сознание раунда (если есть).</summary>
    public Entity<DHRastarMindComponent>? GetMind()
    {
        var query = EntityQueryEnumerator<DHRastarMindComponent>();
        while (query.MoveNext(out var uid, out var mind))
        {
            return (uid, mind);
        }

        return null;
    }

    /// <summary>Клетка сетки под точкой.</summary>
    private bool TryTile(EntityCoordinates coords, out Entity<MapGridComponent> grid, out Vector2i tile)
    {
        grid = default;
        tile = default;
        if (_transform.GetGrid(coords) is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return false;

        grid = (gridUid, gridComp);
        tile = _map.TileIndicesFor(gridUid, gridComp, coords);
        return true;
    }

    private bool HasCover(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (HasComp<DHRastarCoverComponent>(ent.Value))
                return true;
        }

        return false;
    }

    public bool OnCover(EntityUid uid)
    {
        return TryTile(Transform(uid).Coordinates, out var grid, out var tile) && HasCover(grid, tile);
    }
}
