using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Client._DarkestHour.Rendering;

/// <summary>Only for the opt-in comparison pack on the original 32 px/m engine.</summary>
public sealed partial class DHHangarPilotSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;

    private const string Root = "/Textures/Tiles/_DarkestHour/hangar_";
    private PilotFloor? _floor;

    public override void Initialize()
    {
        base.Initialize();
        // Even if HD is switched OFF, the fork must display its own fallback.
        if (_config.IsCVarRegistered("light.hd_tiles"))
            return;

        var density = _resources.ContentFileExists(new ResPath(Root + "steel.128.png")) ? 128 : 64;
        var textures = new Dictionary<int, Texture[]>();
        foreach (var material in new[] { "steel", "concrete" })
        {
            var path = new ResPath($"{Root}{material}.{density}.png");
            if (!_resources.ContentFileExists(path) ||
                !_resources.TryGetResource<TextureResource>(path, out var strip) ||
                strip.Texture.Size != new Vector2i(4 * density, density))
                return;

            var frames = new Texture[4];
            for (var i = 0; i < frames.Length; i++)
                frames[i] = new AtlasTexture(strip.Texture, new UIBox2(i * density, 0, (i + 1) * density, density));

            textures.Add(_tiles[material == "steel" ? "DHHangarSteel" : "DHHangarConcrete"].TileId, frames);
        }

        _floor = new PilotFloor(_maps, _transform, textures);
        _overlays.AddOverlay(_floor);
    }

    public override void Shutdown()
    {
        if (_floor != null)
            _overlays.RemoveOverlay(_floor);
        base.Shutdown();
    }

    private sealed class PilotFloor(
        SharedMapSystem maps,
        SharedTransformSystem transform,
        Dictionary<int, Texture[]> textures) : GridOverlay
    {
        protected override void Draw(in OverlayDrawArgs args)
        {
            if (Grid.Comp.TileSize != 1)
                return;

            var handle = args.WorldHandle;
            for (var y = -3; y < 3; y++)
            for (var x = -4; x < 4; x++)
            {
                var tile = maps.GetTileRef(Grid, new Vector2i(x, y)).Tile;
                if (!textures.TryGetValue(tile.TypeId, out var frames) || tile.Variant >= frames.Length)
                    continue;

                if (!RequiresFlush)
                {
                    handle.SetTransform(transform.GetWorldMatrix(Grid.Owner));
                    RequiresFlush = true;
                }

                handle.DrawTextureRect(frames[tile.Variant], new Box2(x, y, x + 1, y + 1));
            }

            if (RequiresFlush)
                handle.SetTransform(Matrix3x2.Identity);
        }
    }
}
