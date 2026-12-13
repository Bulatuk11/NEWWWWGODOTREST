using Godot;
using System;
using IronfallGodot.Core;
using IronfallGodot.Audio;
using IronfallGodot.Inventory;
using IronfallGodot.World;

namespace IronfallGodot.Player;

public partial class PlayerController : CharacterBody3D
{
    public const float WalkSpeed = 5.6f;
    public const float SprintSpeed = 8.4f;
    public const float CrouchSpeed = 3.1f;
    public const float SwimSpeed = 4.3f;
    public const float JumpVelocity = 6.9f;
    public const float Gravity = 19.6f;

    public Camera3D Camera { get; private set; } = null!;
    public FirstPersonViewmodel Viewmodel { get; private set; } = null!;
    public PlayerVitals Vitals { get; private set; } = null!;
    public InventorySystem Inventory { get; private set; } = null!;
    public RayCast3D InteractRay { get; private set; } = null!;

    public bool IsThirdPerson { get; private set; }
    public bool IsCrouching { get; private set; }
    public bool IsSprinting { get; private set; }
    public bool IsAiming { get; private set; }
    public bool InWater { get; private set; }
    public bool HeadUnderWater { get; private set; }
    public bool ControlsLocked { get; set; }
    public bool GodMode { get; set; }
    public bool NoclipMode { get; set; }

    public float BodyYaw { get; private set; }
    public float LookPitch { get; private set; }
    public float FreeLookYawOffset { get; private set; }

    private Node3D _headPivot = null!;
    private CollisionShape3D _colShape = null!;
    private CapsuleShape3D _capsule = null!;
    private Node3D? _thirdPersonRig;
    private float _footstepTimer;
    private float _netSyncTimer;
    private string _lastPoiName = "";

    public override void _Ready()
    {
        Vitals = GetNode<PlayerVitals>("PlayerVitals");
        Inventory = GetNode<InventorySystem>("InventorySystem");
        _headPivot = GetNode<Node3D>("HeadPivot");
        Camera = GetNode<Camera3D>("HeadPivot/Camera3D");
        Viewmodel = GetNode<FirstPersonViewmodel>("HeadPivot/Camera3D/FirstPersonViewmodel");
        InteractRay = GetNode<RayCast3D>("HeadPivot/Camera3D/InteractRay");
        _colShape = GetNode<CollisionShape3D>("CollisionShape3D");
        _capsule = (CapsuleShape3D)_colShape.Shape;

        Camera.Fov = GameConfig.Instance.Current.Fov;
        Camera.Far = GameConfig.Instance.Current.DrawDistance + 220f;

        // Load 3rd-person character GLB (visible in 3rd person)
        string charPath = "res://assets/models/characters/character (8).glb";
        if (ResourceLoader.Exists(charPath))
        {
            if (ResourceLoader.Load<PackedScene>(charPath)?.Instantiate() is Node3D rig)
            {
                rig.Name = "ThirdPersonRig";
                rig.Rotation = new Vector3(0f, MathF.PI, 0f);
                rig.Visible = false;
                AddChild(rig);
                _thirdPersonRig = rig;
            }
        }

        EventBus.Instance.HotbarSlotSelected += _ =>
        {
            Viewmodel.SetHeldItem(Inventory.GetActiveHotbarStack());
        };
        EventBus.Instance.InventoryChanged += () =>
        {
            Viewmodel.SetHeldItem(Inventory.GetActiveHotbarStack());
        };
    }

    public void TeleportTo(Vector3 pos)
    {
        GlobalPosition = pos;
        Velocity = Vector3.Zero;
    }

    public override void _UnhandledInput(InputEvent ev)
    {
        if (ControlsLocked || Vitals.Status == "dead") return;

        if (ev is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            float sens = GameConfig.Instance.Current.MouseSensitivity * (IsAiming ? GameConfig.Instance.Current.AdsSensitivityMult : 1f);
            float dy = GameConfig.Instance.Current.InvertY ? mm.Relative.Y : -mm.Relative.Y;
            LookPitch = Math.Clamp(LookPitch + dy * sens, -1.48f, 1.48f);

            if (Input.IsActionPressed("freelook"))
            {
                FreeLookYawOffset = Math.Clamp(FreeLookYawOffset - mm.Relative.X * sens, -1.9f, 1.9f);
            }
            else
            {
                BodyYaw -= mm.Relative.X * sens;
                FreeLookYawOffset = Mathf.Lerp(FreeLookYawOffset, 0f, 0.35f);
            }
        }
        else if (ev.IsActionPressed("third_person"))
        {
            IsThirdPerson = !IsThirdPerson;
            Viewmodel.Visible = !IsThirdPerson;
            if (_thirdPersonRig != null) _thirdPersonRig.Visible = IsThirdPerson;
            Camera.Position = IsThirdPerson ? new Vector3(0.45f, 0.25f, 3.2f) : Vector3.Zero;
        }
        else if (ev.IsActionPressed("flashlight"))
        {
            Viewmodel.LightOn = !Viewmodel.LightOn;
            Viewmodel.UpdateLightStates(Inventory.GetActiveHotbarStack());
            AudioManager.Instance.PlaySfx("click");
        }
        else
        {
            for (int i = 0; i < 6; i++)
            {
                if (ev.IsActionPressed($"hotbar_{i + 1}"))
                {
                    Inventory.SelectHotbar(i);
                    break;
                }
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (!Input.IsActionPressed("freelook") && MathF.Abs(FreeLookYawOffset) > 0.001f)
            FreeLookYawOffset = Mathf.MoveToward(FreeLookYawOffset, 0f, dt * 8f);

        Rotation = new Vector3(0f, BodyYaw, 0f);
        _headPivot.Rotation = new Vector3(LookPitch, FreeLookYawOffset, 0f);

        // Smooth camera crouch height
        IsCrouching = !ControlsLocked && Vitals.Status == "alive" && Input.IsActionPressed("crouch");
        float targetHeight = IsCrouching ? 1.15f : 1.78f;
        float targetHeadY = IsCrouching ? 1.02f : 1.56f;
        _capsule.Height = Mathf.Lerp(_capsule.Height, targetHeight, dt * 12f);
        _colShape.Position = new Vector3(0f, _capsule.Height * 0.5f, 0f);
        _headPivot.Position = new Vector3(0f, Mathf.Lerp(_headPivot.Position.Y, targetHeadY, dt * 12f), 0f);

        // Water check
        var water = WorldNoise.GetWaterSurfaceAt(GlobalPosition.X, GlobalPosition.Z);
        InWater = water.HasWater && !water.Frozen && GlobalPosition.Y < water.WaterY - 0.35f;
        HeadUnderWater = water.HasWater && !water.Frozen && (_headPivot.GlobalPosition.Y < water.WaterY - 0.05f);
        AudioManager.Instance.SetUnderwaterFilter(HeadUnderWater);

        // Movement
        Vector3 vel = Velocity;
        if (NoclipMode && !ControlsLocked)
        {
            Vector2 inVec = Input.GetVector("move_left", "move_right", "move_forward", "move_backward");
            Basis camBasis = Camera.GlobalTransform.Basis;
            Vector3 dir = (-camBasis.Z * -inVec.Y + camBasis.X * inVec.X).Normalized();
            if (Input.IsActionPressed("jump")) dir.Y += 1f;
            if (Input.IsActionPressed("crouch")) dir.Y -= 1f;
            float nSpeed = Input.IsActionPressed("sprint") ? 36f : 16f;
            GlobalPosition += dir * nSpeed * dt;
            Velocity = Vector3.Zero;
        }
        else
        {
            Vector2 inputDir = (ControlsLocked || Vitals.Status != "alive")
                ? Vector2.Zero
                : Input.GetVector("move_left", "move_right", "move_forward", "move_backward");

            Vector3 forward = -Transform.Basis.Z;
            Vector3 right = Transform.Basis.X;
            Vector3 wishDir = (forward * -inputDir.Y + right * inputDir.X).Normalized();

            IsAiming = !ControlsLocked && Vitals.Status == "alive" && Input.IsActionPressed("aim");
            IsSprinting = !ControlsLocked && !IsCrouching && !IsAiming && inputDir.Y < -0.2f && Input.IsActionPressed("sprint");

            float speed = InWater ? SwimSpeed
                : IsCrouching ? CrouchSpeed
                : IsSprinting ? SprintSpeed
                : WalkSpeed;

            if (InWater)
            {
                vel.X = Mathf.Lerp(vel.X, wishDir.X * speed, dt * 5f);
                vel.Z = Mathf.Lerp(vel.Z, wishDir.Z * speed, dt * 5f);
                if (Input.IsActionPressed("jump")) vel.Y = 3.8f;
                else if (Input.IsActionPressed("crouch")) vel.Y = -3.6f;
                else vel.Y = Mathf.Lerp(vel.Y, (water.WaterY - 1.25f - GlobalPosition.Y) * 2.5f, dt * 4f);
            }
            else
            {
                if (!IsOnFloor())
                {
                    vel.Y -= Gravity * dt;
                }
                else
                {
                    if (vel.Y < -14f && !GodMode)
                        Vitals.TakeDamage((-vel.Y - 14f) * 5.2f, Inventory, "Падение");
                    if (!ControlsLocked && Vitals.Status == "alive" && Input.IsActionJustPressed("jump"))
                    {
                        vel.Y = JumpVelocity;
                        AudioManager.Instance.PlaySfx("jump");
                    }
                }
                vel.X = wishDir.X * speed;
                vel.Z = wishDir.Z * speed;
            }

            Velocity = vel;
            MoveAndSlide();

            // Clamp inside island ocean bounds
            float bound = GameConstants.WorldHalfSize + 120f;
            if (MathF.Abs(GlobalPosition.X) > bound || MathF.Abs(GlobalPosition.Z) > bound)
            {
                GlobalPosition = new Vector3(
                    Math.Clamp(GlobalPosition.X, -bound, bound),
                    GlobalPosition.Y,
                    Math.Clamp(GlobalPosition.Z, -bound, bound));
            }
        }

        // Smooth FOV for ADS & sprint
        float targetFov = GameConfig.Instance.Current.Fov;
        if (IsAiming)
        {
            var def = Inventory.GetActiveItemDef();
            var eff = def != null ? GameData.Instance.GetEffectiveWeaponStats(def, Inventory.GetActiveHotbarStack()?.Attachments) : null;
            targetFov /= eff?.AdsZoom ?? 1.2f;
        }
        else if (IsSprinting)
        {
            targetFov += 5f;
        }
        Camera.Fov = Mathf.Lerp(Camera.Fov, targetFov, dt * 11f);

        // Footsteps
        float horizSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
        if ((IsOnFloor() || InWater) && horizSpeed > 1.2f && !NoclipMode)
        {
            _footstepTimer -= dt * (IsSprinting ? 1.45f : IsCrouching ? 0.65f : 1.0f);
            if (_footstepTimer <= 0f)
            {
                _footstepTimer = 0.44f;
                string surface = InWater ? "water" : DetectFootstepSurface();
                AudioManager.Instance.PlayFootstep(surface);
            }
        }

        // Viewmodel update
        Viewmodel.UpdateViewmodel(dt, horizSpeed, IsSprinting, IsAiming);

        // POI notifications
        var poi = WorldNoise.GetNearestPoiName(GlobalPosition.X, GlobalPosition.Z);
        string poiName = poi?.Name ?? "";
        if (poiName != _lastPoiName)
        {
            _lastPoiName = poiName;
            EventBus.Instance.EmitActivePoiChanged(string.IsNullOrEmpty(poiName) ? null : poiName);
        }

        // Multiplayer transform broadcast at 20Hz
        _netSyncTimer += dt;
        if (_netSyncTimer >= 0.05f)
        {
            _netSyncTimer = 0f;
            NetworkManager.Instance.BroadcastPlayerTransform(
                GlobalPosition, BodyYaw, LookPitch, IsCrouching, Inventory.GetActiveItemDef()?.Id ?? "");
        }
    }

    private string DetectFootstepSurface()
    {
        var road = WorldNoise.GetRoadSurfaceAt(GlobalPosition.X, GlobalPosition.Z);
        if (road.Factor > 0.45f) return road.Surface == "dirt" ? "dirt" : "stone";
        string biome = WorldNoise.GetBiome(GlobalPosition.X, GlobalPosition.Z);
        return biome switch
        {
            "beach" or "desert" => "sand",
            "mountain" => "stone",
            "snow" => "snow",
            "swamp" => "water",
            _ => "grass",
        };
    }
}
