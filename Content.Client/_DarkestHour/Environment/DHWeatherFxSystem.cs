using System.Numerics;
using Content.Client.Weather;
using Content.Shared._DarkestHour.CCVar;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Parallax;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Weather;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._DarkestHour.Environment;

/// <summary>
/// Decorative rain, fog and wet surfaces tied to the active map weather.
/// Replaces the flat rain sprite; does not add a second rain layer.
/// Drawn below FOV so precipitation cannot reveal hidden tiles.
/// </summary>
public sealed partial class DHWeatherFxSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    private DHWeatherFxOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new DHWeatherFxOverlay();
        _overlays.AddOverlay(_overlay);
        _cfg.OnValueChanged(DHCVars.WeatherFx, OnFxChanged, true);
        _cfg.OnValueChanged(DHCVars.WeatherFxRain, OnRainChanged, true);
        _cfg.OnValueChanged(DHCVars.WeatherFxFog, OnFogChanged, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _cfg.UnsubValueChanged(DHCVars.WeatherFx, OnFxChanged);
        _cfg.UnsubValueChanged(DHCVars.WeatherFxRain, OnRainChanged);
        _cfg.UnsubValueChanged(DHCVars.WeatherFxFog, OnFogChanged);
        _overlays.RemoveOverlay(_overlay);
    }

    private void OnFxChanged(bool enabled) => _overlay.Enabled = enabled;
    private void OnRainChanged(float value) => _overlay.RainScale = value;
    private void OnFogChanged(float value) => _overlay.FogScale = value;
}

public sealed partial class DHWeatherFxOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> UnshadedShader = "unshaded";

    private static readonly HashSet<string> SpaceParallax = new(StringComparer.Ordinal)
    {
        "Default",
        "FastSpace",
        "DHRiftSpace",
    };

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public bool Enabled = true;
    public float RainScale = 1f;
    public float FogScale = 1f;

    private readonly SharedMapSystem _map;
    private readonly SharedTransformSystem _xform;
    private readonly SharedRoofSystem _roof;
    private readonly WeatherSystem _weather;
    private readonly StatusEffectsSystem _status;
    private readonly TurfSystem _turf;
    private readonly EntityLookupSystem _lookup;

    private List<Entity<MapGridComponent>> _grids = new();

    public DHWeatherFxOverlay()
    {
        IoCManager.InjectDependencies(this);
        _map = _entities.System<SharedMapSystem>();
        _xform = _entities.System<SharedTransformSystem>();
        _roof = _entities.System<SharedRoofSystem>();
        _weather = _entities.System<WeatherSystem>();
        _status = _entities.System<StatusEffectsSystem>();
        _turf = _entities.System<TurfSystem>();
        _lookup = _entities.System<EntityLookupSystem>();
        ZIndex = 2;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (!Enabled || args.Viewport.Eye == null)
            return false;

        var mapUid = ResolveMapUid(args);
        if (IsVoidBlackMap(mapUid))
            return false;

        return TryGetRainFog(mapUid, out _, out _);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!TryGetRainFog(ResolveMapUid(args), out var rain, out var fog))
            return;

        rain *= Math.Clamp(RainScale, 0f, 2f);
        fog *= Math.Clamp(FogScale, 0f, 2f);

        var wet = Math.Clamp(Math.Max(rain, fog), 0f, 1f);
        if (fog > 0.01f)
            DrawFog(args, fog);

        if (wet > 0.01f)
            DrawWetSurfaces(args, wet);

        if (rain > 0.01f)
            DrawRain(args, rain);
    }

    private EntityUid ResolveMapUid(in OverlayDrawArgs args)
    {
        if (args.MapUid != EntityUid.Invalid && _entities.EntityExists(args.MapUid))
            return args.MapUid;

        return _map.GetMapOrInvalid(args.MapId);
    }

    private bool IsVoidBlackMap(EntityUid mapUid)
    {
        return _entities.TryGetComponent(mapUid, out ParallaxComponent? parallax) &&
               SpaceParallax.Contains(parallax.Parallax);
    }

    private bool TryGetRainFog(EntityUid mapUid, out float rain, out float fog)
    {
        rain = 0f;
        fog = 0f;

        if (!_status.TryEffectsWithComp<WeatherStatusEffectComponent>(mapUid, out var effects))
            return false;

        foreach (var (uid, _, status) in effects)
        {
            var proto = _entities.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
            if (proto == null || !IsRainWeather(proto))
                continue;

            var percent = _weather.GetWeatherPercent((uid, status));
            if (proto.Contains("Downpour", StringComparison.Ordinal) || proto == "WeatherStorm")
            {
                rain = Math.Max(rain, percent);
                fog = Math.Max(fog, percent);
            }
            else
            {
                rain = Math.Max(rain, percent);
                fog = Math.Max(fog, percent * 0.45f);
            }
        }

        return rain > 0.01f || fog > 0.01f;
    }

    public static bool IsRainWeather(string proto)
    {
        return proto.Contains("Rain", StringComparison.Ordinal) ||
               proto.Contains("Downpour", StringComparison.Ordinal) ||
               proto == "WeatherStorm";
    }

    private void DrawWetSurfaces(in OverlayDrawArgs args, float wet)
    {
        var handle = args.WorldHandle;
        handle.UseShader(_prototypes.Index(UnshadedShader).Instance());
        _grids.Clear();
        _map.FindGridsIntersecting(args.MapId, args.WorldAABB, ref _grids, approx: true, includeMap: true);

        foreach (var grid in _grids)
        {
            _entities.TryGetComponent(grid.Owner, out RoofComponent? roofComp);
            handle.SetTransform(_xform.GetWorldMatrix(grid.Owner));
            var tiles = _map.GetTilesIntersecting(grid.Owner, grid.Comp, args.WorldBounds);
            Entity<MapGridComponent?, RoofComponent?> weatherGrid = (grid.Owner, grid.Comp, roofComp);

            while (tiles.MoveNext(out var tile))
            {
                if (_turf.IsSpace(tile))
                    continue;

                var roofed = roofComp != null &&
                             _roof.IsRooved((grid.Owner, grid.Comp, roofComp), tile.GridIndices);
                var open = _weather.CanWeatherAffect(weatherGrid, tile);

                // Intact roof: rain never reaches the floor. Roof skin still darkens when wet.
                if (!open && !roofed)
                    continue;

                var bounds = _lookup.GetLocalBounds(tile, grid.Comp.TileSize);
                if (open)
                {
                    handle.DrawRect(bounds, new Color(0.02f, 0.04f, 0.08f, 0.40f * wet));
                    handle.DrawRect(bounds, new Color(0.62f, 0.74f, 0.86f, 0.07f * wet));
                }
                else
                {
                    handle.DrawRect(bounds, new Color(0.03f, 0.05f, 0.09f, 0.22f * wet));
                    handle.DrawRect(bounds, new Color(0.64f, 0.76f, 0.88f, 0.09f * wet));
                }
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    private void DrawFog(in OverlayDrawArgs args, float fog)
    {
        var handle = args.WorldHandle;
        handle.UseShader(_prototypes.Index(UnshadedShader).Instance());
        _grids.Clear();
        _map.FindGridsIntersecting(args.MapId, args.WorldAABB, ref _grids, approx: true, includeMap: true);

        foreach (var grid in _grids)
        {
            _entities.TryGetComponent(grid.Owner, out RoofComponent? roofComp);
            handle.SetTransform(_xform.GetWorldMatrix(grid.Owner));
            var tiles = _map.GetTilesIntersecting(grid.Owner, grid.Comp, args.WorldBounds);
            Entity<MapGridComponent?, RoofComponent?> weatherGrid = (grid.Owner, grid.Comp, roofComp);

            while (tiles.MoveNext(out var tile))
            {
                if (_turf.IsSpace(tile))
                    continue;

                var open = _weather.CanWeatherAffect(weatherGrid, tile);
                var roofed = roofComp != null &&
                             _roof.IsRooved((grid.Owner, grid.Comp, roofComp), tile.GridIndices);

                // Outdoor haze is denser. Roof skin keeps a thin veil. Interiors stay clear.
                var alpha = open ? 0.34f * fog : roofed ? 0.08f * fog : 0f;
                if (alpha <= 0.01f)
                    continue;

                var bounds = _lookup.GetLocalBounds(tile, grid.Comp.TileSize);
                handle.DrawRect(bounds, new Color(0.46f, 0.51f, 0.58f, alpha));
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    private void DrawRain(in OverlayDrawArgs args, float rain)
    {
        var handle = args.WorldHandle;
        handle.UseShader(_prototypes.Index(UnshadedShader).Instance());
        _grids.Clear();
        _map.FindGridsIntersecting(args.MapId, args.WorldAABB, ref _grids, approx: true, includeMap: true);

        var time = (float) _timing.RealTime.TotalSeconds;
        var wind = new Vector2(0.55f, -0.12f);

        foreach (var grid in _grids)
        {
            _entities.TryGetComponent(grid.Owner, out RoofComponent? roofComp);
            handle.SetTransform(_xform.GetWorldMatrix(grid.Owner));
            var tiles = _map.GetTilesIntersecting(grid.Owner, grid.Comp, args.WorldBounds);
            Entity<MapGridComponent?, RoofComponent?> weatherGrid = (grid.Owner, grid.Comp, roofComp);

            while (tiles.MoveNext(out var tile))
            {
                if (_turf.IsSpace(tile) || !_weather.CanWeatherAffect(weatherGrid, tile))
                    continue;

                var bounds = _lookup.GetLocalBounds(tile, grid.Comp.TileSize);
                DrawTileRain(handle, bounds, tile.GridIndices, time, rain, wind);
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    private static void DrawTileRain(
        DrawingHandleWorld handle,
        Box2 bounds,
        Vector2i tile,
        float time,
        float rain,
        Vector2 wind)
    {
        DrawTileRainDrop(handle, bounds, tile, time, rain, wind, salt: 0.17f, length: 0.42f, alpha: 0.46f, skip: 0.22f);
        DrawTileRainDrop(handle, bounds, tile, time * 1.12f, rain, wind, salt: 0.73f, length: 0.55f, alpha: 0.62f, skip: 0.58f);
    }

    private static void DrawTileRainDrop(
        DrawingHandleWorld handle,
        Box2 bounds,
        Vector2i tile,
        float time,
        float rain,
        Vector2 wind,
        float salt,
        float length,
        float alpha,
        float skip)
    {
        var hash = Hash(tile.X + salt, tile.Y - salt);
        if (hash < skip)
            return;

        var fall = new Vector2(0.16f, -1f) + wind * 0.2f;
        fall = fall.Normalized() * Math.Min(length, bounds.Height * 0.55f);
        var drop = (time * (1.5f + hash) + hash * 2.7f) % 1f;
        var inset = 0.16f;
        var x = bounds.Left + inset + (bounds.Width - inset * 2f) * (0.2f + hash * 0.6f);
        var y = bounds.Top - inset - drop * Math.Max(0.05f, bounds.Height - inset * 2f - MathF.Abs(fall.Y));
        var start = new Vector2(x, y);
        var end = start + fall;

        // Keep the whole streak inside the open tile so rain cannot leak onto a roofed neighbour.
        start.X = Math.Clamp(start.X, bounds.Left + inset, bounds.Right - inset);
        end.X = Math.Clamp(end.X, bounds.Left + inset, bounds.Right - inset);
        start.Y = Math.Clamp(start.Y, bounds.Bottom + inset, bounds.Top - inset);
        end.Y = Math.Clamp(end.Y, bounds.Bottom + inset, bounds.Top - inset);

        var delta = end - start;
        var len = delta.Length();
        if (len < 0.08f)
            return;

        var mid = (start + end) * 0.5f;
        var angle = new Angle(MathF.Atan2(delta.Y, delta.X));
        var box = Box2.FromDimensions(mid - new Vector2(len * 0.5f, 0.025f), new Vector2(len, 0.05f));
        handle.DrawRect(new Box2Rotated(box, angle, mid), new Color(0.78f, 0.86f, 0.95f, alpha * rain));
    }

    private static float Hash(float x, float y)
    {
        var n = MathF.Sin(x * 127.1f + y * 311.7f) * 43758.5453f;
        return n - MathF.Floor(n);
    }
}
