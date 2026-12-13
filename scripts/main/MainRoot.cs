using Godot;
using IronfallGodot.Core;
using IronfallGodot.UI;
using IronfallGodot.World;

namespace IronfallGodot.Main;

public partial class MainRoot : Node
{
    private MainMenuUI _menu = null!;
    private WorldSession? _activeWorld;

    public override void _Ready()
    {
        _menu = GetNode<MainMenuUI>("MainMenuUI");
        _menu.PlayRequested += OnPlayRequested;
    }

    private async void OnPlayRequested(ServerInfo server, string netMode, string ip, int port)
    {
        // Let loading screen render for one frame before instantiating heavy 3D scene
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        if (_activeWorld != null)
        {
            _activeWorld.QueueFree();
            _activeWorld = null;
        }

        var worldScene = ResourceLoader.Load<PackedScene>("res://scenes/world/World.tscn");
        if (worldScene == null)
        {
            GD.PushError("[MainRoot] Missing res://scenes/world/World.tscn");
            _menu.ShowMenu();
            return;
        }

        _activeWorld = worldScene.Instantiate<WorldSession>();
        AddChild(_activeWorld);

        var hud = _activeWorld.GetNode<GameHudAndMenus>("GameHudAndMenus");
        hud.ReturnToMainMenuRequested += OnReturnToMenu;

        _activeWorld.StartSession(server, netMode, ip, port);
        _menu.HideAll();
    }

    private void OnReturnToMenu()
    {
        if (_activeWorld != null)
        {
            _activeWorld.QueueFree();
            _activeWorld = null;
        }
        _menu.ShowMenu();
    }
}
