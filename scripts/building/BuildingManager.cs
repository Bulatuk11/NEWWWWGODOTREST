using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;
using IronfallGodot.Audio;
using IronfallGodot.Crafting;
using IronfallGodot.Inventory;
using IronfallGodot.Player;

namespace IronfallGodot.Building;

public partial class BuildingManager : Node3D
{
    public readonly Dictionary<string, StructureState> Structures = new();
    private readonly Dictionary<string, Node3D> _visuals = new();

    public string SelectedBuildType { get; set; } = "foundation";
    public float ManualRotY { get; set; }
    private string _ghostType = "";
    private Node3D? _ghostNode;
    private bool _lastGhostValid;

    private PlayerController _player = null!;
    private CraftingManager _crafting = null!;

    public override void _Ready()
    {
        var world = GetParent();
        _player = world.GetNode<PlayerController>("PlayerController");
        _crafting = _player.GetNode<CraftingManager>("CraftingManager");
    }

    public void CycleRotation()
    {
        ManualRotY = (ManualRotY + MathF.PI * 0.5f) % (MathF.PI * 2f);
        AudioManager.Instance.PlaySfx("click");
    }

    public override void _Process(double delta)
    {
        // Update workbench proximity tier for CraftingManager
        int maxWb = 0;
        Vector3 pPos = _player.GlobalPosition;
        foreach (var s in Structures.Values)
        {
            if (pPos.DistanceTo(new Vector3(s.X, s.Y, s.Z)) > 4.8f) continue;
            if (s.Type == "workbench_1") maxWb = Math.Max(maxWb, 1);
            else if (s.Type == "workbench_2") maxWb = Math.Max(maxWb, 2);
            else if (s.Type == "workbench_3") maxWb = Math.Max(maxWb, 3);
        }
        _crafting.SetNearbyWorkbenchTier(maxWb);

        // Smooth door/shutter/hatch pivot animation
        float dt = (float)delta;
        foreach (var kv in Structures)
        {
            if (!_visuals.TryGetValue(kv.Key, out var node)) continue;
            var s = kv.Value;
            if (s.Type == "door")
            {
                var p = node.FindChild("doorPivot", true, false) as Node3D;
                if (p != null) p.Rotation = new Vector3(0f, Mathf.Lerp(p.Rotation.Y, s.IsOpen ? MathF.PI * 0.48f : 0f, dt * 10f), 0f);
            }
            else if (s.Type is "double_door" or "shutter")
            {
                float openAng = s.Type == "shutter" ? -MathF.PI * 0.65f : MathF.PI * 0.48f;
                var lp = node.FindChild("leftPivot", true, false) as Node3D;
                var rp = node.FindChild("rightPivot", true, false) as Node3D;
                if (lp != null) lp.Rotation = new Vector3(0f, Mathf.Lerp(lp.Rotation.Y, s.IsOpen ? openAng : 0f, dt * 10f), 0f);
                if (rp != null) rp.Rotation = new Vector3(0f, Mathf.Lerp(rp.Rotation.Y, s.IsOpen ? -openAng : 0f, dt * 10f), 0f);
            }
            else if (s.Type == "hatch")
            {
                var lp = node.FindChild("lidPivot", true, false) as Node3D;
                if (lp != null) lp.Rotation = new Vector3(Mathf.Lerp(lp.Rotation.X, s.IsOpen ? -MathF.PI * 0.45f : 0f, dt * 10f), 0f, 0f);
            }
        }

        if (_player.ControlsLocked || _player.Vitals.Status != "alive")
        {
            HideGhost();
            return;
        }

        var activeDef = _player.Inventory.GetActiveItemDef();
        bool isPlan = activeDef?.Id == "building_plan";
        bool isDeployable = activeDef?.DeployStructureType != null;

        if (!isPlan && !isDeployable)
        {
            HideGhost();
            return;
        }

        string buildType = isDeployable ? activeDef!.DeployStructureType! : SelectedBuildType;
        if (Input.IsActionJustPressed("rotate_piece")) CycleRotation();

        var rayOrigin = _player.Camera.GlobalPosition;
        var rayDir = -_player.Camera.GlobalTransform.Basis.Z;
        var res = BuildingRules.ComputeBuildPlacement(buildType, rayOrigin, rayDir, ManualRotY, "local_player", Structures.Values);

        EnsureGhost(buildType, res.Valid);
        if (_ghostNode != null)
        {
            _ghostNode.Visible = true;
            _ghostNode.GlobalPosition = res.Pos;
            _ghostNode.Rotation = new Vector3(0f, res.RotY, 0f);
        }

        if (Input.IsActionJustPressed("fire"))
        {
            if (!res.Valid)
            {
                EventBus.Instance.EmitNotification("Нельзя построить", res.Reason, "warn");
                return;
            }
            if (isPlan)
                TryPlaceBuildingPiece(buildType, res.Pos, res.RotY);
            else
                TryPlaceDeployable(activeDef!, res.Pos, res.RotY);
        }
    }

    private void EnsureGhost(string type, bool valid)
    {
        if (_ghostType != type || _ghostNode == null)
        {
            _ghostNode?.QueueFree();
            _ghostNode = LoadStructureNode(type);
            _ghostType = type;
            if (_ghostNode != null)
            {
                DisableCollisions(_ghostNode);
                AddChild(_ghostNode);
                _lastGhostValid = !valid;
            }
        }
        if (_ghostNode != null && _lastGhostValid != valid)
        {
            _lastGhostValid = valid;
            ApplyGhostMatRecursive(_ghostNode, valid ? MaterialBank.Instance.GhostValidMat : MaterialBank.Instance.GhostInvalidMat);
        }
    }

    private void HideGhost()
    {
        if (_ghostNode != null) _ghostNode.Visible = false;
    }

    private static void ApplyGhostMatRecursive(Node node, Material mat)
    {
        if (node is MeshInstance3D mi && mi.Mesh != null)
        {
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
                mi.SetSurfaceOverrideMaterial(i, mat);
        }
        foreach (var child in node.GetChildren()) ApplyGhostMatRecursive(child, mat);
    }

    private static void DisableCollisions(Node node)
    {
        if (node is CollisionShape3D cs) cs.Disabled = true;
        foreach (var child in node.GetChildren()) DisableCollisions(child);
    }

    private void TryPlaceBuildingPiece(string type, Vector3 pos, float rotY)
    {
        int woodCost = GameData.Instance.BuildingConfig.TryGetValue(type, out var cfg) ? cfg.WoodCost : 25;
        if (!_player.Inventory.ConsumeItem("wood", woodCost))
        {
            EventBus.Instance.EmitNotification("Не хватает дерева", $"Нужно: {woodCost} дерева", "warn");
            return;
        }
        string tier = "twig";
        float baseHp = cfg?.BaseHp ?? 100f;
        float mult = GameData.Instance.TierHpMultiplier.GetValueOrDefault(tier, 0.25f);
        var state = new StructureState
        {
            Id = $"str_{Guid.NewGuid():N}"[..12],
            Type = type,
            Tier = tier,
            X = pos.X, Y = pos.Y, Z = pos.Z, RotY = rotY,
            Hp = baseHp * mult, MaxHp = baseHp * mult,
            OwnerId = "local_player",
            OwnerName = GameConfig.Instance.Current.PlayerName,
            AuthorizedIds = new List<string> { "local_player" },
        };
        AddOrUpdateStructure(state);
        _player.Vitals.StructuresBuilt++;
        _player.Vitals.TryUnlockAchievement("first_base");
        _player.Vitals.GrantXp(12);
        AudioManager.Instance.PlaySfx("build");
        NetworkManager.Instance.BroadcastStructurePlaced(state.Id, state.Type, state.X, state.Y, state.Z, state.RotY);
    }

    private void TryPlaceDeployable(ItemDef def, Vector3 pos, float rotY)
    {
        string type = def.DeployStructureType!;
        var active = _player.Inventory.GetActiveHotbarStack();
        if (active == null || active.ItemId != def.Id) return;
        active.Qty -= 1;
        if (active.Qty <= 0)
            _player.Inventory.SetSlot("hotbar", _player.Inventory.SelectedHotbarIndex, null);
        EventBus.Instance.EmitInventoryChanged();
        EventBus.Instance.EmitHotbarSlotSelected(_player.Inventory.SelectedHotbarIndex);

        float hp = GameData.Instance.BuildingConfig.TryGetValue(type, out var cfg) ? cfg.BaseHp : 150f;
        var state = new StructureState
        {
            Id = $"str_{Guid.NewGuid():N}"[..12],
            Type = type,
            Tier = "wood",
            X = pos.X, Y = pos.Y, Z = pos.Z, RotY = rotY,
            Hp = hp, MaxHp = hp,
            OwnerId = "local_player",
            OwnerName = GameConfig.Instance.Current.PlayerName,
            AuthorizedIds = new List<string> { "local_player" },
        };
        AddOrUpdateStructure(state);
        AudioManager.Instance.PlaySfx("build");
    }

    public void AddOrUpdateStructure(StructureState state)
    {
        Structures[state.Id] = state;
        if (_visuals.TryGetValue(state.Id, out var old))
        {
            old.QueueFree();
            _visuals.Remove(state.Id);
        }

        var node = LoadStructureNode(state.Type);
        if (node == null) return;
        node.Name = state.Id;
        node.Position = new Vector3(state.X, state.Y, state.Z);
        node.Rotation = new Vector3(0f, state.RotY, 0f);
        MaterialBank.Instance.ApplyMaterials(node, state.Tier);
        CreateStructureColliders(node, state.Id);
        AddChild(node);
        _visuals[state.Id] = node;
    }

    public bool TryUpgradeStructure(string id)
    {
        if (!Structures.TryGetValue(id, out var s)) return false;
        string? next = BuildingTierUtil.GetNextTier(s.Tier);
        if (next == null) return false;
        if (!GameData.Instance.TierUpgradeCost.TryGetValue(next, out var cost)) return false;
        if (!_player.Inventory.ConsumeItem(cost.ItemId, cost.Qty))
        {
            EventBus.Instance.EmitNotification("Нет ресурсов", $"Нужно: {GameData.Instance.GetItem(cost.ItemId)?.Name ?? cost.ItemId} x{cost.Qty}", "warn");
            return false;
        }
        s.Tier = next;
        float baseHp = GameData.Instance.BuildingConfig.TryGetValue(s.Type, out var cfg) ? cfg.BaseHp : 100f;
        float mult = GameData.Instance.TierHpMultiplier.GetValueOrDefault(next, 1f);
        s.MaxHp = baseHp * mult;
        s.Hp = s.MaxHp;
        AddOrUpdateStructure(s);
        AudioManager.Instance.PlaySfx("upgrade");
        _player.Vitals.GrantXp(15);
        return true;
    }

    public bool TryRepairStructure(string id)
    {
        if (!Structures.TryGetValue(id, out var s) || s.Hp >= s.MaxHp) return false;
        if (!GameData.Instance.TierUpgradeCost.TryGetValue(s.Tier == "twig" ? "wood" : s.Tier, out var cost))
            cost = new RecipeIngredient { ItemId = "wood", Qty = 10 };
        int repairQty = Math.Max(2, cost.Qty / 4);
        if (!_player.Inventory.ConsumeItem(cost.ItemId, repairQty)) return false;
        s.Hp = s.MaxHp;
        AudioManager.Instance.PlaySfx("upgrade");
        return true;
    }

    public void DamageStructure(string id, float dmg)
    {
        if (!Structures.TryGetValue(id, out var s)) return;
        s.Hp -= dmg;
        if (s.Hp <= 0f) DemolishStructure(id);
    }

    public void DemolishStructure(string id)
    {
        Structures.Remove(id);
        if (_visuals.TryGetValue(id, out var v))
        {
            v.QueueFree();
            _visuals.Remove(id);
        }
        AudioManager.Instance.PlayExplosion(Vector3.Zero);
    }

    public void ToggleDoorOrHatch(string id, string playerId)
    {
        if (!Structures.TryGetValue(id, out var s)) return;
        if (s.HasCodeLock && s.IsLocked && !s.AuthorizedIds.Contains(playerId))
        {
            EventBus.Instance.EmitCodeLockPrompt(s);
            return;
        }
        s.IsOpen = !s.IsOpen;
        AudioManager.Instance.PlaySfx(s.IsOpen ? "door_open" : "door_close");
    }

    public void ToggleCodeLock(string id, string pin)
    {
        if (!Structures.TryGetValue(id, out var s)) return;
        if (!s.HasCodeLock)
        {
            s.HasCodeLock = true;
            s.IsLocked = true;
            s.PinCode = pin;
            if (!s.AuthorizedIds.Contains("local_player")) s.AuthorizedIds.Add("local_player");
        }
        else if (s.PinCode == pin)
        {
            if (!s.AuthorizedIds.Contains("local_player")) s.AuthorizedIds.Add("local_player");
            s.IsLocked = !s.IsLocked;
        }
        else
        {
            EventBus.Instance.EmitNotification("Неверный PIN", "Код не подошёл", "error");
        }
    }

    private static Node3D? LoadStructureNode(string type)
    {
        string path = $"res://assets/models/structures/{type}.glb";
        if (!ResourceLoader.Exists(path)) return null;
        return ResourceLoader.Load<PackedScene>(path)?.Instantiate() as Node3D;
    }

    private static void CreateStructureColliders(Node node, string structureId)
    {
        if (node is MeshInstance3D mi && mi.Mesh != null)
        {
            var body = new StaticBody3D { Name = "ColBody" };
            body.SetMeta("structure_id", structureId);
            var cs = new CollisionShape3D { Shape = mi.Mesh.CreateTrimeshShape() };
            body.AddChild(cs);
            mi.AddChild(body);
        }
        foreach (var child in node.GetChildren())
            CreateStructureColliders(child, structureId);
    }
}
