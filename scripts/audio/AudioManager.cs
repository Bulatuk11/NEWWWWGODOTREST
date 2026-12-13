using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;

namespace IronfallGodot.Audio;

public partial class AudioManager : Node
{
    public static AudioManager Instance { get; private set; } = null!;

    private readonly List<AudioStreamPlayer> _pool2D = new();
    private readonly List<AudioStreamPlayer3D> _pool3D = new();
    private AudioStreamPlayer _musicPlayer = null!;
    private AudioStreamPlayer _ambientPlayer = null!;
    private AudioStreamPlayer _rainPlayer = null!;

    private readonly Dictionary<string, AudioStream> _cache = new();
    private readonly Random _rng = new();
    private int _cursor2D;
    private int _cursor3D;
    private bool _underwater;
    private AudioEffectLowPassFilter? _lowPass;

    public override void _EnterTree()
    {
        Instance = this;
    }

    public override void _Ready()
    {
        for (int i = 0; i < 12; i++)
        {
            var p = new AudioStreamPlayer { Bus = "SFX" };
            AddChild(p);
            _pool2D.Add(p);
        }
        for (int i = 0; i < 16; i++)
        {
            var p3 = new AudioStreamPlayer3D { Bus = "SFX", MaxDistance = 95f, AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance };
            AddChild(p3);
            _pool3D.Add(p3);
        }

        _musicPlayer = new AudioStreamPlayer { Bus = "Music" };
        _ambientPlayer = new AudioStreamPlayer { Bus = "Ambient" };
        _rainPlayer = new AudioStreamPlayer { Bus = "Ambient" };
        AddChild(_musicPlayer);
        AddChild(_ambientPlayer);
        AddChild(_rainPlayer);

        int sfxIdx = AudioServer.GetBusIndex("SFX");
        if (sfxIdx >= 0)
        {
            _lowPass = new AudioEffectLowPassFilter { CutoffHz = 18000f };
            AudioServer.AddBusEffect(sfxIdx, _lowPass);
            AudioServer.SetBusEffectEnabled(sfxIdx, AudioServer.GetBusEffectCount(sfxIdx) - 1, false);
        }
    }

    private AudioStream? LoadStream(string relPath)
    {
        string path = $"res://assets/audio/{relPath}";
        if (_cache.TryGetValue(path, out var s)) return s;
        if (!ResourceLoader.Exists(path)) return null;
        var loaded = ResourceLoader.Load<AudioStream>(path);
        if (loaded != null) _cache[path] = loaded;
        return loaded;
    }

    public void PlayMenuMusic()
    {
        var s = LoadStream("ambient/music_menu.mp3");
        if (s != null && _musicPlayer.Stream != s)
        {
            _musicPlayer.Stream = s;
            _musicPlayer.Play();
        }
    }

    public void StopMusic()
    {
        _musicPlayer.Stop();
    }

    public void UpdateAmbient(string biome, string weather, bool inMenu)
    {
        if (inMenu) { PlayMenuMusic(); return; }
        if (_musicPlayer.Playing) _musicPlayer.Stop();

        string ambPath = biome switch
        {
            "ocean" or "beach" => "ambient/ocean.mp3",
            "mountain" or "snow" => "ambient/wind.mp3",
            "desert" => "ambient/wind.mp3",
            _ => "ambient/forest_birds.mp3",
        };
        var amb = LoadStream(ambPath);
        if (amb != null && (_ambientPlayer.Stream != amb || !_ambientPlayer.Playing))
        {
            _ambientPlayer.Stream = amb;
            _ambientPlayer.VolumeDb = -10f;
            _ambientPlayer.Play();
        }

        bool raining = weather is "rain" or "heavy_rain" or "storm";
        if (raining)
        {
            var r = LoadStream("ambient/rain.mp3");
            if (r != null && !_rainPlayer.Playing)
            {
                _rainPlayer.Stream = r;
                _rainPlayer.VolumeDb = weather == "heavy_rain" || weather == "storm" ? -4f : -10f;
                _rainPlayer.Play();
            }
        }
        else if (_rainPlayer.Playing)
        {
            _rainPlayer.Stop();
        }
    }

    public void SetUnderwaterFilter(bool underwater)
    {
        if (_underwater == underwater || _lowPass == null) return;
        _underwater = underwater;
        int sfxIdx = AudioServer.GetBusIndex("SFX");
        if (sfxIdx >= 0 && AudioServer.GetBusEffectCount(sfxIdx) > 0)
        {
            int effIdx = AudioServer.GetBusEffectCount(sfxIdx) - 1;
            AudioServer.SetBusEffectEnabled(sfxIdx, effIdx, underwater);
            _lowPass.CutoffHz = underwater ? 480f : 18000f;
        }
    }

    public void PlaySfx(string id, float pitchJitter = 0.05f, float volumeDb = 0f)
    {
        string? file = id switch
        {
            "click" => "ui/inv_move.mp3",
            "pickup" => "ui/item_pickup.mp3",
            "drop" => "ui/item_drop.mp3",
            "craft_done" => "ui/craft_done.mp3",
            "jump" => "footsteps/jump.mp3",
            "land" => "footsteps/land.mp3",
            "swing" => "weapons/equip.mp3",
            "equip" => "weapons/equip.mp3",
            "hit_marker" => "weapons/hit_marker.mp3",
            "heal" => "ui/inv_move.mp3",
            "eat" => "ui/item_pickup.mp3",
            "build" => "building/place_wall.mp3",
            "upgrade" => "building/upgrade_stone.mp3",
            "door_open" => "building/door_open.mp3",
            "door_close" => "building/door_close.mp3",
            "chest_open" => "building/chest_open.mp3",
            "code_lock" or "beep" => "building/code_lock.mp3",
            "barrel_break" => "building/barrel_break.mp3",
            "tree_fall" => "harvest/tree_fall.mp3",
            "chop_wood" => _rng.Next(2) == 0 ? "harvest/axe_wood_1.mp3" : "harvest/axe_wood_2.mp3",
            "mine_stone" => "harvest/pickaxe_stone.mp3",
            "mine_ore" => "harvest/pickaxe_ore.mp3",
            "butcher" => "harvest/butcher.mp3",
            "gather_plant" => "harvest/gather_plant.mp3",
            "wolf_bite" => "ambient/wolf.mp3",
            "bear_roar" => "ambient/bear.mp3",
            "car_start" => "ambient/industrial.mp3",
            "dry_fire" => "weapons/shell_drop.mp3",
            _ => null,
        };
        if (file == null) return;
        var stream = LoadStream(file);
        if (stream == null) return;

        var p = _pool2D[_cursor2D++ % _pool2D.Count];
        p.Stream = stream;
        p.VolumeDb = volumeDb;
        p.PitchScale = 1f + (float)(_rng.NextDouble() * 2.0 - 1.0) * pitchJitter;
        p.Play();
    }

    public void PlayFootstep(string surface)
    {
        int n = _rng.Next(1, 5);
        string file = surface switch
        {
            "water" => _rng.Next(2) == 0 ? "footsteps/swim_1.mp3" : "footsteps/water_splash.mp3",
            "sand" => $"footsteps/sand_{n}.mp3",
            "snow" => $"footsteps/snow_{n}.mp3",
            "stone" => $"footsteps/stone_{n}.mp3",
            "metal" => $"footsteps/metal_{n}.mp3",
            "wood" => $"footsteps/wood_{n}.mp3",
            _ => $"footsteps/grass_{n}.mp3",
        };
        var stream = LoadStream(file);
        if (stream == null) return;
        var p = _pool2D[_cursor2D++ % _pool2D.Count];
        p.Stream = stream;
        p.VolumeDb = -7f;
        p.PitchScale = 0.94f + (float)_rng.NextDouble() * 0.14f;
        p.Play();
    }

    public void PlayWeaponShot(string weaponId, bool suppressed, Vector3 worldPos)
    {
        string file = weaponId switch
        {
            "hunting_bow" or "crossbow" => "weapons/bow.mp3",
            "revolver" or "m92_pistol" => "weapons/pistol.mp3",
            "pump_shotgun" or "waterpipe_shotgun" => "weapons/shotgun.mp3",
            "smg" or "mp5" => "weapons/smg.mp3",
            "bolt_sniper" => "weapons/sniper.mp3",
            "rocket_launcher" => "weapons/rocket_launch.mp3",
            _ => "weapons/ak47.mp3",
        };
        Play3D(file, worldPos, suppressed ? -8f : 0f, suppressed ? 1.25f : 1.0f);
    }

    public void PlayWeaponReload(string weaponId)
    {
        string file = weaponId switch
        {
            "revolver" or "m92_pistol" => "weapons/reload_pistol.mp3",
            "pump_shotgun" or "waterpipe_shotgun" => "weapons/reload_shotgun.mp3",
            _ => "weapons/reload_rifle.mp3",
        };
        var s = LoadStream(file);
        if (s == null) return;
        var p = _pool2D[_cursor2D++ % _pool2D.Count];
        p.Stream = s;
        p.VolumeDb = -2f;
        p.PitchScale = 1f;
        p.Play();
    }

    public void PlayExplosion(Vector3 pos)
    {
        Play3D("weapons/explosion.mp3", pos, 3f, 0.95f);
    }

    public void Play3D(string relPath, Vector3 pos, float volumeDb = 0f, float pitch = 1f)
    {
        var s = LoadStream(relPath);
        if (s == null) return;
        var p = _pool3D[_cursor3D++ % _pool3D.Count];
        p.GlobalPosition = pos;
        p.Stream = s;
        p.VolumeDb = volumeDb;
        p.PitchScale = pitch + (float)(_rng.NextDouble() * 0.08 - 0.04);
        p.Play();
    }
}
