using Content.Shared._DarkestHour.CCVar;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Gravity;
using Content.Shared.Maps;
using Content.Shared.Parallax;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._DarkestHour.Rendering;

/// <summary>
/// Slight film grain only in open space / rift. Hangar interiors and ground ops stay clean.
/// No bloom / neon — luminance noise only.
/// </summary>
public sealed partial class DHFilmGrainOverlaySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedMapSystem _maps = default!;

    private static readonly HashSet<string> SpaceParallax = new(StringComparer.Ordinal)
    {
        "Default",
        "FastSpace",
        "DHRiftSpace",
    };

    private DHFilmGrainOverlay _overlay = default!;
    private bool _enabled = true;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new DHFilmGrainOverlay();
        _overlays.AddOverlay(_overlay);
        _cfg.OnValueChanged(DHCVars.SpaceFilmGrain, OnEnabledChanged, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _cfg.UnsubValueChanged(DHCVars.SpaceFilmGrain, OnEnabledChanged);
        _overlays.RemoveOverlay(_overlay);
    }

    private void OnEnabledChanged(bool enabled)
    {
        _enabled = enabled;
        if (!enabled)
            _overlay.Strength = 0f;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var target = 0f;
        if (_enabled && _player.LocalEntity is { } local)
            target = ShouldGrain(local) ? 1f : 0f;

        // Ease in/out so stepping onto a space tile doesn't pop the grain.
        var step = frameTime / 0.45f;
        _overlay.Strength += Math.Clamp(target - _overlay.Strength, -step, step);
    }

    private bool ShouldGrain(EntityUid local)
    {
        var xform = Transform(local);
        if (xform.MapUid is not { } mapUid)
            return false;

        // Rift transit: full-screen grain while the jump runs.
        if (xform.GridUid is { } grid && HasComp<DHRiftTransitComponent>(grid))
            return true;

        if (!TryComp<ParallaxComponent>(mapUid, out var parallax) ||
            !SpaceParallax.Contains(parallax.Parallax))
            return false;

        // Open space: off-grid, weightless EVA, or standing on a space tile.
        // Hangar floors / ground ops tiles are non-space → no grain.
        if (xform.GridUid is not { } gridUid)
            return true;

        if (_gravity.IsWeightless(local))
            return true;

        if (!TryComp(gridUid, out MapGridComponent? gridComp))
            return false;

        var tile = _maps.GetTileRef(gridUid, gridComp, xform.Coordinates);
        return _turf.IsSpace(tile);
    }
}

public sealed partial class DHFilmGrainOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> ShaderProto = "DHFilmGrain";

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    /// <summary>0..1 blended strength.</summary>
    public float Strength;

    private readonly ShaderInstance _shader;

    public DHFilmGrainOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _prototypes.Index(ShaderProto).InstanceUnique();
        ZIndex = 8;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (Strength <= 0.01f || ScreenTexture == null)
            return false;

        return _entities.TryGetComponent(_player.LocalEntity, out EyeComponent? eye) &&
               args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        // Clarity: restrained cinematic dust, not CRT snow.
        var intensity = 0.022f + 0.016f * Strength;
        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("intensity", intensity);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }
}
