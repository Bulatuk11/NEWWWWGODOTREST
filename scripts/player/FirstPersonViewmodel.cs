using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;

namespace IronfallGodot.Player;

public partial class FirstPersonViewmodel : Node3D
{
    private Node3D _poseRig = null!;
    private Node3D _itemMount = null!;
    private Node3D _rightArm = null!;
    private Node3D _leftArm = null!;
    private SpotLight3D _tacLight = null!;
    private MeshInstance3D _laserBeam = null!;
    private MeshInstance3D _muzzleFlash = null!;

    private Node3D? _currentItemNode;
    private string _currentItemId = "";
    private string _currentAttachKey = "";
    private ViewmodelPoseConfig _pose = new();

    private float _bobPhase;
    private float _recoilKick;
    private float _swingTimer;
    private float _swingDuration = 0.35f;
    private float _reloadAnimTimer;
    private float _reloadDuration = 1.8f;
    private float _adsWeight;
    private float _flashTimer;
    public bool LightOn { get; set; }

    private ShaderMaterial _vmSkinMat = null!;
    private ShaderMaterial _vmSleeveMat = null!;

    public override void _Ready()
    {
        _poseRig = new Node3D { Name = "PoseRig" };
        AddChild(_poseRig);

        _itemMount = new Node3D { Name = "ItemMount" };
        _poseRig.AddChild(_itemMount);

        var vmShader = ResourceLoader.Load<Shader>("res://assets/shaders/viewmodel.gdshader");
        _vmSkinMat = new ShaderMaterial { Shader = vmShader };
        _vmSkinMat.SetShaderParameter("albedo_color", new Color(0.78f, 0.59f, 0.47f));
        _vmSkinMat.SetShaderParameter("roughness_val", 0.72f);

        _vmSleeveMat = new ShaderMaterial { Shader = vmShader };
        _vmSleeveMat.SetShaderParameter("albedo_color", new Color(0.24f, 0.27f, 0.22f));
        _vmSleeveMat.SetShaderParameter("roughness_val", 0.85f);

        _rightArm = BuildArm("RightArm", true);
        _leftArm = BuildArm("LeftArm", false);
        _poseRig.AddChild(_rightArm);
        _poseRig.AddChild(_leftArm);

        _tacLight = new SpotLight3D
        {
            Name = "TacLight",
            LightEnergy = 4.2f,
            SpotRange = 42f,
            SpotAngle = 28f,
            ShadowEnabled = false,
            Visible = false,
        };
        _itemMount.AddChild(_tacLight);

        _laserBeam = new MeshInstance3D
        {
            Name = "LaserBeam",
            Mesh = new CylinderMesh { TopRadius = 0.002f, BottomRadius = 0.002f, Height = 24f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.1f, 0.1f, 0.65f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                EmissionEnabled = true,
                Emission = new Color(1f, 0.15f, 0.15f),
            },
            Rotation = new Vector3(MathF.PI * 0.5f, 0f, 0f),
            Position = new Vector3(0f, 0.01f, -12.3f),
            Visible = false,
        };
        _itemMount.AddChild(_laserBeam);

        _muzzleFlash = new MeshInstance3D
        {
            Name = "MuzzleFlash",
            Mesh = new SphereMesh { Radius = 0.06f, Height = 0.12f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.82f, 0.35f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                EmissionEnabled = true,
                Emission = new Color(1f, 0.68f, 0.18f),
                EmissionEnergyMultiplier = 3.2f,
            },
            Visible = false,
        };
        _itemMount.AddChild(_muzzleFlash);
    }

    private Node3D BuildArm(string name, bool right)
    {
        var arm = new Node3D { Name = name };
        var forearm = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.036f, BottomRadius = 0.044f, Height = 0.34f, RadialSegments = 10 },
            MaterialOverride = _vmSleeveMat,
            Rotation = new Vector3(MathF.PI * 0.5f, 0f, 0f),
            Position = new Vector3(right ? 0.04f : -0.04f, -0.04f, 0.17f),
        };
        var palm = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.068f, 0.034f, 0.088f) },
            MaterialOverride = _vmSkinMat,
        };
        arm.AddChild(forearm);
        arm.AddChild(palm);
        return arm;
    }

    public void SetHeldItem(ItemStack? stack)
    {
        string newId = stack?.ItemId ?? "";
        string attachKey = stack?.Attachments != null ? string.Join(",", stack.Attachments) : "";
        if (newId == _currentItemId && attachKey == _currentAttachKey) return;

        _currentItemId = newId;
        _currentAttachKey = attachKey;

        if (_currentItemNode != null)
        {
            _currentItemNode.QueueFree();
            _currentItemNode = null;
        }

        if (string.IsNullOrEmpty(newId))
        {
            _rightArm.Visible = false;
            _leftArm.Visible = false;
            _tacLight.Visible = false;
            _laserBeam.Visible = false;
            return;
        }

        if (GameData.Instance.ViewmodelPoses.TryGetValue(newId, out var pose))
            _pose = pose;
        else
            _pose = new ViewmodelPoseConfig();

        _rightArm.Visible = _pose.ShowRightArm;
        _leftArm.Visible = _pose.ShowLeftArm;

        string glbPath = $"res://assets/models/weapons/{newId}.glb";
        if (ResourceLoader.Exists(glbPath))
        {
            var packed = ResourceLoader.Load<PackedScene>(glbPath);
            if (packed?.Instantiate() is Node3D root)
            {
                MaterialBank.Instance.ApplyMaterials(root);
                ApplyViewmodelDepthOverride(root);
                _currentItemNode = root;
                _itemMount.AddChild(root);

                // Mount attachments onto GLB socket nodes
                if (stack?.Attachments != null)
                {
                    foreach (var modId in stack.Attachments)
                        MountAttachmentToSocket(root, modId);
                }
            }
        }

        if (GameData.Instance.WeaponMeta.TryGetValue(newId, out var wm) && wm.MuzzlePos.Length >= 3)
            _muzzleFlash.Position = new Vector3(wm.MuzzlePos[0], wm.MuzzlePos[1], wm.MuzzlePos[2]);
        else
            _muzzleFlash.Position = new Vector3(0f, 0.03f, -0.55f);

        UpdateLightStates(stack);
    }

    private void MountAttachmentToSocket(Node3D weaponRoot, string modId)
    {
        string sockName = modId switch
        {
            "holo_sight" or "handmade_sight" => "socket_optic",
            "silencer" => "socket_muzzle",
            "weapon_flashlight" or "laser_sight" => "socket_underbarrel",
            "extended_mag" => "socket_mag",
            _ => "",
        };
        if (string.IsNullOrEmpty(sockName)) return;
        var socket = weaponRoot.FindChild(sockName, true, false) as Node3D ?? weaponRoot;
        string attPath = $"res://assets/models/weapons/att_{modId}.glb";
        if (!ResourceLoader.Exists(attPath)) return;
        if (ResourceLoader.Load<PackedScene>(attPath)?.Instantiate() is Node3D attNode)
        {
            MaterialBank.Instance.ApplyMaterials(attNode);
            ApplyViewmodelDepthOverride(attNode);
            socket.AddChild(attNode);
        }
    }

    private static void ApplyViewmodelDepthOverride(Node node)
    {
        if (node is GeometryInstance3D gi)
            gi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        foreach (var child in node.GetChildren())
            ApplyViewmodelDepthOverride(child);
    }

    public void UpdateLightStates(ItemStack? stack)
    {
        bool hasFlash = stack?.ItemId == "torch" || (stack?.Attachments?.Contains("weapon_flashlight") ?? false);
        bool hasLaser = stack?.Attachments?.Contains("laser_sight") ?? false;
        _tacLight.Visible = LightOn && hasFlash;
        _tacLight.LightColor = stack?.ItemId == "torch" ? new Color(1f, 0.65f, 0.25f) : new Color(0.96f, 0.98f, 1f);
        _laserBeam.Visible = LightOn && hasLaser;
    }

    public void TriggerRecoil(float amount = 0.05f)
    {
        _recoilKick = MathF.Min(0.16f, _recoilKick + amount);
        _flashTimer = 0.045f;
        _muzzleFlash.Visible = true;
    }

    public void TriggerSwing(float duration = 0.35f)
    {
        _swingDuration = MathF.Max(0.18f, duration);
        _swingTimer = _swingDuration;
    }

    public void TriggerReload(float duration)
    {
        _reloadDuration = MathF.Max(0.4f, duration);
        _reloadAnimTimer = _reloadDuration;
    }

    public void UpdateViewmodel(float dt, float moveSpeed, bool isSprinting, bool isAiming)
    {
        if (string.IsNullOrEmpty(_currentItemId)) return;

        _adsWeight = Mathf.MoveToward(_adsWeight, isAiming && _pose.AimItemPos != null ? 1f : 0f, dt * 10f);
        _recoilKick = Mathf.MoveToward(_recoilKick, 0f, dt * 0.45f);

        if (_flashTimer > 0f)
        {
            _flashTimer -= dt;
            if (_flashTimer <= 0f) _muzzleFlash.Visible = false;
        }

        if (moveSpeed > 0.4f)
            _bobPhase += dt * (isSprinting ? 11.5f : 7.8f);
        else
            _bobPhase += dt * 1.4f;

        float bobScale = moveSpeed > 0.4f ? (isSprinting ? 0.018f : 0.009f) * (1f - _adsWeight * 0.75f) : 0.002f;
        float bobX = MathF.Cos(_bobPhase * 0.5f) * bobScale;
        float bobY = MathF.Abs(MathF.Sin(_bobPhase)) * bobScale * 0.85f;

        var hipPos = new Vector3(_pose.ItemPos[0], _pose.ItemPos[1], _pose.ItemPos[2]);
        var aimPos = _pose.AimItemPos != null ? new Vector3(_pose.AimItemPos[0], _pose.AimItemPos[1], _pose.AimItemPos[2]) : hipPos;
        var basePos = hipPos.Lerp(aimPos, _adsWeight);

        var hipRot = new Vector3(_pose.ItemRot[0], _pose.ItemRot[1], _pose.ItemRot[2]);
        var aimRot = _pose.AimItemRot != null ? new Vector3(_pose.AimItemRot[0], _pose.AimItemRot[1], _pose.AimItemRot[2]) : hipRot;
        var baseRot = hipRot.Lerp(aimRot, _adsWeight);

        // Swing arc
        Vector3 swingOff = Vector3.Zero;
        Vector3 swingRot = Vector3.Zero;
        if (_swingTimer > 0f)
        {
            _swingTimer = MathF.Max(0f, _swingTimer - dt);
            float t = 1f - (_swingTimer / _swingDuration);
            float pulse = MathF.Sin(t * MathF.PI);
            swingOff = new Vector3(-0.08f * pulse, -0.05f * pulse, -0.14f * pulse);
            swingRot = new Vector3(-0.75f * pulse, 0.35f * pulse, 0.42f * pulse);
        }

        // Reload dip
        Vector3 reloadOff = Vector3.Zero;
        Vector3 reloadRot = Vector3.Zero;
        if (_reloadAnimTimer > 0f)
        {
            _reloadAnimTimer = MathF.Max(0f, _reloadAnimTimer - dt);
            float t = MathF.Sin((_reloadAnimTimer / _reloadDuration) * MathF.PI);
            reloadOff = new Vector3(0f, -0.14f * t, 0.04f * t);
            reloadRot = new Vector3(-0.35f * t, 0.18f * t, 0.45f * t);
        }

        _itemMount.Position = basePos + new Vector3(bobX, bobY, _recoilKick) + swingOff + reloadOff;
        _itemMount.Rotation = baseRot + new Vector3(_recoilKick * 1.4f, 0f, 0f) + swingRot + reloadRot;
        _itemMount.Scale = Vector3.One * _pose.ItemScale;

        // Hands follow config
        if (_pose.RightHandPos.Length >= 3)
        {
            var rHip = new Vector3(_pose.RightHandPos[0], _pose.RightHandPos[1], _pose.RightHandPos[2]);
            var rAim = _pose.AimRightHandPos != null ? new Vector3(_pose.AimRightHandPos[0], _pose.AimRightHandPos[1], _pose.AimRightHandPos[2]) : rHip;
            _rightArm.Position = rHip.Lerp(rAim, _adsWeight) + new Vector3(bobX, bobY, _recoilKick) + swingOff + reloadOff;
            if (_pose.RightHandRot.Length >= 3)
                _rightArm.Rotation = new Vector3(_pose.RightHandRot[0], _pose.RightHandRot[1], _pose.RightHandRot[2]) + swingRot * 0.6f;
        }
        if (_pose.ShowLeftArm && _pose.LeftHandPos != null && _pose.LeftHandPos.Length >= 3)
        {
            var lHip = new Vector3(_pose.LeftHandPos[0], _pose.LeftHandPos[1], _pose.LeftHandPos[2]);
            var lAim = _pose.AimLeftHandPos != null ? new Vector3(_pose.AimLeftHandPos[0], _pose.AimLeftHandPos[1], _pose.AimLeftHandPos[2]) : lHip;
            _leftArm.Position = lHip.Lerp(lAim, _adsWeight) + new Vector3(bobX, bobY, _recoilKick) + reloadOff;
            if (_pose.LeftHandRot != null && _pose.LeftHandRot.Length >= 3)
                _leftArm.Rotation = new Vector3(_pose.LeftHandRot[0], _pose.LeftHandRot[1], _pose.LeftHandRot[2]);
        }
    }
}
