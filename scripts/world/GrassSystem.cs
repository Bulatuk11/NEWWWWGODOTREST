using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;

namespace IronfallGodot.World;

public partial class GrassSystem : Node3D
{
    private MultiMeshInstance3D _multiMeshNode = null!;
    private MultiMesh _multiMesh = null!;
    private ShaderMaterial _grassMat = null!;
    private Vector2 _lastCenter = new(99999f, 99999f);
    private const int MaxBlades = 3200;

    public override void _Ready()
    {
        var shader = ResourceLoader.Load<Shader>("res://assets/shaders/grass_wind.gdshader");
        _grassMat = new ShaderMaterial { Shader = shader };

        var mesh = BuildGrassClumpMesh();
        _multiMesh = new MultiMesh
        {
            Mesh = mesh,
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = MaxBlades,
            VisibleInstanceCount = 0,
        };
        _multiMeshNode = new MultiMeshInstance3D
        {
            Name = "GrassMultiMesh",
            Multimesh = _multiMesh,
            MaterialOverride = _grassMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_multiMeshNode);
    }

    private static ArrayMesh BuildGrassClumpMesh()
    {
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var norms = new List<Vector3>();
        var indices = new List<int>();

        for (int b = 0; b < 3; b++)
        {
            float ang = b * (MathF.PI / 3f);
            float c = MathF.Cos(ang), s = MathF.Sin(ang);
            float w = 0.08f, h = 0.58f;
            int baseIdx = verts.Count;

            verts.Add(new Vector3(-w * c, 0f, -w * s));
            verts.Add(new Vector3(w * c, 0f, w * s));
            verts.Add(new Vector3(0.03f * s, h, -0.03f * c));

            uvs.Add(new Vector2(0f, 1f));
            uvs.Add(new Vector2(1f, 1f));
            uvs.Add(new Vector2(0.5f, 0f));

            var n = new Vector3(0f, 1f, 0f);
            norms.Add(n); norms.Add(n); norms.Add(n);
            indices.Add(baseIdx); indices.Add(baseIdx + 1); indices.Add(baseIdx + 2);
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = norms.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();

        var m = new ArrayMesh();
        m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return m;
    }

    public void UpdateAround(Vector3 playerPos, float windStrength, float windAngle)
    {
        _grassMat.SetShaderParameter("wind_strength", windStrength);
        _grassMat.SetShaderParameter("wind_angle", windAngle);

        int density = GameConfig.Instance.Current.GrassDensity;
        if (density <= 0)
        {
            _multiMesh.VisibleInstanceCount = 0;
            return;
        }

        var center = new Vector2(MathF.Round(playerPos.X / 8f) * 8f, MathF.Round(playerPos.Z / 8f) * 8f);
        if (center.DistanceSquaredTo(_lastCenter) < 1f) return;
        _lastCenter = center;

        int budget = density == 1 ? 1400 : MaxBlades;
        float radius = 64f;
        var rng = new Random((int)(center.X * 73856093) ^ (int)(center.Y * 19349663));
        int placed = 0;

        for (int i = 0; i < budget * 2 && placed < budget; i++)
        {
            float ox = (float)(rng.NextDouble() * 2.0 - 1.0) * radius;
            float oz = (float)(rng.NextDouble() * 2.0 - 1.0) * radius;
            if (ox * ox + oz * oz > radius * radius) continue;

            float wx = center.X + ox;
            float wz = center.Y + oz;
            float y = WorldNoise.GetTerrainHeight(wx, wz);
            if (y < GameConstants.WaterLevel + 0.8f) continue;
            if (WorldNoise.GetRoadFactor(wx, wz) > 0.25f) continue;
            if (WorldNoise.GetTerrainSlope(wx, wz) > 0.36f) continue;

            string biome = WorldNoise.GetBiome(wx, wz);
            if (biome == "ocean" || biome == "beach" || biome == "mountain") continue;

            Color col = biome switch
            {
                "snow" => new Color(0.68f, 0.74f, 0.72f),
                "desert" => new Color(0.64f, 0.56f, 0.32f),
                "swamp" => new Color(0.24f, 0.32f, 0.16f),
                "plains" => new Color(0.36f, 0.49f, 0.21f),
                _ => new Color(0.25f, 0.40f, 0.18f),
            };

            float s = 0.7f + (float)rng.NextDouble() * 0.7f;
            float rotY = (float)(rng.NextDouble() * Math.PI * 2.0);
            var basis = Basis.Identity.Rotated(Vector3.Up, rotY).Scaled(new Vector3(s, s, s));
            _multiMesh.SetInstanceTransform(placed, new Transform3D(basis, new Vector3(wx, y - 0.03f, wz)));
            _multiMesh.SetInstanceColor(placed, col);
            placed++;
        }
        _multiMesh.VisibleInstanceCount = placed;
    }
}
