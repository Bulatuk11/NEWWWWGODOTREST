using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Godot;
using Microsoft.Data.Sqlite;

namespace IronfallGodot.Test;

public partial class AssetImportTest : Node3D
{
    private const string IdleGlbPath = "res://assets/models/characters/character (8).glb";
    private const string WalkGlbPath = "res://assets/models/characters/character (9).glb";
    private const string RunGlbPath = "res://assets/models/characters/character (10).glb";

    private static readonly string[] SampleIcons =
    {
        "res://assets/icons/ak47.svg",
        "res://assets/icons/rock.svg",
        "res://assets/icons/bandage.svg",
        "res://assets/icons/c4.svg",
        "res://assets/icons/wood.svg",
        "res://assets/icons/stone.svg",
    };

    private static readonly string[] SampleAudio =
    {
        "res://assets/audio/weapons/ak47.mp3",
        "res://assets/audio/ambient/wind.mp3",
        "res://assets/audio/ui/craft_done.mp3",
    };

    private static readonly string[] LoadingImages =
    {
        "res://assets/textures/loading/loading_oil_rig_1797072178109.jpg",
        "res://assets/textures/loading/loading_launch_site_1797072178844.jpg",
        "res://assets/textures/loading/loading_arctic_patrol_1797072178558.jpg",
    };

    private Node3D _characterAnchor = null!;
    private Camera3D _camera = null!;
    private Label _reportLabel = null!;
    private HBoxContainer _iconBar = null!;
    private HBoxContainer _loadingBar = null!;
    private AudioStreamPlayer _sfxPlayer = null!;

    private AnimationPlayer? _animPlayer;
    private AudioStream? _testShotStream;
    private float _camYaw = 0.4f;
    private float _camPitch = -0.2f;
    private float _camDist = 3.2f;

    public override void _Ready()
    {
        _characterAnchor = GetNode<Node3D>("CharacterAnchor");
        _camera = GetNode<Camera3D>("Camera3D");
        _reportLabel = GetNode<Label>("CanvasLayer/Panel/MarginContainer/VBoxContainer/ReportLabel");
        _iconBar = GetNode<HBoxContainer>("CanvasLayer/Panel/MarginContainer/VBoxContainer/IconBar");
        _loadingBar = GetNode<HBoxContainer>("CanvasLayer/Panel/MarginContainer/VBoxContainer/LoadingBar");
        _sfxPlayer = GetNode<AudioStreamPlayer>("SfxPlayer");

        var log = new StringBuilder();
        log.AppendLine("IRONFALL Stage 0 — Godot 4 .NET Asset Verification");
        log.AppendLine("Keys: [1] Idle  [2] Walk  [3] Run  [Space] Test SFX  [Arrows/Wheel] Orbit");
        log.AppendLine("----------------------------------------------------------------");

        VerifyCharacters(log);
        VerifyIcons(log);
        VerifyLoadingTextures(log);
        VerifyAudio(log);
        VerifySqlite(log);

        _reportLabel.Text = log.ToString();
        GD.Print(log.ToString());
        UpdateCameraTransform();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (Input.IsKeyPressed(Key.Left)) _camYaw -= 1.6f * dt;
        if (Input.IsKeyPressed(Key.Right)) _camYaw += 1.6f * dt;
        if (Input.IsKeyPressed(Key.Up)) _camPitch = Mathf.Clamp(_camPitch + 1.2f * dt, -1.1f, 0.4f);
        if (Input.IsKeyPressed(Key.Down)) _camPitch = Mathf.Clamp(_camPitch - 1.2f * dt, -1.1f, 0.4f);
        UpdateCameraTransform();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.Key1) PlayClip("Idle");
            else if (key.Keycode == Key.Key2) PlayClip("Walk");
            else if (key.Keycode == Key.Key3) PlayClip("Run");
            else if (key.Keycode == Key.Space && _testShotStream != null)
            {
                _sfxPlayer.Stream = _testShotStream;
                _sfxPlayer.Play();
            }
        }
        else if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp) _camDist = Mathf.Max(1.4f, _camDist - 0.25f);
            else if (mb.ButtonIndex == MouseButton.WheelDown) _camDist = Mathf.Min(7.0f, _camDist + 0.25f);
        }
    }

    private void UpdateCameraTransform()
    {
        Vector3 target = new Vector3(0f, 1.0f, 0f);
        float cosP = Mathf.Cos(_camPitch);
        Vector3 offset = new Vector3(
            Mathf.Sin(_camYaw) * cosP * _camDist,
            -Mathf.Sin(_camPitch) * _camDist,
            Mathf.Cos(_camYaw) * cosP * _camDist
        );
        _camera.LookAtFromPosition(target + offset, target, Vector3.Up);
    }

    private void PlayClip(string clipName)
    {
        if (_animPlayer == null) return;
        string fullName = $"locomotion/{clipName}";
        if (_animPlayer.HasAnimation(fullName))
            _animPlayer.Play(fullName);
        else if (_animPlayer.HasAnimation(clipName))
            _animPlayer.Play(clipName);
    }

    private void VerifyCharacters(StringBuilder log)
    {
        var idleScene = GD.Load<PackedScene>(IdleGlbPath);
        if (idleScene == null)
        {
            log.AppendLine($"[FAIL] Could not load {IdleGlbPath}");
            return;
        }

        Node characterInstance = idleScene.Instantiate();
        _characterAnchor.AddChild(characterInstance);

        var baseSkeleton = FindFirst<Skeleton3D>(characterInstance);
        var baseAnimPlayer = FindFirst<AnimationPlayer>(characterInstance);
        int boneCount = baseSkeleton?.GetBoneCount() ?? 0;
        log.AppendLine($"[OK] Base GLB loaded: {IdleGlbPath} (bones: {boneCount})");

        if (baseAnimPlayer == null)
        {
            baseAnimPlayer = new AnimationPlayer();
            characterInstance.AddChild(baseAnimPlayer);
        }
        _animPlayer = baseAnimPlayer;

        var library = new AnimationLibrary();
        TryExtractClip(IdleGlbPath, "Idle", library, baseSkeleton, log);
        TryExtractClip(WalkGlbPath, "Walk", library, baseSkeleton, log);
        TryExtractClip(RunGlbPath, "Run", library, baseSkeleton, log);

        if (baseAnimPlayer.HasAnimationLibrary("locomotion"))
            baseAnimPlayer.RemoveAnimationLibrary("locomotion");
        baseAnimPlayer.AddAnimationLibrary("locomotion", library);

        PlayClip("Idle");
    }

    private void TryExtractClip(
        string glbPath,
        string expectedClipName,
        AnimationLibrary library,
        Skeleton3D? baseSkeleton,
        StringBuilder log)
    {
        var packed = GD.Load<PackedScene>(glbPath);
        if (packed == null)
        {
            log.AppendLine($"[FAIL] Could not load {glbPath}");
            return;
        }

        Node temp = packed.Instantiate();
        var skel = FindFirst<Skeleton3D>(temp);
        var ap = FindFirst<AnimationPlayer>(temp);

        bool bonesMatch = true;
        if (baseSkeleton != null && skel != null)
        {
            if (baseSkeleton.GetBoneCount() != skel.GetBoneCount())
            {
                bonesMatch = false;
            }
            else
            {
                for (int i = 0; i < baseSkeleton.GetBoneCount(); i++)
                {
                    if (baseSkeleton.GetBoneName(i) != skel.GetBoneName(i))
                    {
                        bonesMatch = false;
                        break;
                    }
                }
            }
        }

        if (ap != null)
        {
            string[] animList = ap.GetAnimationList();
            if (animList.Length > 0)
            {
                Animation? clip = ap.GetAnimation(animList[0])?.Duplicate() as Animation;
                if (clip != null)
                {
                    clip.LoopMode = Animation.LoopModeEnum.Linear;
                    library.AddAnimation(expectedClipName, clip);
                    log.AppendLine(
                        $"[OK] {Path.GetFileName(glbPath)}: clip='{animList[0]}' -> '{expectedClipName}', " +
                        $"len={clip.Length:F2}s, tracks={clip.GetTrackCount()}, bonesMatch={bonesMatch}"
                    );
                }
            }
            else
            {
                log.AppendLine($"[WARN] {Path.GetFileName(glbPath)}: no animation clips found");
            }
        }
        else
        {
            log.AppendLine($"[WARN] {Path.GetFileName(glbPath)}: no AnimationPlayer found");
        }

        temp.QueueFree();
    }

    private void VerifyIcons(StringBuilder log)
    {
        int loaded = 0;
        foreach (string path in SampleIcons)
        {
            var tex = GD.Load<Texture2D>(path);
            if (tex != null)
            {
                loaded++;
                var rect = new TextureRect
                {
                    Texture = tex,
                    CustomMinimumSize = new Vector2(44, 44),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                };
                _iconBar.AddChild(rect);
            }
        }
        log.AppendLine($"[{(loaded == SampleIcons.Length ? "OK" : "WARN")}] SVG Icons sample loaded: {loaded}/{SampleIcons.Length} (108 total in res://assets/icons)");
    }

    private void VerifyLoadingTextures(StringBuilder log)
    {
        int loaded = 0;
        foreach (string path in LoadingImages)
        {
            var tex = GD.Load<Texture2D>(path);
            if (tex != null)
            {
                loaded++;
                var rect = new TextureRect
                {
                    Texture = tex,
                    CustomMinimumSize = new Vector2(110, 62),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                };
                _loadingBar.AddChild(rect);
            }
        }
        log.AppendLine($"[{(loaded == LoadingImages.Length ? "OK" : "WARN")}] Loading JPG textures: {loaded}/{LoadingImages.Length}");
    }

    private void VerifyAudio(StringBuilder log)
    {
        int loaded = 0;
        foreach (string path in SampleAudio)
        {
            var stream = GD.Load<AudioStream>(path);
            if (stream != null)
            {
                loaded++;
                if (path.EndsWith("ak47.mp3", StringComparison.OrdinalIgnoreCase))
                    _testShotStream = stream;
            }
        }
        log.AppendLine($"[{(loaded == SampleAudio.Length ? "OK" : "WARN")}] MP3 Audio sample loaded: {loaded}/{SampleAudio.Length} (91 total in res://assets/audio)");
    }

    private void VerifySqlite(StringBuilder log)
    {
        string projectDir = ProjectSettings.GlobalizePath("res://");
        string candidate = Path.GetFullPath(Path.Combine(projectDir, "..", "data", "ironfall.db"));
        if (!File.Exists(candidate))
        {
            log.AppendLine($"[INFO] SQLite DB not found at {candidate} (copy /data/*.db if running standalone)");
            return;
        }

        try
        {
            using var conn = new SqliteConnection($"Data Source={candidate};Mode=ReadOnly");
            conn.Open();
            using var cmdServers = new SqliteCommand("SELECT COUNT(*) FROM servers", conn);
            long serversCount = Convert.ToInt64(cmdServers.ExecuteScalar());
            using var cmdPlayers = new SqliteCommand("SELECT COUNT(*) FROM players", conn);
            long playersCount = Convert.ToInt64(cmdPlayers.ExecuteScalar());
            log.AppendLine($"[OK] SQLite ironfall.db opened via Microsoft.Data.Sqlite: servers={serversCount}, players={playersCount}");
        }
        catch (Exception ex)
        {
            log.AppendLine($"[FAIL] SQLite read error: {ex.Message}");
        }
    }

    private static T? FindFirst<T>(Node root) where T : Node
    {
        if (root is T match) return match;
        foreach (Node child in root.GetChildren())
        {
            var found = FindFirst<T>(child);
            if (found != null) return found;
        }
        return null;
    }
}
