using Content.Shared._DarkestHour.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._DarkestHour.Rendering;

/// <summary>
/// Full-screen midtone clarity grade (Clarity look pack). Parameter-only; no bloom/neon tint.
/// </summary>
public sealed partial class DHWorldGradeOverlaySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    private DHWorldGradeOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new DHWorldGradeOverlay();
        _overlays.AddOverlay(_overlay);
        _cfg.OnValueChanged(DHCVars.WorldGrade, OnEnabledChanged, true);
        _cfg.OnValueChanged(DHCVars.WorldGradeContrast, v => _overlay.Contrast = v, true);
        _cfg.OnValueChanged(DHCVars.WorldGradeMidLift, v => _overlay.MidLift = v, true);
        _cfg.OnValueChanged(DHCVars.WorldGradeBlackPoint, v => _overlay.BlackPoint = v, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _cfg.UnsubValueChanged(DHCVars.WorldGrade, OnEnabledChanged);
        _overlays.RemoveOverlay(_overlay);
    }

    private void OnEnabledChanged(bool enabled)
    {
        _overlay.Enabled = enabled;
    }
}

public sealed partial class DHWorldGradeOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> ShaderProto = "DHWorldGrade";

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public bool Enabled = true;
    public float Contrast = 1.08f;
    public float MidLift = 0.035f;
    public float BlackPoint = 0.02f;

    private readonly ShaderInstance _shader;

    public DHWorldGradeOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _prototypes.Index(ShaderProto).InstanceUnique();
        // Below film grain so grain sits on top of the grade.
        ZIndex = 7;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (!Enabled || ScreenTexture == null)
            return false;

        return _entities.TryGetComponent(_player.LocalEntity, out EyeComponent? eye) &&
               args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("contrast", Contrast);
        _shader.SetParameter("mid_lift", MidLift);
        _shader.SetParameter("black_point", BlackPoint);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }
}
