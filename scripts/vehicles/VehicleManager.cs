using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;
using IronfallGodot.Audio;
using IronfallGodot.Player;
using IronfallGodot.World;

namespace IronfallGodot.Vehicles;

public class VehicleUnit
{
    public string Id = "";
    public string Type = "car"; // car, boat
    public CharacterBody3D Body = null!;
    public float Fuel = 45f;
    public float MaxFuel = 100f;
    public float Hp = 300f;
    public float MaxHp = 300f;
    public float Speed;
    public float Yaw;
}

public partial class VehicleManager : Node3D
{
    public readonly Dictionary<string, VehicleUnit> Vehicles = new();
    public string? ActiveVehicleId { get; private set; }

    private PlayerController _player = null!;

    public override void _Ready()
    {
        _player = GetParent().GetNode<PlayerController>("PlayerController");
        SpawnVehicles();
    }

    private void SpawnVehicles()
    {
        // Roadside rusted sedans
        var carPts = new (float X, float Z)[]
        {
            (-20f, 118f), (-210f, 250f), (185f, 95f), (320f, 330f), (-220f, -485f), (255f, -230f)
        };
        int idx = 0;
        foreach (var (cx, cz) in carPts)
        {
            float cy = WorldNoise.GetTerrainHeight(cx, cz) + 0.1f;
            SpawnVehicle($"car_{++idx}", "car", new Vector3(cx, cy, cz));
        }

        // Coastal RHIB boats
        var boatPts = new (float X, float Z)[]
        {
            (-890f, 640f), (640f, 820f), (45f, 890f), (-520f, -890f)
        };
        foreach (var (bx, bz) in boatPts)
        {
            SpawnVehicle($"boat_{++idx}", "boat", new Vector3(bx, GameConstants.WaterLevel + 0.1f, bz));
        }
    }

    private void SpawnVehicle(string id, string type, Vector3 pos)
    {
        var body = new CharacterBody3D { Name = id, Position = pos };
        body.SetMeta("vehicle_id", id);
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = type == "car" ? new Vector3(2.1f, 1.5f, 4.4f) : new Vector3(2.2f, 1.1f, 5.0f) },
            Position = new Vector3(0f, 0.8f, 0f),
        });

        string path = $"res://assets/models/vehicles/{type}.glb";
        if (ResourceLoader.Exists(path) && ResourceLoader.Load<PackedScene>(path)?.Instantiate() is Node3D vis)
        {
            MaterialBank.Instance.ApplyMaterials(vis);
            body.AddChild(vis);
        }
        AddChild(body);

        Vehicles[id] = new VehicleUnit
        {
            Id = id, Type = type, Body = body,
            Fuel = 60f, MaxFuel = 100f,
            Hp = type == "car" ? 320f : 260f,
            MaxHp = type == "car" ? 320f : 260f,
        };
    }

    public bool TryToggleMount(string vehicleId)
    {
        if (ActiveVehicleId == vehicleId)
        {
            Dismount();
            return true;
        }
        if (ActiveVehicleId != null) return false;
        if (!Vehicles.TryGetValue(vehicleId, out var v)) return false;

        ActiveVehicleId = vehicleId;
        _player.ControlsLocked = true;
        _player.Visible = false;
        AudioManager.Instance.PlaySfx("car_start");
        return true;
    }

    public void Dismount()
    {
        if (ActiveVehicleId == null) return;
        if (Vehicles.TryGetValue(ActiveVehicleId, out var v))
            _player.TeleportTo(v.Body.GlobalPosition + v.Body.Transform.Basis.X * 2.1f + Vector3.Up * 0.4f);
        ActiveVehicleId = null;
        _player.ControlsLocked = false;
        _player.Visible = true;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (ActiveVehicleId != null && Input.IsActionJustPressed("interact"))
        {
            Dismount();
            return;
        }

        foreach (var v in Vehicles.Values)
        {
            bool driven = v.Id == ActiveVehicleId;
            float throttle = driven ? Input.GetAxis("move_backward", "move_forward") : 0f;
            float steer = driven ? Input.GetAxis("move_right", "move_left") : 0f;

            if (driven && MathF.Abs(throttle) > 0.05f && v.Fuel > 0f)
            {
                v.Fuel = MathF.Max(0f, v.Fuel - dt * 0.65f);
                float maxSpd = v.Type == "car" ? 21f : 16f;
                v.Speed = Mathf.Lerp(v.Speed, throttle * maxSpd, dt * 3.2f);
            }
            else
            {
                v.Speed = Mathf.Lerp(v.Speed, 0f, dt * 2.5f);
            }

            if (MathF.Abs(v.Speed) > 0.35f)
            {
                float dirSign = v.Speed >= 0f ? 1f : -1f;
                v.Yaw += steer * dirSign * dt * (v.Type == "car" ? 2.1f : 1.6f);
            }

            v.Body.Rotation = new Vector3(0f, v.Yaw, 0f);
            Vector3 forward = v.Body.Transform.Basis.Z;
            Vector3 vel = forward * v.Speed;

            if (v.Type == "boat")
            {
                var water = WorldNoise.GetWaterSurfaceAt(v.Body.GlobalPosition.X, v.Body.GlobalPosition.Z);
                float targetY = water.HasWater ? water.WaterY + 0.05f : WorldNoise.GetTerrainHeight(v.Body.GlobalPosition.X, v.Body.GlobalPosition.Z);
                vel.Y = (targetY - v.Body.GlobalPosition.Y) * 6f;
            }
            else
            {
                vel.Y = v.Body.IsOnFloor() ? -0.5f : v.Body.Velocity.Y - 19.6f * dt;
            }

            v.Body.Velocity = vel;
            v.Body.MoveAndSlide();

            if (v.Type == "car")
            {
                for (int i = 0; i < 4; i++)
                {
                    if (v.Body.FindChild($"wheel_{i}", true, false) is Node3D w)
                        w.RotateX(v.Speed * dt * 1.8f);
                }
            }
            else
            {
                if (v.Body.FindChild("propeller", true, false) is Node3D prop)
                    prop.RotateZ(MathF.Abs(v.Speed) * dt * 6f);
            }

            if (driven)
            {
                var seat = v.Body.FindChild("SeatPoint", true, false) as Node3D;
                _player.GlobalPosition = (seat?.GlobalPosition ?? v.Body.GlobalPosition + Vector3.Up * 1.2f) - new Vector3(0f, 1.1f, 0f);
                _player.Camera.GlobalPosition = _player.GlobalPosition + new Vector3(0f, 1.65f, 0f) - forward * 5.2f + Vector3.Up * 1.4f;
                _player.Camera.LookAt(v.Body.GlobalPosition + Vector3.Up * 1.0f, Vector3.Up);
            }
        }
    }
}
