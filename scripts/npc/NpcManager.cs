using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;
using IronfallGodot.Audio;
using IronfallGodot.Player;
using IronfallGodot.World;

namespace IronfallGodot.Npc;

public class NpcUnit
{
    public string Id = "";
    public string Role = "scientist"; // guard, patrol, scientist, heavy_scientist, trader, boss
    public string Name = "Учёный";
    public CharacterBody3D Body = null!;
    public Vector3 HomePos;
    public float Hp = 120f;
    public float MaxHp = 120f;
    public float FireCooldown;
    public float PatrolAngle;
    public bool Alive = true;
    public double RespawnAt;
}

public partial class NpcManager : Node3D
{
    public readonly Dictionary<string, NpcUnit> Units = new();
    private PlayerController _player = null!;
    private MonumentManager _monuments = null!;
    private readonly Random _rng = new();

    public override void _Ready()
    {
        var world = GetParent();
        _player = world.GetNode<PlayerController>("PlayerController");
        _monuments = world.GetNode<MonumentManager>("MonumentManager");
        SpawnMonumentNpcs();
    }

    private void SpawnMonumentNpcs()
    {
        int idx = 0;
        foreach (var poi in GameData.Instance.Pois)
        {
            if (poi.Type is "outpost" or "bandit_camp" or "fishing_village" or "settlement")
            {
                SpawnNpc($"npc_{++idx}", "trader", "Торговец", new Vector3(poi.X + 2.2f, WorldNoise.GetTerrainHeight(poi.X + 2.2f, poi.Z + 1.5f), poi.Z + 1.5f), 250f);
                SpawnNpc($"npc_{++idx}", "guard", "Охранник", new Vector3(poi.X - 6f, WorldNoise.GetTerrainHeight(poi.X - 6f, poi.Z - 4f), poi.Z - 4f), 200f);
            }
            else if (poi.Type is "military_base" or "launch_site" or "missile_silo" or "oil_rig")
            {
                string role = poi.Type == "oil_rig" ? "heavy_scientist" : "scientist";
                float hp = role == "heavy_scientist" ? 260f : 120f;
                for (int k = 0; k < 3; k++)
                {
                    float ang = k * 2.1f;
                    float x = poi.X + MathF.Cos(ang) * 14f;
                    float z = poi.Z + MathF.Sin(ang) * 14f;
                    float y = poi.Type == "oil_rig" ? 9.2f : WorldNoise.GetTerrainHeight(x, z);
                    SpawnNpc($"npc_{++idx}", role, role == "heavy_scientist" ? "Тяжёлый учёный" : "Учёный", new Vector3(x, y, z), hp);
                }
                if (poi.Type == "military_base")
                    SpawnNpc($"npc_{++idx}", "boss", "Командир базы", new Vector3(poi.X, WorldNoise.GetTerrainHeight(poi.X, poi.Z), poi.Z), 420f);
            }
            else if (poi.Type is "airfield" or "train_yard" or "water_treatment" or "power_plant")
            {
                for (int k = 0; k < 2; k++)
                {
                    float x = poi.X + (k == 0 ? 10f : -10f);
                    float z = poi.Z + (k == 0 ? -8f : 8f);
                    SpawnNpc($"npc_{++idx}", "patrol", "Патрульный", new Vector3(x, WorldNoise.GetTerrainHeight(x, z), z), 110f);
                }
            }
        }
    }

    private void SpawnNpc(string id, string role, string name, Vector3 pos, float hp)
    {
        var body = new CharacterBody3D { Name = id, Position = pos };
        body.SetMeta("npc_id", id);
        body.AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.38f, Height = 1.78f },
            Position = new Vector3(0f, 0.9f, 0f),
        });

        string path = $"res://assets/models/characters/npc_{role}.glb";
        Node3D? vis = ResourceLoader.Exists(path) ? ResourceLoader.Load<PackedScene>(path)?.Instantiate() as Node3D : null;
        if (vis != null)
        {
            MaterialBank.Instance.ApplyMaterials(vis);
            body.AddChild(vis);
        }

        AddChild(body);
        Units[id] = new NpcUnit
        {
            Id = id, Role = role, Name = name, Body = body, HomePos = pos, Hp = hp, MaxHp = hp, Alive = true,
        };
    }

    public void DamageNpc(string id, float dmg, double nowSec)
    {
        if (!Units.TryGetValue(id, out var u) || !u.Alive) return;
        if (u.Role == "trader") return; // Safe zone traders are invulnerable

        u.Hp -= dmg;
        if (u.Hp <= 0f)
        {
            u.Alive = false;
            u.RespawnAt = nowSec + 240.0;
            u.Body.Visible = false;
            u.Body.ProcessMode = ProcessModeEnum.Disabled;

            _player.Vitals.NpcsKilled++;
            _player.Vitals.GrantXp(45);
            EventBus.Instance.EmitKillFeed(GameConfig.Instance.Current.PlayerName, u.Name);
            EventBus.Instance.EmitHitmarker(true);

            _monuments.AddContainer(new ContainerState
            {
                Id = $"npc_loot_{Guid.NewGuid():N}"[..12],
                Type = u.Role is "heavy_scientist" or "boss" ? "crate_military" : "loot_bag",
                X = u.Body.GlobalPosition.X,
                Y = u.Body.GlobalPosition.Y,
                Z = u.Body.GlobalPosition.Z,
                Items = GameData.Instance.RollLoot(u.Role is "heavy_scientist" or "boss" ? "crate_military" : "crate_component"),
            });
        }
        else
        {
            EventBus.Instance.EmitHitmarker(false);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        double nowSec = Time.GetTicksMsec() / 1000.0;
        Vector3 pPos = _player.GlobalPosition;

        foreach (var u in Units.Values)
        {
            if (!u.Alive)
            {
                if (u.RespawnAt > 0 && nowSec >= u.RespawnAt)
                {
                    u.Alive = true;
                    u.Hp = u.MaxHp;
                    u.Body.Position = u.HomePos;
                    u.Body.Visible = true;
                    u.Body.ProcessMode = ProcessModeEnum.Inherit;
                }
                continue;
            }

            float distToPlayer = u.Body.GlobalPosition.DistanceTo(pPos);
            if (distToPlayer > 140f) continue;

            if (u.Role == "trader")
            {
                if (distToPlayer < 12f)
                    u.Body.LookAt(new Vector3(pPos.X, u.Body.GlobalPosition.Y, pPos.Z), Vector3.Up);
                continue;
            }

            bool isHostile = u.Role != "guard";
            if (isHostile && distToPlayer < 42f && _player.Vitals.Status == "alive")
            {
                u.Body.LookAt(new Vector3(pPos.X, u.Body.GlobalPosition.Y, pPos.Z), Vector3.Up);
                Vector3 vel = u.Body.Velocity;
                if (!u.Body.IsOnFloor()) vel.Y -= 19.6f * dt;
                if (distToPlayer > 11f)
                {
                    Vector3 dir = (pPos - u.Body.GlobalPosition);
                    dir.Y = 0;
                    dir = dir.Normalized();
                    vel.X = dir.X * 3.8f;
                    vel.Z = dir.Z * 3.8f;
                }
                else
                {
                    vel.X = 0f; vel.Z = 0f;
                }
                u.Body.Velocity = vel;
                u.Body.MoveAndSlide();

                u.FireCooldown -= dt;
                if (u.FireCooldown <= 0f && distToPlayer < 36f)
                {
                    u.FireCooldown = u.Role == "heavy_scientist" ? 0.25f : 0.75f;
                    AudioManager.Instance.PlayWeaponShot("mp5", false, u.Body.GlobalPosition);
                    if (!_player.GodMode && _rng.NextDouble() < 0.42)
                    {
                        float dmg = u.Role == "boss" ? 14f : u.Role == "heavy_scientist" ? 11f : 7f;
                        _player.Vitals.TakeDamage(dmg, _player.Inventory, u.Name, true);
                    }
                }
            }
            else
            {
                u.PatrolAngle += dt * 0.4f;
                Vector3 target = u.HomePos + new Vector3(MathF.Cos(u.PatrolAngle) * 6f, 0f, MathF.Sin(u.PatrolAngle) * 6f);
                Vector3 dir = target - u.Body.GlobalPosition;
                dir.Y = 0;
                Vector3 vel = u.Body.Velocity;
                if (!u.Body.IsOnFloor()) vel.Y -= 19.6f * dt;
                if (dir.Length() > 0.6f)
                {
                    dir = dir.Normalized();
                    vel.X = dir.X * 2.1f;
                    vel.Z = dir.Z * 2.1f;
                    u.Body.LookAt(u.Body.GlobalPosition + dir, Vector3.Up);
                }
                else
                {
                    vel.X = 0; vel.Z = 0;
                }
                u.Body.Velocity = vel;
                u.Body.MoveAndSlide();
            }
        }
    }
}
