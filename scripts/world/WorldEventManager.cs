using Godot;
using System;
using IronfallGodot.Core;
using IronfallGodot.Audio;

namespace IronfallGodot.World;

public partial class WorldEventManager : Node3D
{
    private MonumentManager _monuments = null!;
    private Node3D? _cargoPlane;
    private Vector3 _planeVel;
    private float _planeDropAt;
    private bool _planeDropped;

    private Node3D? _patrolHeli;
    private float _heliAngle;
    private float _heliHp = 1800f;
    private bool _heliActive;

    private float _nextAirdropIn = 180f;
    private float _nextHeliIn = 320f;
    private float _nextLockedCrateIn = 240f;
    private readonly Random _rng = new();

    public Vector3? ActiveAirdropMapPos { get; private set; }
    public Vector3? ActiveHeliMapPos => _heliActive && _patrolHeli != null ? _patrolHeli.GlobalPosition : null;
    public Vector3? ActiveLockedCrateMapPos { get; private set; }
    public bool OilRigAlarmActive { get; private set; }

    public override void _Ready()
    {
        _monuments = GetParent().GetNode<MonumentManager>("MonumentManager");
    }

    public void TriggerAirDrop(Vector3? targetPos = null)
    {
        if (_cargoPlane != null) _cargoPlane.QueueFree();
        Vector3 dropTarget = targetPos ?? new Vector3(
            (float)(_rng.NextDouble() * 1100.0 - 550.0),
            0f,
            (float)(_rng.NextDouble() * 1100.0 - 550.0));
        float gy = MathF.Max(2f, WorldNoise.GetTerrainHeight(dropTarget.X, dropTarget.Z));
        dropTarget.Y = gy;

        var startPos = dropTarget + new Vector3(-700f, 145f, -200f);
        _planeVel = new Vector3(48f, 0f, 13.7f);
        _planeDropAt = 14.5f;
        _planeDropped = false;

        _cargoPlane = new Node3D { Name = "CargoPlane", Position = startPos };
        var body = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(14f, 3.2f, 3.4f) },
            MaterialOverride = MaterialBank.Instance.GetBankMaterial("crateMilitary"),
        };
        var wing = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(3.6f, 0.35f, 22f) },
            MaterialOverride = MaterialBank.Instance.GetBankMaterial("darkSteel"),
        };
        _cargoPlane.AddChild(body);
        _cargoPlane.AddChild(wing);
        AddChild(_cargoPlane);
        ActiveAirdropMapPos = dropTarget;
        EventBus.Instance.EmitWorldEventBanner($"ГРУЗОВОЙ САМОЛЁТ сбрасывает AirDrop в квадрате {WorldNoise.GetMapGridCoord(dropTarget.X, dropTarget.Z)}!", 7f);
    }

    public void TriggerPatrolHeli()
    {
        if (_patrolHeli != null) _patrolHeli.QueueFree();
        string path = "res://assets/models/vehicles/helicopter.glb";
        _patrolHeli = ResourceLoader.Exists(path)
            ? ResourceLoader.Load<PackedScene>(path)?.Instantiate() as Node3D
            : new Node3D();
        if (_patrolHeli == null) return;
        MaterialBank.Instance.ApplyMaterials(_patrolHeli);
        _patrolHeli.Name = "PatrolHelicopter";
        _heliAngle = 0f;
        _heliHp = 1800f;
        _heliActive = true;
        AddChild(_patrolHeli);
        EventBus.Instance.EmitWorldEventBanner("ВНИМАНИЕ: Патрульный вертолёт вошёл в воздушное пространство острова!", 7f);
    }

    public void DamagePatrolHeli(float dmg)
    {
        if (!_heliActive || _patrolHeli == null) return;
        _heliHp -= dmg;
        if (_heliHp <= 0f)
        {
            Vector3 crash = _patrolHeli.GlobalPosition;
            crash.Y = MathF.Max(1f, WorldNoise.GetTerrainHeight(crash.X, crash.Z));
            AudioManager.Instance.PlayExplosion(crash);
            _monuments.AddContainer(new ContainerState
            {
                Id = $"heli_crate_{Guid.NewGuid():N}"[..12],
                Type = "crate_elite",
                X = crash.X, Y = crash.Y, Z = crash.Z,
                Items = GameData.Instance.RollLoot("crate_elite"),
            });
            _patrolHeli.QueueFree();
            _patrolHeli = null;
            _heliActive = false;
            EventBus.Instance.EmitWorldEventBanner("Патрульный вертолёт сбит! Элитный груз на месте крушения.", 7f);
        }
    }

    public void TriggerLockedCrate()
    {
        var candidates = GameData.Instance.Pois.FindAll(p => p.Type is "airfield" or "train_yard" or "water_treatment" or "launch_site" or "oil_rig");
        if (candidates.Count == 0) return;
        var poi = candidates[_rng.Next(candidates.Count)];
        float y = poi.Type == "oil_rig" ? 9.5f : WorldNoise.GetTerrainHeight(poi.X, poi.Z);
        var crate = new ContainerState
        {
            Id = $"locked_{poi.Id}_{Guid.NewGuid():N}"[..14],
            Type = "crate_elite",
            X = poi.X + 2f, Y = y, Z = poi.Z + 2f,
            Items = GameData.Instance.RollLoot("crate_elite"),
            LockedUntil = Time.GetTicksMsec() / 1000.0 + 90.0,
        };
        _monuments.AddContainer(crate);
        ActiveLockedCrateMapPos = new Vector3(crate.X, crate.Y, crate.Z);
        EventBus.Instance.EmitWorldEventBanner($"Заблокированный ящик сброшен на {poi.Name} ({WorldNoise.GetMapGridCoord(poi.X, poi.Z)})!", 7f);
    }

    public void ActivateOilRigEvent()
    {
        OilRigAlarmActive = true;
        EventBus.Instance.EmitWorldEventBanner("ТРЕВОГА НЕФТЕВЫШКИ: Тяжёлые учёные вызваны на вертолётную площадку!", 7f);
        TriggerLockedCrate();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        _nextAirdropIn -= dt;
        if (_nextAirdropIn <= 0f) { _nextAirdropIn = 420f; TriggerAirDrop(); }

        _nextHeliIn -= dt;
        if (_nextHeliIn <= 0f) { _nextHeliIn = 600f; TriggerPatrolHeli(); }

        _nextLockedCrateIn -= dt;
        if (_nextLockedCrateIn <= 0f) { _nextLockedCrateIn = 480f; TriggerLockedCrate(); }

        if (_cargoPlane != null)
        {
            _cargoPlane.Position += _planeVel * dt;
            _planeDropAt -= dt;
            if (!_planeDropped && _planeDropAt <= 0f && ActiveAirdropMapPos.HasValue)
            {
                _planeDropped = true;
                var pos = ActiveAirdropMapPos.Value;
                _monuments.AddContainer(new ContainerState
                {
                    Id = $"airdrop_{Guid.NewGuid():N}"[..12],
                    Type = "airdrop",
                    X = pos.X, Y = pos.Y, Z = pos.Z,
                    Items = GameData.Instance.RollLoot("airdrop"),
                });
            }
            if (_cargoPlane.Position.Length() > 2200f)
            {
                _cargoPlane.QueueFree();
                _cargoPlane = null;
            }
        }

        if (_heliActive && _patrolHeli != null)
        {
            _heliAngle += dt * 0.09f;
            float rx = MathF.Cos(_heliAngle) * 520f;
            float rz = MathF.Sin(_heliAngle) * 520f;
            float ry = MathF.Max(46f, WorldNoise.GetTerrainHeight(rx, rz) + 38f);
            Vector3 nextPos = new(rx, ry, rz);
            _patrolHeli.LookAtFromPosition(_patrolHeli.Position, nextPos, Vector3.Up);
            _patrolHeli.Position = nextPos;

            var mainR = _patrolHeli.FindChild("mainRotor", true, false) as Node3D;
            var tailR = _patrolHeli.FindChild("tailRotor", true, false) as Node3D;
            if (mainR != null) mainR.RotateY(dt * 24f);
            if (tailR != null) tailR.RotateX(dt * 30f);
        }
    }
}
