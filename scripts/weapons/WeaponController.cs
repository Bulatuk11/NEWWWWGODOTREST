using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;
using IronfallGodot.Audio;
using IronfallGodot.Player;
using IronfallGodot.World;

namespace IronfallGodot.Weapons;

public partial class WeaponController : Node
{
    public struct ProjectileBody
    {
        public Node3D Node;
        public Vector3 Velocity;
        public float Damage;
        public float StructureDamage;
        public float SplashRadius;
        public bool IsExplosive;
        public float Life;
        public string OwnerId;
    }

    public struct TimedExplosiveBody
    {
        public Node3D Node;
        public float FuseLeft;
        public float Damage;
        public float SplashRadius;
        public string ItemId;
    }

    private PlayerController _player = null!;
    private float _cooldown;
    private float _reloadLeft;
    private bool _isReloading;
    private float _recoilPitchKick;
    private readonly Random _rng = new();

    public readonly List<ProjectileBody> Projectiles = new();
    public readonly List<TimedExplosiveBody> TimedExplosives = new();

    public event Action<Vector3, Vector3, Node?, float, float, bool>? OnHitImpact; // point, normal, collider, playerDmg, structDmg, isExplosive
    public event Action<string, Vector3, ItemDef>? OnMeleeHitResource; // nodeId, hitPos, toolDef

    public bool IsReloading => _isReloading;

    public override void _Ready()
    {
        _player = GetParent<PlayerController>();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (_cooldown > 0f) _cooldown = MathF.Max(0f, _cooldown - dt);

        if (_recoilPitchKick > 0f)
        {
            float rec = MathF.Min(_recoilPitchKick, dt * 0.25f);
            _recoilPitchKick -= rec;
        }

        if (_isReloading)
        {
            _reloadLeft -= dt;
            if (_reloadLeft <= 0f)
            {
                _isReloading = false;
                CompleteReload();
            }
        }

        UpdateProjectiles(dt);
        UpdateTimedExplosives(dt);

        if (_player.ControlsLocked || _player.Vitals.Status != "alive") return;

        var activeStack = _player.Inventory.GetActiveHotbarStack();
        var activeDef = activeStack != null ? GameData.Instance.GetItem(activeStack.ItemId) : null;

        if (Input.IsActionJustPressed("reload") && activeDef?.IsRanged == true && !_isReloading)
            StartReload(activeStack!, activeDef);

        if (activeDef != null)
        {
            bool autoFire = activeDef.Id is "assault_rifle" or "lr300" or "smg" or "mp5" or "jackhammer";
            bool wantFire = autoFire ? Input.IsActionPressed("fire") : Input.IsActionJustPressed("fire");
            if (wantFire && _cooldown <= 0f && !_isReloading)
                ExecutePrimaryAction(activeStack!, activeDef);
        }
    }

    private void StartReload(ItemStack stack, ItemDef def)
    {
        if (string.IsNullOrEmpty(def.AmmoId)) return;
        var eff = GameData.Instance.GetEffectiveWeaponStats(def, stack.Attachments);
        int curAmmo = stack.Ammo ?? 0;
        if (curAmmo >= eff.MagSize) return;
        if (_player.Inventory.CountItem(def.AmmoId) <= 0)
        {
            EventBus.Instance.EmitNotification("Нет патронов", $"Требуется: {GameData.Instance.GetItem(def.AmmoId)?.Name ?? def.AmmoId}", "warn");
            return;
        }
        _isReloading = true;
        _reloadLeft = eff.ReloadTime;
        _player.Viewmodel.TriggerReload(eff.ReloadTime);
        AudioManager.Instance.PlayWeaponReload(def.Id);
    }

    private void CompleteReload()
    {
        var stack = _player.Inventory.GetActiveHotbarStack();
        var def = stack != null ? GameData.Instance.GetItem(stack.ItemId) : null;
        if (stack == null || def?.AmmoId == null) return;
        var eff = GameData.Instance.GetEffectiveWeaponStats(def, stack.Attachments);
        int needed = eff.MagSize - (stack.Ammo ?? 0);
        if (needed <= 0) return;
        int avail = Math.Min(needed, _player.Inventory.CountItem(def.AmmoId));
        if (avail > 0 && _player.Inventory.ConsumeItem(def.AmmoId, avail))
        {
            stack.Ammo = (stack.Ammo ?? 0) + avail;
            EventBus.Instance.EmitInventoryChanged();
        }
    }

    private void ExecutePrimaryAction(ItemStack stack, ItemDef def)
    {
        // Consumables / Medical
        if (def.Category is "consumable" or "medical")
        {
            if (_player.Vitals.UseConsumableOrMedical(def))
            {
                _cooldown = 0.8f;
                _player.Viewmodel.TriggerSwing(0.55f);
                AudioManager.Instance.PlaySfx(def.Category == "medical" ? "heal" : "eat");
                stack.Qty -= 1;
                if (stack.Qty <= 0)
                    _player.Inventory.SetSlot("hotbar", _player.Inventory.SelectedHotbarIndex, null);
                EventBus.Instance.EmitInventoryChanged();
                EventBus.Instance.EmitHotbarSlotSelected(_player.Inventory.SelectedHotbarIndex);
            }
            return;
        }

        // Thrown / Placed Explosives (C4 / Satchel)
        if (def.IsExplosive == true && def.Id is "c4_explosive" or "satchel_charge")
        {
            DeployTimedExplosive(stack, def);
            _cooldown = 1.0f;
            return;
        }

        // Melee / Tools
        if (def.IsMelee == true || def.Category == "tool")
        {
            if (def.Id is "building_plan" or "hammer") return; // Handled by BuildingManager
            _cooldown = def.FireRate ?? 0.65f;
            _player.Viewmodel.TriggerSwing(_cooldown * 0.85f);
            AudioManager.Instance.PlaySfx("swing");

            var space = _player.GetWorld3D().DirectSpaceState;
            Vector3 from = _player.Camera.GlobalPosition;
            Vector3 dir = -_player.Camera.GlobalTransform.Basis.Z;
            Vector3 to = from + dir * (def.Range ?? 2.6f);
            var query = PhysicsRayQueryParameters3D.Create(from, to);
            query.Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() };
            var hit = space.IntersectRay(query);
            if (hit.Count > 0)
            {
                var hitPos = (Vector3)hit["position"];
                var hitNorm = (Vector3)hit["normal"];
                var col = hit["collider"].AsGodotObject() as Node;
                if (col != null && col.HasMeta("resource_node_id"))
                {
                    string nodeId = col.GetMeta("resource_node_id").AsString();
                    OnMeleeHitResource?.Invoke(nodeId, hitPos, def);
                }
                else
                {
                    OnHitImpact?.Invoke(hitPos, hitNorm, col, def.Damage ?? 15f, def.StructureDamage ?? 2f, false);
                }
                SpawnImpactSpark(hitPos, hitNorm);
            }
            return;
        }

        // Ranged Weapons
        if (def.IsRanged == true)
        {
            var eff = GameData.Instance.GetEffectiveWeaponStats(def, stack.Attachments);
            int curAmmo = stack.Ammo ?? 0;
            if (curAmmo <= 0)
            {
                AudioManager.Instance.PlaySfx("dry_fire");
                StartReload(stack, def);
                _cooldown = 0.3f;
                return;
            }

            stack.Ammo = curAmmo - 1;
            _cooldown = eff.FireRate;
            _player.Viewmodel.TriggerRecoil(eff.Recoil * 1.4f);
            AudioManager.Instance.PlayWeaponShot(def.Id, eff.IsSuppressed, _player.Camera.GlobalPosition);
            EventBus.Instance.EmitInventoryChanged();

            Vector3 origin = _player.Camera.GlobalPosition;
            Vector3 forward = -_player.Camera.GlobalTransform.Basis.Z;

            if (def.ProjectileSpeed is > 0)
            {
                SpawnProjectile(def, eff, origin + forward * 0.6f, forward);
                return;
            }

            int pellets = def.PelletCount ?? 1;
            float spread = eff.Spread * (_player.IsAiming ? 0.35f : 1.0f);
            var space = _player.GetWorld3D().DirectSpaceState;

            for (int p = 0; p < pellets; p++)
            {
                float sx = (float)(_rng.NextDouble() * 2.0 - 1.0) * spread;
                float sy = (float)(_rng.NextDouble() * 2.0 - 1.0) * spread;
                Vector3 dir = (forward + _player.Camera.GlobalTransform.Basis.X * sx + _player.Camera.GlobalTransform.Basis.Y * sy).Normalized();
                Vector3 end = origin + dir * eff.Range;

                var query = PhysicsRayQueryParameters3D.Create(origin, end);
                query.Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() };
                var hit = space.IntersectRay(query);
                Vector3 tracerEnd = end;

                if (hit.Count > 0)
                {
                    tracerEnd = (Vector3)hit["position"];
                    var hitNorm = (Vector3)hit["normal"];
                    var col = hit["collider"].AsGodotObject() as Node;
                    float dmg = eff.Damage / MathF.Max(1f, pellets * 0.7f);
                    OnHitImpact?.Invoke(tracerEnd, hitNorm, col, dmg, def.StructureDamage ?? 1f, false);
                    SpawnImpactSpark(tracerEnd, hitNorm);
                }
                SpawnBulletTracer(origin + forward * 0.55f + _player.Camera.GlobalTransform.Basis.X * 0.14f - _player.Camera.GlobalTransform.Basis.Y * 0.08f, tracerEnd);
            }
        }
    }

    private void SpawnProjectile(ItemDef def, EffectiveWeaponStats eff, Vector3 pos, Vector3 dir)
    {
        var mesh = new MeshInstance3D
        {
            Mesh = def.Id == "rocket_launcher"
                ? new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.04f, Height = 0.45f }
                : new CylinderMesh { TopRadius = 0.01f, BottomRadius = 0.01f, Height = 0.52f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = def.Id == "rocket_launcher" ? new Color(0.75f, 0.3f, 0.1f) : new Color(0.82f, 0.68f, 0.44f),
            },
            Position = pos,
        };
        GetTree().CurrentScene.AddChild(mesh);
        mesh.LookAt(pos + dir, Vector3.Up);
        mesh.RotateObjectLocal(Vector3.Right, MathF.PI * 0.5f);

        Projectiles.Add(new ProjectileBody
        {
            Node = mesh,
            Velocity = dir * (def.ProjectileSpeed ?? 55f),
            Damage = eff.Damage,
            StructureDamage = def.StructureDamage ?? 350f,
            SplashRadius = def.SplashRadius ?? 0f,
            IsExplosive = def.Id == "rocket_launcher",
            Life = 6.0f,
            OwnerId = "local_player",
        });
    }

    private void DeployTimedExplosive(ItemStack stack, ItemDef def)
    {
        var space = _player.GetWorld3D().DirectSpaceState;
        Vector3 from = _player.Camera.GlobalPosition;
        Vector3 to = from - _player.Camera.GlobalTransform.Basis.Z * 3.8f;
        var q = PhysicsRayQueryParameters3D.Create(from, to);
        q.Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() };
        var hit = space.IntersectRay(q);
        Vector3 placePos = hit.Count > 0 ? (Vector3)hit["position"] + ((Vector3)hit["normal"]) * 0.08f : to;

        Node3D expNode;
        string path = $"res://assets/models/weapons/{def.Id}.glb";
        if (ResourceLoader.Exists(path) && ResourceLoader.Load<PackedScene>(path)?.Instantiate() is Node3D loaded)
        {
            MaterialBank.Instance.ApplyMaterials(loaded);
            expNode = loaded;
        }
        else
        {
            expNode = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.24f, 0.14f, 0.32f) } };
        }
        expNode.Position = placePos;
        GetTree().CurrentScene.AddChild(expNode);

        TimedExplosives.Add(new TimedExplosiveBody
        {
            Node = expNode,
            FuseLeft = def.Id == "c4_explosive" ? 8.5f : 5.5f,
            Damage = def.Damage ?? 450f,
            SplashRadius = def.SplashRadius ?? 4.8f,
            ItemId = def.Id,
        });

        stack.Qty -= 1;
        if (stack.Qty <= 0)
            _player.Inventory.SetSlot("hotbar", _player.Inventory.SelectedHotbarIndex, null);
        EventBus.Instance.EmitInventoryChanged();
        EventBus.Instance.EmitHotbarSlotSelected(_player.Inventory.SelectedHotbarIndex);
        AudioManager.Instance.PlaySfx("beep");
    }

    private void UpdateProjectiles(float dt)
    {
        var space = _player.GetWorld3D().DirectSpaceState;
        for (int i = Projectiles.Count - 1; i >= 0; i--)
        {
            var p = Projectiles[i];
            p.Life -= dt;
            p.Velocity.Y -= (p.IsExplosive ? 3.5f : 9.8f) * dt;
            Vector3 from = p.Node.GlobalPosition;
            Vector3 next = from + p.Velocity * dt;
            var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, next));
            if (hit.Count > 0 || p.Life <= 0f)
            {
                Vector3 hitPos = hit.Count > 0 ? (Vector3)hit["position"] : next;
                Vector3 hitNorm = hit.Count > 0 ? (Vector3)hit["normal"] : Vector3.Up;
                Node? col = hit.Count > 0 ? hit["collider"].AsGodotObject() as Node : null;
                OnHitImpact?.Invoke(hitPos, hitNorm, col, p.Damage, p.StructureDamage, p.IsExplosive);
                if (p.IsExplosive) AudioManager.Instance.PlayExplosion(hitPos);
                SpawnImpactSpark(hitPos, hitNorm, p.IsExplosive ? 1.8f : 0.4f);
                p.Node.QueueFree();
                Projectiles.RemoveAt(i);
            }
            else
            {
                p.Node.GlobalPosition = next;
                Projectiles[i] = p;
            }
        }
    }

    private void UpdateTimedExplosives(float dt)
    {
        for (int i = TimedExplosives.Count - 1; i >= 0; i--)
        {
            var e = TimedExplosives[i];
            e.FuseLeft -= dt;
            if (e.FuseLeft <= 0f)
            {
                Vector3 pos = e.Node.GlobalPosition;
                OnHitImpact?.Invoke(pos, Vector3.Up, null, e.Damage, e.Damage, true);
                AudioManager.Instance.PlayExplosion(pos);
                SpawnImpactSpark(pos, Vector3.Up, 2.4f);
                e.Node.QueueFree();
                TimedExplosives.RemoveAt(i);
            }
            else
            {
                TimedExplosives[i] = e;
            }
        }
    }

    private void SpawnBulletTracer(Vector3 start, Vector3 end)
    {
        float len = start.DistanceTo(end);
        if (len < 0.2f) return;
        var line = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.008f, BottomRadius = 0.008f, Height = MathF.Min(len, 18f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.9f, 0.55f, 0.8f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        };
        GetTree().CurrentScene.AddChild(line);
        Vector3 mid = start.Lerp(end, 0.35f);
        line.GlobalPosition = mid;
        line.LookAt(end, Vector3.Up);
        line.RotateObjectLocal(Vector3.Right, MathF.PI * 0.5f);
        GetTree().CreateTimer(0.055).Timeout += () => { if (GodotObject.IsInstanceValid(line)) line.QueueFree(); };
    }

    private void SpawnImpactSpark(Vector3 pos, Vector3 norm, float scale = 0.3f)
    {
        var spark = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.12f * scale, Height = 0.24f * scale },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.72f, 0.28f, 0.85f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
            Position = pos + norm * 0.04f,
        };
        GetTree().CurrentScene.AddChild(spark);
        GetTree().CreateTimer(0.12).Timeout += () => { if (GodotObject.IsInstanceValid(spark)) spark.QueueFree(); };
    }
}
