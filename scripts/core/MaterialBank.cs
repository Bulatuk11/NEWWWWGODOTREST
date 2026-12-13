using Godot;
using System;
using System.Collections.Generic;

namespace IronfallGodot.Core;

public partial class MaterialBank : Node
{
    public static MaterialBank Instance { get; private set; } = null!;

    private readonly Dictionary<string, StandardMaterial3D> _bankCache = new();
    private readonly Dictionary<string, StandardMaterial3D> _skinCache = new();
    private readonly Dictionary<string, Texture2D> _texCache = new();
    private readonly Dictionary<string, Texture2D> _iconCache = new();

    public StandardMaterial3D GhostValidMat { get; private set; } = null!;
    public StandardMaterial3D GhostInvalidMat { get; private set; } = null!;

    public override void _EnterTree()
    {
        Instance = this;
        GhostValidMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.15f, 0.85f, 0.42f, 0.45f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            NoDepthTest = false,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        GhostInvalidMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.92f, 0.20f, 0.18f, 0.48f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            NoDepthTest = false,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
    }

    public Texture2D? LoadTexture(string resPath)
    {
        if (string.IsNullOrEmpty(resPath)) return null;
        if (_texCache.TryGetValue(resPath, out var existing)) return existing;
        if (!ResourceLoader.Exists(resPath)) return null;
        var tex = ResourceLoader.Load<Texture2D>(resPath);
        if (tex != null) _texCache[resPath] = tex;
        return tex;
    }

    public Texture2D? GetItemIcon(string iconKey)
    {
        if (string.IsNullOrEmpty(iconKey)) iconKey = "rock";
        if (_iconCache.TryGetValue(iconKey, out var cached)) return cached;
        string path = $"res://assets/icons/{iconKey}.svg";
        if (!ResourceLoader.Exists(path))
            path = "res://assets/icons/rock.svg";
        var tex = ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
        if (tex != null) _iconCache[iconKey] = tex;
        return tex;
    }

    public StandardMaterial3D GetBankMaterial(string key)
    {
        if (_bankCache.TryGetValue(key, out var cached)) return cached;

        var mat = new StandardMaterial3D();
        if (GameData.Instance.Materials.TryGetValue(key, out var entry))
        {
            mat.AlbedoColor = Color.FromHtml(entry.Color);
            mat.Roughness = entry.Roughness;
            mat.Metallic = entry.Metalness;
            if (entry.EmissiveIntensity > 0.001f)
            {
                mat.EmissionEnabled = true;
                mat.Emission = Color.FromHtml(entry.Emissive);
                mat.EmissionEnergyMultiplier = entry.EmissiveIntensity;
            }
            if (entry.Transparent)
            {
                var c = mat.AlbedoColor;
                c.A = entry.Opacity;
                mat.AlbedoColor = c;
                mat.Transparency = entry.AlphaTest > 0.01f
                    ? BaseMaterial3D.TransparencyEnum.AlphaScissor
                    : BaseMaterial3D.TransparencyEnum.Alpha;
                if (entry.AlphaTest > 0.01f) mat.AlphaScissorThreshold = entry.AlphaTest;
            }
            if (entry.DoubleSided) mat.CullMode = BaseMaterial3D.CullModeEnum.Disabled;

            if (entry.UvRepeat.Length >= 2)
                mat.Uv1Scale = new Vector3(entry.UvRepeat[0], entry.UvRepeat[1], 1f);

            if (entry.Textures.TryGetValue("albedo", out var albPath))
                mat.AlbedoTexture = LoadTexture(albPath);
            if (entry.Textures.TryGetValue("normal", out var nrmPath))
            {
                mat.NormalEnabled = true;
                mat.NormalTexture = LoadTexture(nrmPath);
            }
            if (entry.Textures.TryGetValue("roughness", out var rghPath))
                mat.RoughnessTexture = LoadTexture(rghPath);
            if (entry.Textures.TryGetValue("ao", out var aoPath))
            {
                mat.AOEnabled = true;
                mat.AOTexture = LoadTexture(aoPath);
            }
            if (entry.Textures.TryGetValue("metalness", out var metPath))
                mat.MetallicTexture = LoadTexture(metPath);
        }
        else
        {
            mat.AlbedoColor = new Color(0.55f, 0.55f, 0.55f);
            mat.Roughness = 0.75f;
        }

        _bankCache[key] = mat;
        return mat;
    }

    public StandardMaterial3D GetTierMaterial(string tier)
    {
        return GetBankMaterial($"tiers_{tier}");
    }

    public StandardMaterial3D GetSkinnedMaterial(SkinFinishConfig finish, string role = "primary")
    {
        string key = $"{finish.TargetId}:{finish.Pattern}:{finish.PrimaryColor}:{finish.SecondaryColor}:{finish.AccentColor}:{role}";
        if (_skinCache.TryGetValue(key, out var cached)) return cached;

        string hex = role == "accent" ? finish.AccentColor
            : role == "secondary" ? finish.SecondaryColor
            : finish.PrimaryColor;

        var mat = new StandardMaterial3D
        {
            AlbedoColor = Color.FromHtml(hex),
            Metallic = finish.Metalness,
            Roughness = finish.Roughness,
            EmissionEnabled = finish.Emissive,
            Emission = Color.FromHtml(finish.AccentColor),
            EmissionEnergyMultiplier = finish.Emissive ? MathF.Max(0.4f, finish.EmissiveIntensity) : 0f,
        };
        _skinCache[key] = mat;
        return mat;
    }

    /// <summary>
    /// Walks an instantiated GLB scene and binds exported `bank:*` surface material names
    /// to the shared baked PBR StandardMaterial3Ds, optionally overriding tiers or skin finishes.
    /// </summary>
    public void ApplyMaterials(Node root, string? overrideTier = null, SkinFinishConfig? skinFinish = null)
    {
        ApplyRecursive(root, overrideTier, skinFinish);
    }

    private void ApplyRecursive(Node node, string? overrideTier, SkinFinishConfig? skinFinish)
    {
        if (node is MeshInstance3D mi && mi.Mesh != null)
        {
            int count = mi.Mesh.GetSurfaceCount();
            for (int i = 0; i < count; i++)
            {
                var surfMat = mi.GetActiveMaterial(i);
                string? mName = surfMat?.ResourceName;
                if (string.IsNullOrEmpty(mName)) continue;

                if (mName.StartsWith("bank:", StringComparison.Ordinal))
                {
                    string bankKey = mName.Substring(5);
                    if (skinFinish != null && bankKey.StartsWith("tiers_", StringComparison.Ordinal))
                    {
                        mi.SetSurfaceOverrideMaterial(i, GetSkinnedMaterial(skinFinish, "primary"));
                    }
                    else if (!string.IsNullOrEmpty(overrideTier) && bankKey.StartsWith("tiers_", StringComparison.Ordinal))
                    {
                        mi.SetSurfaceOverrideMaterial(i, GetTierMaterial(overrideTier));
                    }
                    else
                    {
                        mi.SetSurfaceOverrideMaterial(i, GetBankMaterial(bankKey));
                    }
                }
            }
        }
        foreach (var child in node.GetChildren())
            ApplyRecursive(child, overrideTier, skinFinish);
    }
}
