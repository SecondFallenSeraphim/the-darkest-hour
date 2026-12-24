using Content.Client.Graphics;
using Content.Shared._DarkestHour.CCVar;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._DarkestHour.Rendering;

/// <summary>
/// Soft dark contact rim on living characters. Not neon / bloom — a muted shade edge
/// so silhouettes read cleanly under softer AO.
/// </summary>
public sealed partial class DHSoftCharacterRimSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly ProtoId<ShaderPrototype> ShaderProto = "DHSoftCharacterRim";
    // Clarity look: denser dark contact rim (still muted, not neon).
    private static readonly Color RimColor = Color.FromHex("#080E166F");

    private readonly Dictionary<EntityUid, ShaderInstance> _shaders = new();
    private readonly HashSet<EntityUid> _seen = new();
    private readonly List<EntityUid> _stale = new();
    private bool _enabled = true;

    public override void Initialize()
    {
        base.Initialize();
        _cfg.OnValueChanged(DHCVars.SoftCharacterRim, OnEnabledChanged, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _cfg.UnsubValueChanged(DHCVars.SoftCharacterRim, OnEnabledChanged);

        foreach (var (uid, shader) in _shaders)
        {
            RemoveRim(uid);
            shader.Dispose();
        }

        _shaders.Clear();
    }

    private void OnEnabledChanged(bool enabled)
    {
        _enabled = enabled;
        if (enabled)
            return;

        foreach (var (uid, shader) in _shaders)
        {
            RemoveRim(uid);
            shader.Dispose();
        }

        _shaders.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (!_enabled)
            return;

        _seen.Clear();

        var query = EntityQueryEnumerator<MobStateComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var mob, out var sprite))
        {
            if (mob.CurrentState == MobState.Dead)
                continue;

            if (sprite.ContainerOccluded || !sprite.Visible)
                continue;

            _seen.Add(uid);
            EnsureRim(uid, sprite);
        }

        foreach (var uid in _shaders.Keys)
        {
            if (!_seen.Contains(uid))
                _stale.Add(uid);
        }

        foreach (var uid in _stale)
        {
            RemoveRim(uid);
            if (_shaders.Remove(uid, out var shader))
                shader.Dispose();
        }

        _stale.Clear();
    }

    private void EnsureRim(EntityUid uid, SpriteComponent sprite)
    {
        if (!_shaders.TryGetValue(uid, out var shader))
        {
            shader = _prototypes.Index(ShaderProto).InstanceUnique();
            shader.SetParameter("outline_fullbright", false);
            shader.SetParameter("outline_color", RimColor);
            shader.SetParameter("outline_width", 1f);
            shader.SetParameter("light_boost", 1.5f);
            shader.SetParameter("light_gamma", 0.98f);
            shader.SetParameter("light_whitepoint", 32f);
            _shaders[uid] = shader;
        }

        if (_sprite.HasPostShader((uid, sprite), ContentPostShaderIds.SoftCharacterRim))
            return;

        _sprite.SetPostShader((uid, sprite), new SpriteComponent.PostShaderArgs(
            ContentPostShaderIds.SoftCharacterRim, shader)
        {
            After = ContentPostShaderIds.AfterBaseEffects,
            Before = ContentPostShaderIds.BeforeOutlines,
        });
    }

    private void RemoveRim(EntityUid uid)
    {
        if (!TerminatingOrDeleted(uid) && TryComp<SpriteComponent>(uid, out var sprite))
            _sprite.RemovePostShader((uid, sprite), ContentPostShaderIds.SoftCharacterRim);
    }
}
