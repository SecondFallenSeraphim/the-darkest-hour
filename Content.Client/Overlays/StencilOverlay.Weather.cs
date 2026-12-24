using System.Numerics;
using Content.Client._DarkestHour.Environment;
using Content.Shared._DarkestHour.CCVar;
using Content.Shared.Light.Components;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Weather;
using Robust.Client.Graphics;
using Robust.Shared.Utility;

namespace Content.Client.Overlays;

public sealed partial class StencilOverlay
{
    private void DrawWeather(
        in OverlayDrawArgs args,
        HashSet<Entity<WeatherStatusEffectComponent, StatusEffectComponent>> weathers)
    {
        var worldHandle = args.WorldHandle;
        var worldAABB = args.WorldAABB;
        var worldBounds = args.WorldBounds;
        var position = args.Viewport.Eye?.Position.Position ?? Vector2.Zero;

        // Cut out the irrelevant bits via stencil
        // This is why we don't just use parallax; we might want specific tiles to get drawn over
        // particularly for planet maps or stations.
        var stencil = _gridStencil.GetTileStencil(args,
            "weather-blocked",
            "weather-blocked-grid-stencil",
            (grid, tile) =>
            {
                _entManager.TryGetComponent(grid.Owner, out RoofComponent? roofComp);
                // Ignored tiles for stencil.
                return !_weather.CanWeatherAffect((grid.Owner, grid.Comp, roofComp), tile);
            });

        worldHandle.SetTransform(Matrix3x2.Identity);
        worldHandle.UseShader(_protoManager.Index(StencilMask).Instance());
        worldHandle.DrawTextureRect(stencil.Texture, worldBounds);
        var curTime = _timing.RealTime;

        var weatherFx = _cfg.GetCVar(DHCVars.WeatherFx);

        foreach (var (uid, weather, status) in weathers)
        {
            var proto = _entManager.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
            var rain = proto != null && DHWeatherFxOverlay.IsRainWeather(proto);
            var alpha = _weather.GetWeatherPercent((uid, status));
            var spriteSpec = weather.Sprite;
            var scale = 1f;
            var shader = StencilDraw;

            // Same Hybrisa marks, nearest 2x, drawn at half scale so one frame still covers one tile.
            if (weatherFx && rain && weather.Sprite is SpriteSpecifier.Rsi rsi)
            {
                spriteSpec = new SpriteSpecifier.Rsi(Rain64Rsi, rsi.RsiState);
                scale = 0.5f;
                shader = RainDrawShader;
                // Unshaded downpour marks are opaque; keep the street readable at night.
                if (proto!.Contains("Downpour", StringComparison.Ordinal) || proto == "WeatherStorm")
                    alpha = Math.Min(alpha, 0.30f);
            }

            var sprite = _sprite.GetFrame(spriteSpec, curTime);
            worldHandle.UseShader(_protoManager.Index(shader).Instance());
            _parallax.DrawParallax(worldHandle,
                worldAABB,
                sprite,
                curTime,
                position,
                weather.Scrolling ?? Vector2.Zero,
                scale: scale,
                modulate: (weather.Color ?? Color.White).WithAlpha(alpha));
        }

    }
}
