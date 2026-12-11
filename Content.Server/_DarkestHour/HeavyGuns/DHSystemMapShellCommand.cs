using System.Linq;
using System.Numerics;
using Content.Server._DarkestHour.Assault;
using Content.Server.Administration;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._DarkestHour.HeavyGuns;

/// <summary>
/// Тестовый выстрел на карте системы: снаряд + траектория на rift/cruise map без реального Strike.
/// Usage: dhmapshell [seconds]
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class DHSystemMapShellCommand : LocalizedEntityCommands
{
    [Dependency] private DHCarrierOrbitSystem _orbit = default!;
    [Dependency] private DHHeavyGunSystem _heavyGuns = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public override string Command => "dhmapshell";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var seconds = 20f;
        if (args.Length >= 1 &&
            (!float.TryParse(args[0], System.Globalization.NumberStyles.Float,
                 System.Globalization.CultureInfo.InvariantCulture, out seconds) ||
             seconds <= 0f || seconds > 600f))
        {
            shell.WriteError(Loc.GetString("cmd-dhmapshell-help"));
            return;
        }

        if (!_orbit.TryGetCampaign(out var campaignEnt))
        {
            shell.WriteError(Loc.GetString("cmd-dhmapshell-no-campaign"));
            return;
        }

        var campaign = campaignEnt.Comp;
        if (!_proto.TryIndex<DHStarSystemPrototype>(campaign.System, out var system))
        {
            shell.WriteError(Loc.GetString("cmd-dhmapshell-no-system"));
            return;
        }

        var body = system.Bodies.Find(b => b.Id == campaign.Body) ?? system.Bodies.FirstOrDefault();
        if (body == null)
        {
            shell.WriteError(Loc.GetString("cmd-dhmapshell-no-body"));
            return;
        }

        Vector2 origin;
        if (_orbit.BuildNavOverlay(system, campaign.System) is { } overlay)
            origin = overlay.CarrierMarker;
        else
            origin = DHCarrierOrbitMath.OrbitMarkerPosition(body.Position, body.Radius,
                campaign.Orbit.DisplayOrbitAltitude, campaign.Orbit.OrbitAngle);

        // Цель — точка на диске тела напротив авианосца (читаемый след на карте).
        var radial = origin - body.Position;
        var target = radial.LengthSquared() > 1f
            ? body.Position - Vector2.Normalize(radial) * body.Radius
            : body.Position + Vector2.UnitX * body.Radius;

        var id = _heavyGuns.RegisterSystemMapShell(campaign.System, origin, target, TimeSpan.FromSeconds(seconds),
            friendly: true);
        shell.WriteLine(Loc.GetString("cmd-dhmapshell-done",
            ("id", id),
            ("seconds", seconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)),
            ("system", campaign.System)));
    }
}
