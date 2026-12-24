using System.Numerics;
using Content.Client.Weather;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Parallax;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Weather;
using Content.Shared._DarkestHour.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._DarkestHour.Environment;

/// <summary>
/// Fog, cloud cover and wet surfaces for the active map weather.
/// Rain stays the existing Hybrisa sprite; this overlay does not draw streaks.
/// Drawn below FOV so weather cannot reveal hidden tiles.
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
        _cfg.OnValueChanged(DHCVars.WeatherFxFog, OnFogChanged, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _cfg.UnsubValueChanged(DHCVars.WeatherFx, OnFxChanged);
        _cfg.UnsubValueChanged(DHCVars.WeatherFxFog, OnFogChanged);
        _overlays.RemoveOverlay(_overlay);
    }

    private void OnFxChanged(bool enabled) => _overlay.Enabled = enabled;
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
    [Dependency] private Robust.Shared.Timing.IGameTiming _timing = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public bool Enabled = true;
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

        fog *= Math.Clamp(FogScale, 0f, 2f);
        // Fog builds after the rain: thin haze first, then cloud banks.
        fog = EaseIn(EaseIn(fog));
        var wet = Math.Clamp(Math.Max(rain, fog), 0f, 1f);

        if (fog > 0.01f)
            DrawFog(args, fog);

        if (wet > 0.01f)
            DrawWetSurfaces(args, wet);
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
                fog = Math.Max(fog, percent * 0.34f);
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
                if (!open && !roofed)
                    continue;

                var bounds = _lookup.GetLocalBounds(tile, grid.Comp.TileSize);
                var dark = open ? 0.12f : 0.08f;
                handle.DrawRect(bounds, new Color(0.03f, 0.05f, 0.08f, dark * wet));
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

        var time = (float) _timing.RealTime.TotalSeconds;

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
                if (!open && !roofed)
                    continue;

                // Thin readable haze on every open tile. Cloud banks are drawn on a coarse grid
                // so they stay soft blobs instead of tile-aligned blocks.
                var haze = open ? 0.028f * fog : 0.012f * fog;
                var bounds = _lookup.GetLocalBounds(tile, grid.Comp.TileSize);
                if (haze > 0.006f)
                    handle.DrawRect(bounds, new Color(0.52f, 0.57f, 0.64f, haze));

                if (!open)
                    continue;

                var gx = tile.GridIndices.X;
                var gy = tile.GridIndices.Y;
                // Sparse hashed placement so cloud banks do not sit on a regular lattice.
                if (Hash(gx, gy) > 0.18f)
                    continue;

                var tileSize = grid.Comp.TileSize;
                var offset = new Vector2((Hash(gx + 3.1f, gy - 1.7f) - 0.5f) * tileSize * 2.2f,
                    (Hash(gx - 2.4f, gy + 4.8f) - 0.5f) * tileSize * 2.2f);
                var center = bounds.Center + offset;
                var cloud = CloudNoise(gx, gy, time);
                var detail = CloudNoise(gx + 17, gy - 9, time * 1.35f);
                if (cloud > 0.22f)
                {
                    var bank = (cloud - 0.22f) / 0.78f;
                    var alpha = 0.14f * bank * fog;
                    var radius = tileSize * (2.4f + Hash(gx + 8.2f, gy - 5.5f) * 1.8f);
                    if (alpha > 0.010f)
                    {
                        handle.DrawCircle(center, radius * 1.35f, new Color(0.60f, 0.65f, 0.72f, alpha * 0.28f));
                        handle.DrawCircle(center, radius, new Color(0.64f, 0.69f, 0.76f, alpha * 0.50f));
                        handle.DrawCircle(center, radius * 0.62f, new Color(0.68f, 0.73f, 0.80f, alpha * 0.85f));
                    }
                }

                if (detail > 0.54f)
                {
                    var puff = (detail - 0.54f) / 0.46f;
                    var alpha = 0.06f * puff * fog;
                    if (alpha > 0.010f)
                        handle.DrawCircle(center + new Vector2(tileSize * 0.8f, -tileSize * 0.5f),
                            tileSize * (1.1f + Hash(gx - 6.6f, gy + 2.2f) * 0.7f),
                            new Color(0.70f, 0.74f, 0.80f, alpha));
                }
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    private static float EaseIn(float value)
    {
        value = Math.Clamp(value, 0f, 1f);
        return value * value * (3f - 2f * value);
    }

    private static float CloudNoise(int x, int y, float time)
    {
        var drift = time * 0.035f;
        var n = Smooth(x * 0.09f + drift, y * 0.09f - drift * 0.4f);
        n = n * 0.70f + Smooth(x * 0.21f - drift * 0.6f, y * 0.19f + drift) * 0.30f;
        return Math.Clamp(n, 0f, 1f);
    }

    private static float Smooth(float x, float y)
    {
        var x0 = MathF.Floor(x);
        var y0 = MathF.Floor(y);
        var fx = x - x0;
        var fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        var a = Hash(x0, y0);
        var b = Hash(x0 + 1f, y0);
        var c = Hash(x0, y0 + 1f);
        var d = Hash(x0 + 1f, y0 + 1f);
        return Lerp(Lerp(a, b, fx), Lerp(c, d, fx), fy);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static float Hash(float x, float y)
    {
        var n = MathF.Sin(x * 127.1f + y * 311.7f) * 43758.5453f;
        return n - MathF.Floor(n);
    }
}
