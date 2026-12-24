using System.Numerics;
using Content.Server._DarkestHour.Levels;
using Content.Server.Administration;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Clothing.Systems;
using Content.Shared.Administration;
using Content.Shared.Atmos;
using Content.Shared.Doors.Systems;
using Content.Shared.Gravity;
using Content.Shared.Light.Components;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Server._DarkestHour.Rendering;

/// <summary>
/// Isolated, opt-in graphics fixture. Doesn't move any existing player: use setmind on a test server.
/// Controls refer to the last generated rig; map IDs are printed for cleanup with rmmap.
/// </summary>
[AdminCommand(AdminFlags.Debug)]
public sealed partial class DHHangarCommand : LocalizedEntityCommands
{
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private DHZTransitSystem _levels = default!;
    [Dependency] private OutfitSystem _outfit = default!;

    private readonly List<EntityUid> _gates = new();
    private readonly List<EntityUid> _mains = new();
    private EntityUid _soldier;
    private EntityUid _upperGrid;
    private EntityUid _lowerGrid;
    private MapId _deck;
    private Color _ambient;

    public override string Command => "dhhangar";
    public override string Description => "Create an isolated TDH hangar lighting and sprite comparison.";
    public override string Help => "dhhangar a|b|c|d|open|close|blackout|power|rotate|reset";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        const string path = "/Textures/Tiles/_DarkestHour/hangar_steel";
        if (args.Length != 1 || !_resources.ContentFileExists(new ResPath(path + ".png")))
        {
            shell.WriteError($"{Help} (requires the Hangar pilot pack)");
            return;
        }

        var mode = args[0].ToLowerInvariant();
        if (mode is "a" or "b" or "c" or "d")
        {
            if (mode != "a" && !_resources.ContentFileExists(new ResPath(path + (mode == "c" ? ".128.png" : ".64.png"))))
            {
                shell.WriteError("Mount only the matching pack: 64 for B/D, 128 for C.");
                return;
            }

            Build(shell, mode);
            return;
        }

        if (!EntityManager.EntityExists(_upperGrid) || !EntityManager.EntityExists(_lowerGrid))
        {
            shell.WriteError(Help);
            return;
        }

        switch (mode)
        {
            case "open":
            case "close":
                foreach (var door in _gates)
                {
                    if (!EntityManager.EntityExists(door))
                        continue;
                    if (mode == "open")
                        _doors.StartOpening(door);
                    else
                        _doors.StartClosing(door);
                }
                break;
            case "blackout":
            case "power":
                var on = mode == "power";
                _map.SetAmbientLight(_deck, on ? _ambient : Color.FromHex("#101725"));
                foreach (var lamp in _mains)
                {
                    if (EntityManager.EntityExists(lamp))
                        _light.SetEnabled(lamp, on);
                }
                if (EntityManager.EntityExists(_soldier))
                    _light.SetEnabled(_soldier, !on);
                break;
            case "rotate":
            case "reset":
                var angle = Angle.FromDegrees(mode == "rotate" ? 27 : 0);
                _transform.SetLocalRotation(_upperGrid, angle);
                _transform.SetLocalRotation(_lowerGrid, angle);
                break;
            default:
                shell.WriteError(Help);
                break;
        }
    }

    private void Build(IConsoleShell shell, string mode)
    {
        var hd = mode != "a";
        var dawn = mode == "d";
        var baseMap = _map.CreateMap(out var lower);
        var gravity = EntityManager.EnsureComponent<GravityComponent>(baseMap);
        gravity.Enabled = gravity.Inherent = true;
        EntityManager.Dirty(baseMap, gravity);
        var moles = new float[Atmospherics.AdjustedNumberOfGases];
        moles[(int) Gas.Oxygen] = Atmospherics.OxygenMolesStandard;
        moles[(int) Gas.Nitrogen] = Atmospherics.NitrogenMolesStandard;
        _atmosphere.SetMapAtmosphere(baseMap, false, new GasMixture(moles, Atmospherics.T20C));
        _map.SetAmbientLight(lower, Color.FromHex("#8295AE"));
        if (_levels.CreateEmptyLevel(baseMap, 1, out var error) is not { } upper)
        {
            _map.DeleteMap(lower);
            shell.WriteError($"Failed to create upper deck: {error}");
            return;
        }

        _gates.Clear();
        _mains.Clear();
        _deck = EntityManager.GetComponent<MapComponent>(upper).MapId;
        _ambient = Color.FromHex(dawn ? "#455065" : "#ACB4BE");
        _map.SetAmbientLight(_deck, _ambient);
        var ground = _map.CreateGridEntity(lower);
        var deck = _map.CreateGridEntity(_deck);
        // ShuttleSystem gives new grids a black ImplicitRoof. Let the controlled map fill
        // reach both decks instead, including the 2x3 opening and the blackout transition.
        EntityManager.RemoveComponent<ImplicitRoofComponent>(ground.Owner);
        EntityManager.RemoveComponent<ImplicitRoofComponent>(deck.Owner);
        _upperGrid = deck.Owner;
        _lowerGrid = ground.Owner;
        var top = new List<(Vector2i, Tile)>();
        var bottom = new List<(Vector2i, Tile)>();
        for (var y = -6; y <= 6; y++)
        for (var x = -10; x <= 9; x++)
        {
            var index = new Vector2i(x, y);
            bottom.Add((index, new Tile(_tiles["FloorShuttleBlue"].TileId)));
            if (x is 5 or 6 && y is >= -2 and <= 0)
                continue;

            var id = y is -4 or 3 || x is -5 or 4 ? "FloorReinforced" : "FloorDark";
            byte variant = 0;
            if (x is >= -4 and < 4 && y is >= -3 and < 3)
            {
                if (hd)
                {
                    id = x < 2 ? "DHHangarSteel" : "DHHangarConcrete";
                    variant = (byte) (x switch
                    {
                        -2 => 1, 1 => 2, -1 or 0 => 3,
                        2 => y == 1 ? 2 : 1,
                        3 => y == 1 ? 3 : 0,
                        _ => 0,
                    });
                }
                else
                    id = x >= 2 ? "FloorConcrete" : x is -1 or 0 ? "FloorReinforced" : "FloorSteel";
            }
            top.Add((index, new Tile(_tiles[id].TileId, variant: variant)));
        }

        _map.SetTiles(ground.Owner, ground.Comp, bottom);
        _map.SetTiles(deck.Owner, deck.Comp, top);
        EntityUid Place(string id, float x, float y) =>
            EntityManager.SpawnAttachedTo(id, new EntityCoordinates(deck.Owner, new Vector2(x, y)));

        for (var x = -10; x <= 9; x++)
        {
            Place("WallShuttle", x + .5f, -5.5f);
            if (x is -1 or 0)
                _gates.Add(Place(hd ? "DHBayGateOpen" : "BlastDoorOpen", x + .5f, 3.5f));
            else if (x is -2 or 1)
                Place(hd ? "DHBayGate" : "BlastDoor", x + .5f, 3.5f);
            else
                Place("WallShuttle", x + .5f, 3.5f);
        }

        for (var y = -5; y < 3; y++)
        {
            Place("WallShuttle", -9.5f, y + .5f);
            Place("WallShuttle", 9.5f, y + .5f);
        }

        Place("DHZLadder", 4.5f, -1.5f);
        EntityManager.SpawnAttachedTo("DHZLadder", new EntityCoordinates(ground.Owner, 4.5f, -1.5f));
        EntityManager.SpawnAttachedTo("AirCanister", new EntityCoordinates(ground.Owner, 5.5f, -.5f));
        Place("Railing", 5.5f, -2.5f);
        Place("Railing", 6.5f, -2.5f);
        Place("ClosetTool", -7.5f, 2.5f);
        Place("WeldingFuelTank", -6.5f, 2.5f);
        Place("Rack", -5.5f, 2.5f);
        Place("TableReinforced", 4.5f, 2.5f);
        Place("ToolboxMechanical", 4.5f, 2.5f);
        Place("AirCanister", 5.5f, 2.5f);
        Place(hd ? "DHBayRover" : "DHBayRoverV1", -2.8f, .45f);
        Place(hd ? "DHBayLamp" : "DHBayLampV1", 3.5f, 2.5f);
        var crate = hd ? "DHBayCase" : "DHBayCaseV1";
        Place(crate, 2.5f, -.5f);
        Place(crate, 3.5f, -.5f);
        Place(crate, -3.5f, -2.5f);
        Place(crate, -5.5f, -2.5f);
        Place(crate, -5.5f, -1.5f);

        _mains.Add(Place(dawn ? "DHBayKey" : "DHBayCeiling", -.5f, 4.5f));
        _mains.Add(Place(dawn ? "DHBayWork" : "DHBayCeiling", 3.5f, 2.5f));
        Place("DHBayExit", -5.5f, .5f);
        Place("DHBayExit", 5.5f, -3.5f);
        _soldier = Place("DHBayMarine", .5f, -.5f);
        _outfit.SetOutfit(_soldier, hd ? "DHBayKit" : "DHBayKitV1");
        shell.WriteLine($"Hangar {mode}: maps {_deck}/{lower}, grid {EntityManager.GetNetEntity(deck.Owner)}, " +
                        $"setmind {EntityManager.GetNetEntity(_soldier)} <player>");
    }
}
