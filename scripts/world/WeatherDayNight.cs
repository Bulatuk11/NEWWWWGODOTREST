using Godot;
using System;
using IronfallGodot.Core;

namespace IronfallGodot.World;

public partial class WeatherDayNight : Node3D
{
    public float TimeOfDay { get; set; } = 0.36f; // 0..1 (0.25 sunrise, 0.5 noon, 0.75 sunset)
    public float DayLengthSeconds { get; set; } = 1200f; // 20 min full cycle
    public string CurrentWeather { get; private set; } = "clear";
    public float WeatherIntensity { get; private set; } = 0f;
    public float WindStrength { get; private set; } = 0.35f;
    public float WindAngle { get; private set; } = 0.4f;

    private DirectionalLight3D _sun = null!;
    private WorldEnvironment _worldEnv = null!;
    private Godot.Environment _env = null!;
    private ShaderMaterial _skyMat = null!;
    private GpuParticles3D _rainParticles = null!;
    private GpuParticles3D _snowParticles = null!;

    private float _weatherTimer = 180f;
    private float _lightningFlash;
    private readonly Random _rng = new();

    public override void _Ready()
    {
        _sun = new DirectionalLight3D
        {
            Name = "SunLight",
            ShadowEnabled = GameConfig.Instance.Current.ShadowQuality > 0,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 260f,
        };
        AddChild(_sun);

        var skyShader = ResourceLoader.Load<Shader>("res://assets/shaders/sky.gdshader");
        _skyMat = new ShaderMaterial { Shader = skyShader };
        var sky = new Sky { SkyMaterial = _skyMat };

        _env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = sky,
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightSkyContribution = 0.7f,
            TonemapMode = Godot.Environment.ToneMapper.Aces,
            SsaoEnabled = GameConfig.Instance.Current.GraphicsPreset is "high" or "ultra",
            GlowEnabled = true,
            GlowIntensity = 0.45f,
            GlowBloom = 0.25f,
            FogEnabled = true,
            FogLightColor = new Color(0.65f, 0.76f, 0.86f),
            FogDensity = 0.0012f,
        };
        _worldEnv = new WorldEnvironment { Name = "WorldEnvironment", Environment = _env };
        AddChild(_worldEnv);

        _rainParticles = CreatePrecipParticles(false);
        _snowParticles = CreatePrecipParticles(true);
        AddChild(_rainParticles);
        AddChild(_snowParticles);
    }

    private static GpuParticles3D CreatePrecipParticles(bool snow)
    {
        var pmat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(22f, 2f, 22f),
            Direction = new Vector3(0.08f, -1f, 0.04f),
            Spread = snow ? 14f : 3f,
            InitialVelocityMin = snow ? 3.5f : 19f,
            InitialVelocityMax = snow ? 5.5f : 24f,
            Gravity = new Vector3(0f, snow ? -1.5f : -9.8f, 0f),
        };
        var mesh = snow
            ? new BoxMesh { Size = new Vector3(0.06f, 0.06f, 0.06f) }
            : new BoxMesh { Size = new Vector3(0.018f, 0.48f, 0.018f) };

        var mat = new StandardMaterial3D
        {
            AlbedoColor = snow ? new Color(0.92f, 0.96f, 1f, 0.78f) : new Color(0.72f, 0.82f, 0.94f, 0.45f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        mesh.Material = mat;

        return new GpuParticles3D
        {
            Name = snow ? "SnowParticles" : "RainParticles",
            Amount = snow ? 900 : 1400,
            Lifetime = snow ? 3.5f : 1.1f,
            Emitting = false,
            ProcessMaterial = pmat,
            DrawPass1 = mesh,
        };
    }

    public void SetWeather(string weatherType, float intensity = 0.75f)
    {
        CurrentWeather = weatherType;
        WeatherIntensity = Math.Clamp(intensity, 0f, 1f);
        EventBus.Instance.EmitWeatherChanged(CurrentWeather, WeatherIntensity);
    }

    public void UpdateCycle(float dt, Vector3 playerPos)
    {
        TimeOfDay = (TimeOfDay + dt / MathF.Max(60f, DayLengthSeconds)) % 1f;

        // Sun elevation angle (-PI/2 midnight .. +PI/2 noon)
        float angle = (TimeOfDay - 0.25f) * MathF.PI * 2f;
        float sunY = MathF.Sin(angle);
        float sunX = MathF.Cos(angle);
        var sunDir = new Vector3(sunX, sunY, -0.35f).Normalized();

        _sun.LookAtFromPosition(Vector3.Zero, -sunDir, Vector3.Up);
        float dayFactor = Math.Clamp((sunY + 0.12f) / 0.35f, 0f, 1f);

        // Weather progression
        _weatherTimer -= dt;
        if (_weatherTimer <= 0f)
        {
            _weatherTimer = 140f + (float)_rng.NextDouble() * 160f;
            string[] pool = { "clear", "clear", "cloudy", "rain", "heavy_rain", "fog", "storm", "windy" };
            string next = pool[_rng.Next(pool.Length)];
            if (WorldNoise.GetBiome(playerPos.X, playerPos.Z) == "snow" && next is "rain" or "heavy_rain")
                next = "snow";
            SetWeather(next, 0.55f + (float)_rng.NextDouble() * 0.45f);
        }

        if (_lightningFlash > 0f)
            _lightningFlash = MathF.Max(0f, _lightningFlash - dt * 4.5f);
        else if (CurrentWeather == "storm" && _rng.NextDouble() < dt * 0.09)
            _lightningFlash = 1.0f;

        bool overcast = CurrentWeather is "cloudy" or "rain" or "heavy_rain" or "storm" or "fog" or "snow";
        float overcastAmt = CurrentWeather switch
        {
            "cloudy" => 0.45f,
            "windy" => 0.25f,
            "rain" => 0.72f,
            "heavy_rain" => 0.90f,
            "storm" => 0.95f,
            "fog" => 0.80f,
            "snow" => 0.68f,
            _ => 0.0f,
        };

        float dusk = MathF.Max(0f, 1f - MathF.Abs(sunY) * 4.2f) * (sunY > -0.15f ? 1f : 0f);
        Color dayCol = new Color(1.0f, 0.96f, 0.90f).Lerp(new Color(1.0f, 0.62f, 0.36f), dusk * 0.75f);
        Color nightCol = new Color(0.28f, 0.38f, 0.56f);
        _sun.LightColor = nightCol.Lerp(dayCol, dayFactor);
        _sun.LightEnergy = Mathf.Lerp(0.18f, 1.35f * (1f - overcastAmt * 0.55f), dayFactor) + _lightningFlash * 2.4f;
        _sun.ShadowEnabled = GameConfig.Instance.Current.ShadowQuality > 0;

        _skyMat.SetShaderParameter("sun_height", sunY);
        _skyMat.SetShaderParameter("cloud_cover", overcast ? 0.85f : 0.25f);
        _skyMat.SetShaderParameter("overcast", overcastAmt);

        float targetFog = CurrentWeather switch
        {
            "fog" => 0.011f,
            "heavy_rain" or "storm" => 0.0045f,
            "snow" => 0.0052f,
            "rain" => 0.0028f,
            _ => 0.0010f,
        };
        _env.FogDensity = Mathf.Lerp(_env.FogDensity, targetFog, dt * 1.5f);
        _env.FogLightColor = new Color(0.14f, 0.17f, 0.23f).Lerp(new Color(0.68f, 0.78f, 0.88f), dayFactor);
        _env.AmbientLightEnergy = Mathf.Lerp(0.28f, 0.62f, dayFactor);

        WindStrength = CurrentWeather switch
        {
            "storm" or "windy" => 0.95f,
            "heavy_rain" => 0.72f,
            "rain" or "snow" => 0.48f,
            _ => 0.28f,
        };

        // Follow player for precipitation particles
        string biome = WorldNoise.GetBiome(playerPos.X, playerPos.Z);
        bool isSnow = CurrentWeather == "snow" || (biome == "snow" && CurrentWeather is "rain" or "heavy_rain");
        bool isRain = !isSnow && CurrentWeather is "rain" or "heavy_rain" or "storm";

        _rainParticles.GlobalPosition = playerPos + new Vector3(0f, 16f, 0f);
        _snowParticles.GlobalPosition = playerPos + new Vector3(0f, 14f, 0f);
        _rainParticles.Emitting = isRain;
        _snowParticles.Emitting = isSnow;
    }
}
