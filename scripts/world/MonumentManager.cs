using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;
using IronfallGodot.Audio;
using IronfallGodot.Crafting;

namespace IronfallGodot.World;

public partial class MonumentManager : Node3D
{
    private class ChunkHolder
    {
        public MonumentInstanceMeta Meta = null!;
        public Node3D Root = null!;
        public bool Loaded;
    }

    private readonly List<ChunkHolder> _chunks = new();
    public readonly Dictionary<string, ContainerState> Containers = new();
    private readonly Dictionary<string, Node3D> _containerVisuals = new();
    public readonly Dictionary<string, WorldInteractableState> Interactables = new();
    private readonly Dictionary<string, Node3D> _interactableVisuals = new();
    public readonly Dictionary<string, WorldDropState> Drops = new();
    private readonly Dictionary<string, Node3D> _dropVisuals = new();

    private readonly Random _rng = new();

    public override void _Ready()
    {
        foreach (var meta in GameData.Instance.MonumentInstances)
        {
            var holder = new Node3D { Name = $"Monument_{meta.Id}", Position = new Vector3(meta.X, 0f, meta.Z) };
            AddChild(holder);
            BuildColliders(holder, meta);
            BuildLights(holder, meta);
            _chunks.Add(new ChunkHolder { Meta = meta, Root = holder });
        }

        SpawnWorldLootContainers();
        SpawnMonumentInteractables();
    }

    private static void BuildColliders(Node3D root, MonumentInstanceMeta meta)
    {
        var colBody = new StaticBody3D { Name = "MonumentColliders" };
        // Colliders in monument_instances.json are in world coords; root is at (meta.X, 0, meta.Z)
        foreach (var box in meta.Colliders)
        {
            if (box.Min.Length < 3 || box.Max.Length < 3) continue;
            Vector3 size = new(
                MathF.Max(0.1f, box.Max[0] - box.Min[0]),
                MathF.Max(0.1f, box.Max[1] - box.Min[1]),
                MathF.Max(0.1f, box.Max[2] - box.Min[2]));
            Vector3 center = new(
                (box.Min[0] + box.Max[0]) * 0.5f - meta.X,
                (box.Min[1] + box.Max[1]) * 0.5f,
                (box.Min[2] + box.Max[2]) * 0.5f - meta.Z);
            colBody.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = size },
                Position = center,
            });
        }
        foreach (var obb in meta.Obbs)
        {
            Vector3 size = new(MathF.Max(0.1f, obb.Hx * 2f), MathF.Max(0.1f, obb.YMax - obb.YMin), MathF.Max(0.1f, obb.Hz * 2f));
            colBody.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = size },
                Position = new Vector3(obb.X - meta.X, (obb.YMin + obb.YMax) * 0.5f, obb.Z - meta.Z),
                Rotation = new Vector3(0f, obb.RotY, 0f),
            });
        }
        foreach (var fl in meta.Floors)
        {
            Vector3 size = new(MathF.Max(0.5f, fl.MaxX - fl.MinX), 0.3f, MathF.Max(0.5f, fl.MaxZ - fl.MinZ));
            colBody.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = size },
                Position = new Vector3((fl.MinX + fl.MaxX) * 0.5f - meta.X, fl.YTop - 0.15f, (fl.MinZ + fl.MaxZ) * 0.5f - meta.Z),
            });
        }
        root.AddChild(colBody);
    }

    private static void BuildLights(Node3D root, MonumentInstanceMeta meta)
    {
        int maxLights = 6;
        for (int i = 0; i < meta.Lights.Count && i < maxLights; i++)
        {
            var l = meta.Lights[i];
            root.AddChild(new OmniLight3D
            {
                Position = new Vector3(l.X - meta.X, l.Y, l.Z - meta.Z),
                LightColor = Color.FromHtml(l.Color),
                LightEnergy = MathF.Min(2.5f, l.Intensity * 0.9f),
                OmniRange = MathF.Max(10f, l.Distance),
                ShadowEnabled = false,
            });
        }
    }

    private void SpawnWorldLootContainers()
    {
        int idx = 0;
        // POI Loot crates
        foreach (var poi in GameData.Instance.Pois)
        {
            int crates = poi.Type is "launch_site" or "military_base" or "oil_rig" or "missile_silo" ? 5 : 3;
            for (int i = 0; i < crates; i++)
            {
                float ang = (i / (float)crates) * MathF.PI * 2f + 0.4f;
                float dist = MathF.Max(6f, poi.Radius * 0.42f);
                float x = poi.X + MathF.Cos(ang) * dist;
                float z = poi.Z + MathF.Sin(ang) * dist;
                float y = poi.Type == "oil_rig" ? 9.2f : WorldNoise.GetTerrainHeight(x, z);

                string cType = poi.CardTier == "red" && i == 0 ? "crate_elite"
                    : poi.CardTier is "blue" or "red" && i % 2 == 0 ? "crate_military"
                    : poi.Type == "supermarket" ? "crate_medical"
                    : i == 1 ? "crate_component"
                    : "crate_wood";

                AddContainer(new ContainerState
                {
                    Id = $"loot_{poi.Id}_{++idx}",
                    Type = cType,
                    X = x, Y = y, Z = z,
                    RotY = ang,
                    Items = GameData.Instance.RollLoot(cType),
                });
            }
        }

        // Roadside barrels along polylines
        foreach (var road in GameData.Instance.RoadPolylines)
        {
            for (int p = 2; p < road.Points.Count; p += 5)
            {
                float x = road.Points[p][0] + (road.HalfWidth + 1.8f) * (p % 2 == 0 ? 1f : -1f);
                float z = road.Points[p][1];
                float y = WorldNoise.GetTerrainHeight(x, z);
                if (y < GameConstants.WaterLevel + 0.4f) continue;

                AddContainer(new ContainerState
                {
                    Id = $"barrel_{++idx}",
                    Type = "barrel",
                    Variant = idx % 4,
                    X = x, Y = y, Z = z,
                    RotY = (float)(_rng.NextDouble() * Math.PI * 2.0),
                    Items = GameData.Instance.RollLoot("barrel"),
                    BarrelHp = GameConstants.BarrelBreakMaxHp,
                    MaxBarrelHp = GameConstants.BarrelBreakMaxHp,
                });
            }
        }
    }

    private void SpawnMonumentInteractables()
    {
        foreach (var poi in GameData.Instance.Pois)
        {
            if (poi.Type is "outpost" or "bandit_camp" or "supermarket" or "gas_station" or "junkyard" or "mining_outpost" or "airfield")
            {
                float rx = poi.X + 4.5f;
                float rz = poi.Z - 4.5f;
                float ry = WorldNoise.GetTerrainHeight(rx, rz);
                var it = new WorldInteractableState
                {
                    Id = $"rec_{poi.Id}",
                    Kind = "recycler",
                    MonumentId = poi.Id,
                    X = rx, Y = ry, Z = rz,
                };
                Interactables[it.Id] = it;
                var mesh = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(1.4f, 1.3f, 1.1f) },
                    MaterialOverride = MaterialBank.Instance.GetBankMaterial("wbGreenMetal"),
                    Position = new Vector3(rx, ry + 0.65f, rz),
                };
                var body = new StaticBody3D();
                body.SetMeta("interactable_id", it.Id);
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.5f, 1.4f, 1.2f) } });
                mesh.AddChild(body);
                AddChild(mesh);
                _interactableVisuals[it.Id] = mesh;
            }
            if (!string.IsNullOrEmpty(poi.CardTier))
            {
                float dx = poi.X - 3.5f;
                float dz = poi.Z + 3.5f;
                float dy = poi.Type == "oil_rig" ? 9.2f : WorldNoise.GetTerrainHeight(dx, dz);
                var doorIt = new WorldInteractableState
                {
                    Id = $"kdoor_{poi.Id}",
                    Kind = "keycard_door",
                    MonumentId = poi.Id,
                    CardTier = poi.CardTier,
                    X = dx, Y = dy, Z = dz,
                };
                Interactables[doorIt.Id] = doorIt;
                var col = doorIt.CardTier == "red" ? new Color(0.9f, 0.2f, 0.2f)
                    : doorIt.CardTier == "blue" ? new Color(0.2f, 0.55f, 0.95f)
                    : new Color(0.2f, 0.85f, 0.35f);
                var reader = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.32f, 0.48f, 0.22f) },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = col, EmissionEnabled = true, Emission = col },
                    Position = new Vector3(dx, dy + 1.3f, dz),
                };
                var body = new StaticBody3D();
                body.SetMeta("interactable_id", doorIt.Id);
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.5f, 0.7f, 0.4f) } });
                reader.AddChild(body);
                AddChild(reader);
                _interactableVisuals[doorIt.Id] = reader;
            }
        }
    }

    public void AddContainer(ContainerState state)
    {
        Containers[state.Id] = state;
        string modelName = state.Type == "barrel" ? $"barrel_v{state.Variant % 4}" : state.Type;
        string path = $"res://assets/models/containers/{modelName}.glb";
        Node3D? vis = null;
        if (ResourceLoader.Exists(path))
            vis = ResourceLoader.Load<PackedScene>(path)?.Instantiate() as Node3D;

        vis ??= new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.9f, 0.6f, 0.6f) } };
        MaterialBank.Instance.ApplyMaterials(vis);
        vis.Name = state.Id;
        vis.Position = new Vector3(state.X, state.Y, state.Z);
        vis.Rotation = new Vector3(0f, state.RotY, 0f);

        var body = new StaticBody3D { Name = "Col" };
        body.SetMeta("container_id", state.Id);
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(1.1f, 0.95f, 0.95f) },
            Position = new Vector3(0f, 0.48f, 0f),
        });
        vis.AddChild(body);
        AddChild(vis);
        _containerVisuals[state.Id] = vis;
    }

    public void SpawnWorldDrop(ItemStack stack, Vector3 pos)
    {
        string id = $"drop_{Guid.NewGuid():N}"[..12];
        var drop = new WorldDropState
        {
            Id = id,
            Stack = stack.Clone(),
            X = pos.X, Y = pos.Y, Z = pos.Z,
            RotY = (float)(_rng.NextDouble() * Math.PI * 2.0),
        };
        Drops[id] = drop;
        var pouch = new MeshInstance3D
        {
            Name = id,
            Mesh = new BoxMesh { Size = new Vector3(0.32f, 0.18f, 0.24f) },
            MaterialOverride = MaterialBank.Instance.GetBankMaterial("crateWood"),
            Position = new Vector3(pos.X, pos.Y + 0.1f, pos.Z),
            Rotation = new Vector3(0f, drop.RotY, 0f),
        };
        var body = new StaticBody3D();
        body.SetMeta("drop_id", id);
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.45f, 0.35f, 0.45f) } });
        pouch.AddChild(body);
        AddChild(pouch);
        _dropVisuals[id] = pouch;
    }

    public void RemoveDrop(string id)
    {
        Drops.Remove(id);
        if (_dropVisuals.TryGetValue(id, out var v)) { v.QueueFree(); _dropVisuals.Remove(id); }
    }

    public void DamageBarrel(string id, float dmg, double nowSec)
    {
        if (!Containers.TryGetValue(id, out var c) || c.Type != "barrel") return;
        c.BarrelHp -= dmg;
        if (c.BarrelHp <= 0f)
        {
            // Spill loot as world drops
            foreach (var st in c.Items)
            {
                if (st != null) SpawnWorldDrop(st, new Vector3(c.X, c.Y + 0.25f, c.Z));
            }
            c.Items.Clear();
            c.RespawnAt = nowSec + 240.0;
            if (_containerVisuals.TryGetValue(id, out var v)) v.Visible = false;
            AudioManager.Instance.PlaySfx("barrel_break");
        }
    }

    public void UpdateVisibility(Vector3 playerPos, float drawDistance, double nowSec)
    {
        // Stream monument GLBs in/out smoothly
        foreach (var ch in _chunks)
        {
            float d = GameMath.Hypot(ch.Meta.X - playerPos.X, ch.Meta.Z - playerPos.Z);
            float maxVis = MathF.Max(drawDistance + ch.Meta.Radius + 90f, ch.Meta.AlwaysShowDist);
            bool show = d < maxVis;
            if (show && !ch.Loaded)
            {
                string path = $"res://assets/models/monuments/{ch.Meta.Id}.glb";
                if (ResourceLoader.Exists(path) && ResourceLoader.Load<PackedScene>(path)?.Instantiate() is Node3D mNode)
                {
                    MaterialBank.Instance.ApplyMaterials(mNode);
                    mNode.Name = "MeshRoot";
                    ch.Root.AddChild(mNode);
                }
                ch.Loaded = true;
            }
            ch.Root.Visible = show;
        }

        // Respawn broken barrels & emptied crates
        foreach (var kv in Containers)
        {
            var c = kv.Value;
            if (c.RespawnAt > 0 && nowSec >= c.RespawnAt)
            {
                c.RespawnAt = 0;
                c.BarrelHp = c.MaxBarrelHp;
                c.Items = GameData.Instance.RollLoot(c.Type);
                if (_containerVisuals.TryGetValue(kv.Key, out var v)) v.Visible = true;
            }
        }
    }
}
