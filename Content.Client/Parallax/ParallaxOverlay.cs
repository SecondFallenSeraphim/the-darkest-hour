using System.Numerics;
using Content.Client._DarkestHour.Levels;
using Content.Client.Light.EntitySystems;
using Content.Client.Parallax.Managers;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Content.Shared.Parallax;
using Content.Shared.Parallax.Biomes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.Parallax;

public sealed partial class ParallaxOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> StencilMask = "StencilMask";
    private static readonly ProtoId<ShaderPrototype> StencilDraw = "StencilDraw";

    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private IParallaxManager _manager = default!;
    private readonly SharedMapSystem _mapSystem;
    private readonly ParallaxSystem _parallax;
    private readonly GridStencilSystem _gridStencil;
    private readonly TurfSystem _turf;

    /// <summary>
    /// During +Z look-through composite: draw parallax only on Space tiles so hangar Empty openings keep
    /// lower floors, while deck Space still shows stars/sky instead of the hull underneath.
    /// </summary>
    private bool _spaceStencilOnly;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    public ParallaxOverlay()
    {
        ZIndex = ParallaxSystem.ParallaxZIndex;
        IoCManager.InjectDependencies(this);
        _mapSystem = _entManager.System<SharedMapSystem>();
        _parallax = _entManager.System<ParallaxSystem>();
        _gridStencil = _entManager.System<GridStencilSystem>();
        _turf = _entManager.System<TurfSystem>();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _spaceStencilOnly = false;

        if (args.MapId == MapId.Nullspace || _entManager.HasComponent<BiomeComponent>(_mapSystem.GetMapOrInvalid(args.MapId)))
            return false;

        // DarkestHour: на +Z/−Z без своего ParallaxComponent космос не рисуем — сквозь пустоту видны нижние
        // уровни. Карты с явным параллаксом (палубы/атмосфера/крыши) рисуют фон; при look-through — только
        // по клеткам Space (см. _spaceStencilOnly), чтобы не закрасить проёмы.
        var mapUid = _mapSystem.GetMapOrInvalid(args.MapId);
        if (_entManager.TryGetComponent<Content.Shared._DarkestHour.Levels.DHZLevelComponent>(mapUid, out var zLevel) &&
            zLevel.Level != 0)
        {
            if (!_entManager.HasComponent<ParallaxComponent>(mapUid))
                return false;

            if (_entManager.System<DHZLevelRenderSystem>().SuppressUpperParallax)
                _spaceStencilOnly = true;
        }

        return true;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace)
            return;

        if (!_configurationManager.GetCVar(CCVars.ParallaxEnabled))
            return;

        var worldHandle = args.WorldHandle;
        var layers = _parallax.GetParallaxLayers(args.MapId);
        if (layers.Length == 0)
            return;

        if (_spaceStencilOnly)
        {
            var stencil = _gridStencil.GetTileStencil(args,
                "dh-z-space-parallax",
                "dh-z-space-parallax-stencil",
                (_, tile) => _turf.IsSpace(tile));

            worldHandle.SetTransform(Matrix3x2.Identity);
            worldHandle.UseShader(_prototypeManager.Index(StencilMask).Instance());
            worldHandle.DrawTextureRect(stencil.Texture, args.WorldBounds);
        }

        var position = args.Viewport.Eye?.Position.Position ?? Vector2.Zero;
        var realTime = (float) _timing.RealTime.TotalSeconds;
        var stencilDraw = _spaceStencilOnly
            ? _prototypeManager.Index(StencilDraw).Instance()
            : null;

        foreach (var layer in layers)
        {
            ShaderInstance? shader;

            if (_spaceStencilOnly)
                shader = stencilDraw;
            else if (!string.IsNullOrEmpty(layer.Config.Shader))
                shader = _prototypeManager.Index<ShaderPrototype>(layer.Config.Shader).Instance();
            else
                shader = null;

            worldHandle.UseShader(shader);
            var tex = layer.Texture;

            // Size of the texture in world units.
            var size = (tex.Size / (float) EyeManager.PixelsPerMeter) * layer.Config.Scale;

            // The "home" position is the effective origin of this layer.
            // Parallax shifting is relative to the home, and shifts away from the home and towards the Eye centre.
            // The effects of this are such that a slowness of 1 anchors the layer to the centre of the screen, while a slowness of 0 anchors the layer to the world.
            // (For values 0.0 to 1.0 this is in effect a lerp, but it's deliberately unclamped.)
            // The ParallaxAnchor adapts the parallax for station positioning and possibly map-specific tweaks.
            var home = layer.Config.WorldHomePosition + _manager.ParallaxAnchor;
            var scrolled = layer.Config.Scrolling * realTime;

            // Origin - start with the parallax shift itself.
            var originBL = (position - home) * layer.Config.Slowness + scrolled;

            // Place at the home.
            originBL += home;

            // Adjust.
            originBL += layer.Config.WorldAdjustPosition;

            // Centre the image.
            originBL -= size / 2;

            if (layer.Config.Tiled)
            {
                // Remove offset so we can floor.
                var flooredBL = args.WorldAABB.BottomLeft - originBL;

                // Floor to background size.
                flooredBL = (flooredBL / size).Floored() * size;

                // Re-offset.
                flooredBL += originBL;

                for (var x = flooredBL.X; x < args.WorldAABB.Right; x += size.X)
                {
                    for (var y = flooredBL.Y; y < args.WorldAABB.Top; y += size.Y)
                    {
                        worldHandle.DrawTextureRect(tex, Box2.FromDimensions(new Vector2(x, y), size));
                    }
                }
            }
            else
            {
                worldHandle.DrawTextureRect(tex, Box2.FromDimensions(originBL, size));
            }
        }

        if (_spaceStencilOnly)
            worldHandle.UseShader(null);
    }
}
