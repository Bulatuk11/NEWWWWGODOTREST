using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;
using IronfallGodot.Audio;
using IronfallGodot.Player;
using IronfallGodot.World;

namespace IronfallGodot.Animals;

public class WildlifeUnit
{
    public string Id = "";
    public string Kind = "deer"; // deer, boar, wolf, bear
    public CharacterBody3D Body = null!;
    public Vector3 HomePos;
    public float Hp = 80f;
    public float MaxHp = 80f;
    public float AttackCooldown;
    public float WanderAngle;
    public float WanderTimer;
    public bool Aggro;
    public bool Alive = true;
    public double RespawnAt;
}

public partial class WildlifeManager : Node3D
{
    public readonly Dictionary<string, WildlifeUnit> Animals = new();
    private PlayerController _player = null!;
    private MonumentManager _monuments = null!;
    private readonly Random _rng = new();

    public override void _Ready()
    {
        var world = GetParent();
        _player = world.GetNode<PlayerController>("PlayerController");
        _monuments = world.GetNode<MonumentManager>("MonumentManager");
        SpawnWildlife();
    }

    private void SpawnWildlife()
    {
        int idCounter = 0;
        for (int i = 0; i < 95 && Animals.Count < 48; i++)
        {
            float x = (float)(_rng.NextDouble() * 1900.0 - 950.0);
            float z = (float)(_rng.NextDouble() * 1900.0 - 950.0);
            float y = WorldNoise.GetTerrainHeight(x, z);
            if (y < GameConstants.WaterLevel + 1.5f || WorldNoise.IsInSafeZone(x, z)) continue;

            string biome = WorldNoise.GetBiome(x, z);
            if (biome is "ocean" or "beach") continue;

            double r = _rng.NextDouble();
            string kind = biome is "snow" or "mountain"
                ? (r < 0.45 ? "bear" : "wolf")
                : (r < 0.35 ? "deer" : r < 0.65 ? "boar" : r < 0.85 ? "wolf" : "bear");

            float hp = kind switch { "bear" => 240f, "wolf" => 110f, "boar" => 95f, _ => 70f };
            string id = $"ani_{kind}_{++idCounter}";

            var body = new CharacterBody3D { Name = id, Position = new Vector3(x, y, z) };
            body.SetMeta("animal_id", id);
            body.AddChild(new CollisionShape3D
            {
                Shape = new SphereShape3D { Radius = kind == "bear" ? 0.95f : 0.65f },
                Position = new Vector3(0f, 0.7f, 0f),
            });

            string path = $"res://assets/models/animals/{kind}.glb";
            if (ResourceLoader.Exists(path) && ResourceLoader.Load<PackedScene>(path)?.Instantiate() is Node3D vis)
            {
                MaterialBank.Instance.ApplyMaterials(vis);
                body.AddChild(vis);
            }

            AddChild(body);
            Animals[id] = new WildlifeUnit
            {
                Id = id, Kind = kind, Body = body, HomePos = new Vector3(x, y, z), Hp = hp, MaxHp = hp, Alive = true,
            };
        }
    }

    public void DamageAnimal(string id, float dmg, double nowSec)
    {
        if (!Animals.TryGetValue(id, out var a) || !a.Alive) return;
        a.Hp -= dmg;
        a.Aggro = true;
        if (a.Hp <= 0f)
        {
            a.Alive = false;
            a.RespawnAt = nowSec + 210.0;
            a.Body.Visible = false;
            a.Body.ProcessMode = ProcessModeEnum.Disabled;

            _player.Vitals.AnimalsKilled++;
            _player.Vitals.GrantXp(28);
            EventBus.Instance.EmitHitmarker(true);

            var drops = new List<ItemStack?>
            {
                new() { ItemId = "raw_meat", Qty = a.Kind == "bear" ? 6 : 3 },
                new() { ItemId = "leather", Qty = a.Kind == "bear" ? 12 : 6 },
                new() { ItemId = "animal_fat", Qty = a.Kind == "bear" ? 10 : 4 },
                new() { ItemId = "bone_fragments", Qty = 8 },
            };
            _monuments.AddContainer(new ContainerState
            {
                Id = $"carcass_{Guid.NewGuid():N}"[..12],
                Type = "loot_bag",
                X = a.Body.GlobalPosition.X,
                Y = a.Body.GlobalPosition.Y,
                Z = a.Body.GlobalPosition.Z,
                Items = drops,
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

        foreach (var a in Animals.Values)
        {
            if (!a.Alive)
            {
                if (a.RespawnAt > 0 && nowSec >= a.RespawnAt)
                {
                    a.Alive = true;
                    a.Aggro = false;
                    a.Hp = a.MaxHp;
                    a.Body.Position = a.HomePos;
                    a.Body.Visible = true;
                    a.Body.ProcessMode = ProcessModeEnum.Inherit;
                }
                continue;
            }

            float dist = a.Body.GlobalPosition.DistanceTo(pPos);
            if (dist > 135f) continue;

            Vector3 vel = a.Body.Velocity;
            if (!a.Body.IsOnFloor()) vel.Y -= 19.6f * dt;

            bool hostile = a.Kind is "wolf" or "bear" || (a.Kind == "boar" && a.Aggro);
            if (a.Kind == "deer" && (dist < 16f || a.Aggro))
            {
                Vector3 away = (a.Body.GlobalPosition - pPos);
                away.Y = 0;
                away = away.Normalized();
                vel.X = away.X * 6.8f;
                vel.Z = away.Z * 6.8f;
                a.Body.LookAt(a.Body.GlobalPosition - away, Vector3.Up);
            }
            else if (hostile && (dist < 24f || a.Aggro) && _player.Vitals.Status == "alive")
            {
                Vector3 toP = pPos - a.Body.GlobalPosition;
                toP.Y = 0;
                if (toP.Length() > 1.75f)
                {
                    toP = toP.Normalized();
                    float spd = a.Kind == "wolf" ? 6.4f : a.Kind == "bear" ? 5.6f : 5.0f;
                    vel.X = toP.X * spd;
                    vel.Z = toP.Z * spd;
                    a.Body.LookAt(a.Body.GlobalPosition - toP, Vector3.Up);
                }
                else
                {
                    vel.X = 0; vel.Z = 0;
                    a.AttackCooldown -= dt;
                    if (a.AttackCooldown <= 0f)
                    {
                        a.AttackCooldown = 1.25f;
                        AudioManager.Instance.PlaySfx(a.Kind == "bear" ? "bear_roar" : "wolf_bite");
                        if (!_player.GodMode)
                        {
                            float dmg = a.Kind == "bear" ? 26f : a.Kind == "wolf" ? 16f : 11f;
                            _player.Vitals.TakeDamage(dmg, _player.Inventory, a.Kind, true);
                        }
                    }
                }
            }
            else
            {
                a.WanderTimer -= dt;
                if (a.WanderTimer <= 0f)
                {
                    a.WanderTimer = 3f + (float)_rng.NextDouble() * 4f;
                    a.WanderAngle = (float)(_rng.NextDouble() * Math.PI * 2.0);
                }
                Vector3 dir = new(MathF.Cos(a.WanderAngle), 0f, MathF.Sin(a.WanderAngle));
                vel.X = dir.X * 1.6f;
                vel.Z = dir.Z * 1.6f;
            }

            a.Body.Velocity = vel;
            a.Body.MoveAndSlide();
        }
    }
}
