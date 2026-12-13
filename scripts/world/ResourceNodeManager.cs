using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;

namespace IronfallGodot.World;

public partial class ResourceNodeManager : Node3D
{
    public readonly Dictionary<string, ResourceNodeState> Nodes = new();
    private readonly Dictionary<string, StaticBody3D> _activeColliders = new();
    private readonly Dictionary<int, (MultiMeshInstance3D? Trunk, MultiMeshInstance3D? Canopy, MultiMeshInstance3D? Rock, MultiMeshInstance3D? Vein, MultiMeshInstance3D? Hemp)> _chunks = new();

    private Mesh? _treeTrunkMesh, _treeCanopyMesh, _boulderMesh, _veinMesh, _hempMesh;
    private MeshInstance3D _weakspotXMarker = null!;
    private string? _weakspotNodeId;

    public override void _Ready()
    {
        _treeTrunkMesh = LoadFirstMesh("res://assets/models/environment/tree_trunk_lod0.glb");
        _treeCanopyMesh = LoadFirstMesh("res://assets/models/environment/tree_canopy_lod0.glb");
        _boulderMesh = LoadFirstMesh("res://assets/models/environment/boulder_lod0.glb");
        _veinMesh = LoadFirstMesh("res://assets/models/environment/ore_vein.glb");
        _hempMesh = LoadFirstMesh("res://assets/models/environment/hemp_bush.glb");

        _weakspotXMarker = new MeshInstance3D
        {
            Name = "TreeWeakspotX",
            Mesh = new TorusMesh { InnerRadius = 0.11f, OuterRadius = 0.17f, Rings = 12, RingSegments = 6 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.95f, 0.18f, 0.15f),
                EmissionEnabled = true,
                Emission = new Color(1.0f, 0.25f, 0.15f),
                EmissionEnergyMultiplier = 1.6f,
            },
            Visible = false,
        };
        AddChild(_weakspotXMarker);

        GenerateWorldNodes();
        RebuildVisualMultiMeshes();
    }

    private static Mesh? LoadFirstMesh(string path)
    {
        if (!ResourceLoader.Exists(path)) return null;
        var packed = ResourceLoader.Load<PackedScene>(path);
        var inst = packed?.Instantiate();
        if (inst == null) return null;
        MaterialBank.Instance.ApplyMaterials(inst);
        Mesh? found = FindMesh(inst);
        inst.QueueFree();
        return found;
    }

    private static Mesh? FindMesh(Node n)
    {
        if (n is MeshInstance3D mi && mi.Mesh != null)
        {
            var mesh = (Mesh)mi.Mesh.Duplicate();
            for (int i = 0; i < mesh.GetSurfaceCount(); i++)
            {
                var ov = mi.GetSurfaceOverrideMaterial(i) ?? mi.Mesh.SurfaceGetMaterial(i);
                if (ov != null)
                {
                    if (mesh is ArrayMesh am) am.SurfaceSetMaterial(i, ov);
                    else if (mesh is PrimitiveMesh pm && i == 0) pm.Material = ov;
                }
            }
            return mesh;
        }
        foreach (var c in n.GetChildren())
        {
            var m = FindMesh(c);
            if (m != null) return m;
        }
        return null;
    }

    private void GenerateWorldNodes()
    {
        Nodes.Clear();
        var rng = new Random((int)WorldNoise.GetWorldSeed() ^ 0x517cc1b7);
        int idCounter = 0;

        bool TooCloseToPoi(float x, float z)
        {
            foreach (var poi in GameData.Instance.Pois)
                if (GameMath.Hypot(x - poi.X, z - poi.Z) < poi.Radius + 16f) return true;
            return false;
        }

        // 1. Trees (~1150 across forest, plains edge, mountain foothills, swamp)
        for (int i = 0; i < 2400 && Nodes.Count < 1150; i++)
        {
            float x = (float)(rng.NextDouble() * 2.0 - 1.0) * (GameConstants.WorldHalfSize - 110f);
            float z = (float)(rng.NextDouble() * 2.0 - 1.0) * (GameConstants.WorldHalfSize - 110f);
            float y = WorldNoise.GetTerrainHeight(x, z);
            if (y < GameConstants.WaterLevel + 1.0f) continue;
            if (WorldNoise.GetRoadFactor(x, z) > 0.12f || WorldNoise.GetTerrainSlope(x, z) > 0.38f) continue;
            if (TooCloseToPoi(x, z)) continue;

            string biome = WorldNoise.GetBiome(x, z);
            if (biome is "ocean" or "beach" or "desert") continue;
            if (biome == "plains" && rng.NextDouble() > 0.22) continue;
            if (biome == "forest" && rng.NextDouble() > WorldNoise.GetForestDensityAt(x, z) + 0.15) continue;

            string id = $"res_tree_{++idCounter}";
            Nodes[id] = new ResourceNodeState
            {
                Id = id,
                Type = "tree",
                X = x, Y = y, Z = z,
                Scale = 0.85f + (float)rng.NextDouble() * 0.45f,
                RotY = (float)(rng.NextDouble() * Math.PI * 2.0),
                Hp = 220f, MaxHp = 220f, Alive = true,
                WeakspotAngle = (float)(rng.NextDouble() * Math.PI * 2.0),
                WeakspotHeight = 1.25f,
            };
        }

        // 2. Mineral Nodes (stone, metal, sulfur, hqm) (~520)
        int oreCount = 0;
        for (int i = 0; i < 1800 && oreCount < 520; i++)
        {
            float x = (float)(rng.NextDouble() * 2.0 - 1.0) * (GameConstants.WorldHalfSize - 120f);
            float z = (float)(rng.NextDouble() * 2.0 - 1.0) * (GameConstants.WorldHalfSize - 120f);
            float y = WorldNoise.GetTerrainHeight(x, z);
            if (y < GameConstants.WaterLevel + 0.8f || WorldNoise.GetRoadFactor(x, z) > 0.15f) continue;
            if (WorldNoise.GetTerrainSlope(x, z) > 0.45f || TooCloseToPoi(x, z)) continue;

            string biome = WorldNoise.GetBiome(x, z);
            double r = rng.NextDouble();
            string type = r < 0.42 ? "stone_node"
                : r < 0.74 ? "metal_node"
                : r < 0.94 ? "sulfur_node"
                : (biome is "mountain" or "snow") ? "hqm_node" : "metal_node";

            string id = $"res_ore_{++idCounter}";
            Nodes[id] = new ResourceNodeState
            {
                Id = id,
                Type = type,
                X = x, Y = y, Z = z,
                Scale = 0.9f + (float)rng.NextDouble() * 0.35f,
                RotY = (float)(rng.NextDouble() * Math.PI * 2.0),
                Hp = 260f, MaxHp = 260f, Alive = true,
            };
            oreCount++;
        }

        // 3. Hemp bushes (~280)
        int hempCount = 0;
        for (int i = 0; i < 900 && hempCount < 280; i++)
        {
            float x = (float)(rng.NextDouble() * 2.0 - 1.0) * (GameConstants.WorldHalfSize - 120f);
            float z = (float)(rng.NextDouble() * 2.0 - 1.0) * (GameConstants.WorldHalfSize - 120f);
            float y = WorldNoise.GetTerrainHeight(x, z);
            if (y < GameConstants.WaterLevel + 1.0f || WorldNoise.GetRoadFactor(x, z) > 0.2f || TooCloseToPoi(x, z)) continue;
            string biome = WorldNoise.GetBiome(x, z);
            if (biome is "snow" or "desert" or "ocean") continue;

            string id = $"res_hemp_{++idCounter}";
            Nodes[id] = new ResourceNodeState
            {
                Id = id,
                Type = "hemp",
                X = x, Y = y, Z = z,
                Scale = 0.85f + (float)rng.NextDouble() * 0.35f,
                RotY = (float)(rng.NextDouble() * Math.PI * 2.0),
                Hp = 10f, MaxHp = 10f, Alive = true,
            };
            hempCount++;
        }
    }

    private void RebuildVisualMultiMeshes()
    {
        foreach (var ch in _chunks.Values)
        {
            ch.Trunk?.QueueFree(); ch.Canopy?.QueueFree(); ch.Rock?.QueueFree(); ch.Vein?.QueueFree(); ch.Hemp?.QueueFree();
        }
        _chunks.Clear();

        var trees = new List<ResourceNodeState>();
        var stones = new List<ResourceNodeState>();
        var metals = new List<ResourceNodeState>();
        var sulfurs = new List<ResourceNodeState>();
        var hqms = new List<ResourceNodeState>();
        var hemps = new List<ResourceNodeState>();

        foreach (var n in Nodes.Values)
        {
            if (!n.Alive) continue;
            switch (n.Type)
            {
                case "tree": trees.Add(n); break;
                case "stone_node": stones.Add(n); break;
                case "metal_node": metals.Add(n); break;
                case "sulfur_node": sulfurs.Add(n); break;
                case "hqm_node": hqms.Add(n); break;
                case "hemp": hemps.Add(n); break;
            }
        }

        _chunks[0] = (
            SpawnBatch("TreesTrunk", _treeTrunkMesh, trees, null, true),
            SpawnBatch("TreesCanopy", _treeCanopyMesh, trees, null, true),
            SpawnBatch("StoneNodes", _boulderMesh, stones, null, true),
            null,
            SpawnBatch("HempNodes", _hempMesh, hemps, null, false)
        );
        _chunks[1] = (
            null, null,
            SpawnBatch("MetalNodes", _boulderMesh, metals, null, true),
            SpawnBatch("MetalVeins", _veinMesh, metals, MaterialBank.Instance.GetBankMaterial("metalOre"), false),
            null
        );
        _chunks[2] = (
            null, null,
            SpawnBatch("SulfurNodes", _boulderMesh, sulfurs, null, true),
            SpawnBatch("SulfurVeins", _veinMesh, sulfurs, MaterialBank.Instance.GetBankMaterial("sulfurOre"), false),
            null
        );
        _chunks[3] = (
            null, null,
            SpawnBatch("HqmNodes", _boulderMesh, hqms, null, true),
            SpawnBatch("HqmVeins", _veinMesh, hqms, MaterialBank.Instance.GetBankMaterial("hqmOre"), false),
            null
        );
    }

    private MultiMeshInstance3D? SpawnBatch(string name, Mesh? mesh, List<ResourceNodeState> list, Material? overrideMat, bool shadow)
    {
        if (mesh == null || list.Count == 0) return null;
        var mm = new MultiMesh
        {
            Mesh = mesh,
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = list.Count,
        };
        for (int i = 0; i < list.Count; i++)
        {
            var n = list[i];
            float dmgShrink = n.Type is "tree" or "hemp" ? 1f : 0.72f + 0.28f * (n.Hp / MathF.Max(1f, n.MaxHp));
            float s = n.Scale * dmgShrink;
            var basis = Basis.Identity.Rotated(Vector3.Up, n.RotY).Scaled(new Vector3(s, s, s));
            mm.SetInstanceTransform(i, new Transform3D(basis, new Vector3(n.X, n.Y, n.Z)));
        }
        var mmi = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = mm,
            MaterialOverride = overrideMat,
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(mmi);
        return mmi;
    }

    public void UpdateActiveColliders(Vector3 playerPos, double nowSec)
    {
        bool anyRespawn = false;
        foreach (var n in Nodes.Values)
        {
            if (!n.Alive && n.RespawnAt > 0 && nowSec >= n.RespawnAt)
            {
                n.Alive = true;
                n.Hp = n.MaxHp;
                n.RespawnAt = 0;
                anyRespawn = true;
            }
        }
        if (anyRespawn) RebuildVisualMultiMeshes();

        // Maintain StaticBody3D colliders within 75m of player so raycasts and movement collide cleanly
        foreach (var n in Nodes.Values)
        {
            float d = GameMath.Hypot(n.X - playerPos.X, n.Z - playerPos.Z);
            bool want = n.Alive && n.Type != "hemp" && d < 75f;
            bool has = _activeColliders.TryGetValue(n.Id, out var body);
            if (want && !has)
            {
                body = new StaticBody3D { Name = $"Col_{n.Id}", Position = new Vector3(n.X, n.Y, n.Z) };
                body.SetMeta("resource_node_id", n.Id);
                var cs = new CollisionShape3D();
                if (n.Type == "tree")
                {
                    cs.Shape = new CylinderShape3D { Radius = 0.42f * n.Scale, Height = 5.2f * n.Scale };
                    cs.Position = new Vector3(0f, 2.6f * n.Scale, 0f);
                }
                else
                {
                    cs.Shape = new SphereShape3D { Radius = 1.25f * n.Scale };
                    cs.Position = new Vector3(0f, 0.85f * n.Scale, 0f);
                }
                body.AddChild(cs);
                AddChild(body);
                _activeColliders[n.Id] = body;
            }
            else if (!want && has && body != null)
            {
                body.QueueFree();
                _activeColliders.Remove(n.Id);
            }
        }
    }

    public ResourceNodeState? FindNearestHemp(Vector3 pos, float maxDist = 2.6f)
    {
        ResourceNodeState? best = null;
        float bestD = maxDist;
        foreach (var n in Nodes.Values)
        {
            if (!n.Alive || n.Type != "hemp") continue;
            float d = pos.DistanceTo(new Vector3(n.X, n.Y + 0.5f, n.Z));
            if (d < bestD) { bestD = d; best = n; }
        }
        return best;
    }

    public (string ItemId, int Qty, bool Destroyed, bool WeakspotHit) DamageNode(string nodeId, ItemDef? tool, Vector3 hitPos, double nowSec, float gatherScale = 2f)
    {
        if (!Nodes.TryGetValue(nodeId, out var n) || !n.Alive)
            return ("", 0, false, false);

        if (n.Type == "hemp")
        {
            n.Alive = false;
            n.RespawnAt = nowSec + 180.0;
            RebuildVisualMultiMeshes();
            return ("cloth", (int)MathF.Ceiling(10f * gatherScale), true, false);
        }

        float power = 10f;
        if (tool?.HarvestPower != null)
            power = n.Type == "tree" ? tool.HarvestPower.Wood : tool.HarvestPower.Ore;
        if (power <= 0f) power = 10f;

        bool weakspotHit = false;
        if (n.Type == "tree")
        {
            var markerPos = new Vector3(
                n.X + MathF.Sin(n.WeakspotAngle) * 0.42f * n.Scale,
                n.Y + n.WeakspotHeight * n.Scale,
                n.Z + MathF.Cos(n.WeakspotAngle) * 0.42f * n.Scale);
            if (hitPos.DistanceTo(markerPos) < 0.72f || _weakspotNodeId == nodeId)
            {
                weakspotHit = true;
                power *= 1.85f;
                n.WeakspotAngle += 1.4f;
                n.WeakspotHeight = 1.0f + ((n.WeakspotHeight - 0.8f + 0.35f) % 0.9f);
            }
            _weakspotNodeId = nodeId;
            _weakspotXMarker.GlobalPosition = new Vector3(
                n.X + MathF.Sin(n.WeakspotAngle) * 0.39f * n.Scale,
                n.Y + n.WeakspotHeight * n.Scale,
                n.Z + MathF.Cos(n.WeakspotAngle) * 0.39f * n.Scale);
            _weakspotXMarker.LookAt(new Vector3(n.X, _weakspotXMarker.GlobalPosition.Y, n.Z), Vector3.Up);
            _weakspotXMarker.Visible = true;
        }

        n.Hp -= power;
        bool destroyed = n.Hp <= 0f;
        if (destroyed)
        {
            n.Alive = false;
            n.RespawnAt = nowSec + 240.0;
            if (_activeColliders.TryGetValue(n.Id, out var body))
            {
                body.QueueFree();
                _activeColliders.Remove(n.Id);
            }
            if (_weakspotNodeId == nodeId) _weakspotXMarker.Visible = false;
        }
        RebuildVisualMultiMeshes();

        string yieldId = n.Type switch
        {
            "tree" => "wood",
            "metal_node" => "metal_ore",
            "sulfur_node" => "sulfur_ore",
            "hqm_node" => "hqm_ore",
            _ => "stone",
        };
        int baseYield = n.Type == "tree" ? 28 : n.Type == "hqm_node" ? 6 : 22;
        float ratio = power / 25f;
        int qty = Math.Max(2, (int)MathF.Round(baseYield * ratio * gatherScale * (destroyed ? 1.5f : 1.0f)));
        return (yieldId, qty, destroyed, weakspotHit);
    }
}
