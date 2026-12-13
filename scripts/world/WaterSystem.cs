using Godot;
using System;
using IronfallGodot.Core;

namespace IronfallGodot.World;

public partial class WaterSystem : Node3D
{
    private ShaderMaterial _waterMat = null!;
    private ShaderMaterial _iceMat = null!;
    private MeshInstance3D _seaMesh = null!;

    public override void _Ready()
    {
        var shader = ResourceLoader.Load<Shader>("res://assets/shaders/water.gdshader");
        var waterNorm = MaterialBank.Instance.LoadTexture("res://assets/textures/pbr/water_normal.png");

        _waterMat = new ShaderMaterial { Shader = shader };
        if (waterNorm != null) _waterMat.SetShaderParameter("normal_tex", waterNorm);
        _waterMat.SetShaderParameter("is_frozen", 0.0f);

        _iceMat = new ShaderMaterial { Shader = shader };
        if (waterNorm != null) _iceMat.SetShaderParameter("normal_tex", waterNorm);
        _iceMat.SetShaderParameter("is_frozen", 1.0f);

        var seaPlane = new PlaneMesh
        {
            Size = new Vector2(GameConstants.WorldHalfSize * 4f, GameConstants.WorldHalfSize * 4f),
            SubdivideWidth = 96,
            SubdivideDepth = 96,
        };
        _seaMesh = new MeshInstance3D
        {
            Name = "OceanRiverPlane",
            Mesh = seaPlane,
            MaterialOverride = _waterMat,
            Position = new Vector3(0f, GameConstants.WaterLevel, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_seaMesh);

        // Eastern alpine tarn & creeks
        var tarnMesh = new MeshInstance3D
        {
            Name = "AlpineTarn",
            Mesh = new CylinderMesh { TopRadius = 37f, BottomRadius = 37f, Height = 0.2f, RadialSegments = 24 },
            MaterialOverride = _waterMat,
            Position = new Vector3(392f, 11.1f, -18f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(tarnMesh);

        // North pond
        var northPond = new MeshInstance3D
        {
            Name = "NorthPond",
            Mesh = new CylinderMesh { TopRadius = 31f, BottomRadius = 31f, Height = 0.2f, RadialSegments = 20 },
            MaterialOverride = _waterMat,
            Position = new Vector3(-215f, 2.0f, -315f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(northPond);

        // Frozen river/lake ice sheet in far north
        var northIce = new MeshInstance3D
        {
            Name = "NorthIceSheet",
            Mesh = new PlaneMesh { Size = new Vector2(600f, 520f), SubdivideWidth = 16, SubdivideDepth = 16 },
            MaterialOverride = _iceMat,
            Position = new Vector3(0f, GameConstants.WaterLevel + 0.04f, -680f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(northIce);

        // Waterfalls mist & cascade sheets
        foreach (var wf in GameData.Instance.WaterfallSites)
        {
            float height = MathF.Max(1f, wf.TopY - wf.BotY);
            var sheet = new MeshInstance3D
            {
                Name = $"Waterfall_{wf.Id}",
                Mesh = new BoxMesh { Size = new Vector3(wf.Width, height, 0.7f) },
                MaterialOverride = _waterMat,
                Position = new Vector3(wf.X, (wf.TopY + wf.BotY) * 0.5f, wf.Z),
            };
            sheet.Rotation = new Vector3(0f, MathF.Atan2(wf.DirX, wf.DirZ), 0f);
            AddChild(sheet);
        }
    }
}
