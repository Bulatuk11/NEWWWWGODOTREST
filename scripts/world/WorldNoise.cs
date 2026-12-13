using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;

namespace IronfallGodot.World;

public struct RoadSampleInfo
{
    public float Factor;
    public string Surface; // none, asphalt, damaged, dirt
    public float Dist;
    public float HalfWidth;
    public float TangentX;
    public float TangentZ;
}

public struct WaterSurfaceInfo
{
    public bool HasWater;
    public float WaterY;
    public float FlowX;
    public float FlowZ;
    public bool Frozen;
    public float Depth;
    public string Kind; // ocean, river, creek, lake, swamp
}

public static class WorldNoise
{
    private struct RoadSubSeg
    {
        public string RoadId;
        public string Surface;
        public float HalfWidth;
        public float X1, Z1, X2, Z2, Dx, Dz, LenSq, Tx, Tz;
    }

    private const float RoadGridCell = 36f;
    private const int RoadGridStride = 256;

    private static uint _seed = GameConstants.DefaultWorldSeed;
    private static double _hashPhase;
    private static float _offsetX, _offsetZ;
    private static float _ridgeOffsetX, _ridgeOffsetZ;
    private static float _biomeOffsetX, _biomeOffsetZ;
    private static float _riverPhase, _riverShift;
    private static float _mtnNorthShiftX, _mtnNorthShiftZ;
    private static float _mtnSouthShiftX, _mtnSouthShiftZ;
    private static float _bridgeCenterX, _bridgeNorthX;

    private static readonly Dictionary<int, List<RoadSubSeg>> _roadGrid = new();
    public static readonly List<RoadPolylineDef> RoadPolylines = new();

    private static readonly float[] MissileSiloPos = { -470f, -540f, 12.0f, 18.0f, -8.5f }; // x, z, padHeight, shaftRadius, vaultHeight

    static WorldNoise()
    {
        InitWorldSeed(GameConstants.DefaultWorldSeed);
    }

    private static Func<double> CreateSeedRng(uint seed)
    {
        uint s = seed == 0 ? 1u : seed;
        return () =>
        {
            s = unchecked(s * 1664525u + 1013904223u);
            return s / 4294967296.0;
        };
    }

    private static int RoadCellKey(int cx, int cz) => (cx + 128) * RoadGridStride + (cz + 128);

    public static uint InitWorldSeed(uint seed)
    {
        uint normSeed = seed == 0 ? GameConstants.DefaultWorldSeed : seed;
        _seed = normSeed;
        var rng = CreateSeedRng(normSeed);
        _hashPhase = 10.0 + rng() * 90.0;
        _offsetX = (float)((rng() - 0.5) * 420.0);
        _offsetZ = (float)((rng() - 0.5) * 420.0);
        _ridgeOffsetX = (float)((rng() - 0.5) * 320.0);
        _ridgeOffsetZ = (float)((rng() - 0.5) * 320.0);
        _biomeOffsetX = (float)((rng() - 0.5) * 260.0);
        _biomeOffsetZ = (float)((rng() - 0.5) * 260.0);
        _riverPhase = (float)((rng() - 0.5) * 0.9);
        _riverShift = (float)((rng() - 0.5) * 22.0);
        _mtnNorthShiftX = (float)((rng() - 0.5) * 60.0);
        _mtnNorthShiftZ = (float)((rng() - 0.5) * 36.0);
        _mtnSouthShiftX = (float)((rng() - 0.5) * 70.0);
        _mtnSouthShiftZ = (float)((rng() - 0.5) * 45.0);

        _bridgeCenterX = GetRiverCenterX(45f);
        _bridgeNorthX = GetRiverCenterX(-360f);

        BuildSeededRoadNetwork(normSeed);
        return _seed;
    }

    public static uint GetWorldSeed() => _seed;

    private static void BuildSeededRoadNetwork(uint seed)
    {
        _roadGrid.Clear();
        RoadPolylines.Clear();

        var rng = CreateSeedRng(seed ^ 0x9e3779b9u);
        float bcX = _bridgeCenterX;
        float bnX = _bridgeNorthX;

        var routes = new (string Id, string Surface, float HalfW, float MaxCurve, (float X, float Z)[] Pts)[]
        {
            ("hwy_center_ring", "asphalt", 4.5f, 26f, new[] { (-20f,110f), (-190f,240f), (-380f,225f), (-540f,190f), (-360f,-130f), (-580f,-390f), (-220f,-500f), (-120f,-240f), (-20f,110f) }),
            ("hwy_bridge_south", "asphalt", 4.5f, 22f, new[] { (-20f,110f), (bcX-38f,45f), (bcX+38f,45f), (185f,105f), (330f,340f), (140f,500f) }),
            ("hwy_bridge_north", "asphalt", 4.4f, 24f, new[] { (-220f,-500f), (bnX-42f,-360f), (bnX+42f,-360f), (260f,-240f), (460f,-560f) }),
            ("hwy_north_loop", "asphalt", 4.3f, 28f, new[] { (-220f,-500f), (-560f,-840f), (-110f,-890f), (165f,-680f), (460f,-560f), (840f,-520f), (700f,-80f) }),
            ("hwy_east_coast", "asphalt", 4.3f, 26f, new[] { (700f,-80f), (520f,180f), (760f,430f), (540f,810f), (140f,500f) }),
            ("hwy_south_west", "asphalt", 4.2f, 24f, new[] { (-190f,240f), (-255f,510f), (-360f,780f), (-820f,620f) }),
            ("dirt_east_spur", "dirt", 3.1f, 32f, new[] { (185f,105f), (260f,-240f) }),
            ("dirt_settlement_trail", "dirt", 3.0f, 28f, new[] { (-120f,-240f), (260f,-240f), (520f,180f) }),
            ("dirt_swamp_west", "dirt", 2.9f, 34f, new[] { (-540f,190f), (-520f,440f), (-360f,780f) }),
            ("dirt_desert_loop", "dirt", 3.0f, 30f, new[] { (330f,340f), (545f,515f), (760f,430f) }),
            ("dirt_west_ridge", "dirt", 2.9f, 30f, new[] { (-820f,620f), (-740f,180f), (-580f,-390f) }),
        };

        bool IsBridgeLeg(float ax, float az, float bx, float bz) =>
            (MathF.Abs(az - 45f) < 4f && MathF.Abs(bz - 45f) < 4f && MathF.Abs((ax + bx) * 0.5f - bcX) < 60f) ||
            (MathF.Abs(az + 360f) < 4f && MathF.Abs(bz + 360f) < 4f && MathF.Abs((ax + bx) * 0.5f - bnX) < 60f);

        foreach (var route in routes)
        {
            var pts = new List<float[]>();
            for (int i = 0; i < route.Pts.Length - 1; i++)
            {
                var (ax, az) = route.Pts[i];
                var (bx, bz) = route.Pts[i + 1];
                float dx = bx - ax, dz = bz - az;
                float len = MathF.Sqrt(dx * dx + dz * dz);
                if (len < 1e-4f) len = 1f;
                float nx = -dz / len, nz = dx / len;

                bool bridge = IsBridgeLeg(ax, az, bx, bz);
                int steps = Math.Max(4, (int)MathF.Round(len / 22f));
                float amp1 = bridge ? 0f : (float)((rng() - 0.5) * 2.0 * Math.Min(route.MaxCurve, len * 0.16));
                float amp2 = bridge ? 0f : (float)((rng() - 0.5) * 2.0 * Math.Min(route.MaxCurve * 0.65, len * 0.1));
                float phase = (float)(rng() * Math.PI * 2.0);

                for (int s = 0; s < steps; s++)
                {
                    float t = s / (float)steps;
                    float env = MathF.Sin(t * MathF.PI);
                    float lateral = env * (amp1 * MathF.Sin(t * MathF.PI) + amp2 * MathF.Sin(t * MathF.PI * 2f + phase));
                    pts.Add(new[] { ax + dx * t + nx * lateral, az + dz * t + nz * lateral });
                }
            }
            var last = route.Pts[^1];
            pts.Add(new[] { last.X, last.Z });
            RoadPolylines.Add(new RoadPolylineDef
            {
                Id = route.Id,
                Surface = route.Surface,
                HalfWidth = route.HalfW,
                Points = pts,
            });

            float outerPad = route.HalfW + 5.5f;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                float x1 = pts[i][0], z1 = pts[i][1];
                float x2 = pts[i + 1][0], z2 = pts[i + 1][1];
                float dx = x2 - x1, dz = z2 - z1;
                float lenSq = dx * dx + dz * dz;
                float len = MathF.Sqrt(lenSq);
                if (len < 1e-4f) len = 1f;
                var seg = new RoadSubSeg
                {
                    RoadId = route.Id,
                    Surface = route.Surface,
                    HalfWidth = route.HalfW,
                    X1 = x1, Z1 = z1, X2 = x2, Z2 = z2,
                    Dx = dx, Dz = dz, LenSq = lenSq,
                    Tx = dx / len, Tz = dz / len,
                };
                int minCx = (int)MathF.Floor((MathF.Min(x1, x2) - outerPad) / RoadGridCell);
                int maxCx = (int)MathF.Floor((MathF.Max(x1, x2) + outerPad) / RoadGridCell);
                int minCz = (int)MathF.Floor((MathF.Min(z1, z2) - outerPad) / RoadGridCell);
                int maxCz = (int)MathF.Floor((MathF.Max(z1, z2) + outerPad) / RoadGridCell);
                for (int cx = minCx; cx <= maxCx; cx++)
                {
                    for (int cz = minCz; cz <= maxCz; cz++)
                    {
                        int key = RoadCellKey(cx, cz);
                        if (!_roadGrid.TryGetValue(key, out var list))
                        {
                            list = new List<RoadSubSeg>();
                            _roadGrid[key] = list;
                        }
                        list.Add(seg);
                    }
                }
            }
        }
    }

    private static float Hash2(int ix, int iz)
    {
        double n = Math.Sin(ix * 127.1 + iz * 311.7 + _hashPhase) * 43758.5453123;
        return (float)(n - Math.Floor(n));
    }

    public static float Smoothstep(float t)
    {
        float c = Math.Clamp(t, 0f, 1f);
        return c * c * (3f - 2f * c);
    }

    public static float ValueNoise2D(float x, float z)
    {
        int ix = (int)MathF.Floor(x);
        int iz = (int)MathF.Floor(z);
        float fx = Smoothstep(x - ix);
        float fz = Smoothstep(z - iz);

        float v00 = Hash2(ix, iz);
        float v10 = Hash2(ix + 1, iz);
        float v01 = Hash2(ix, iz + 1);
        float v11 = Hash2(ix + 1, iz + 1);

        float a = v00 + (v10 - v00) * fx;
        float b = v01 + (v11 - v01) * fx;
        return a + (b - a) * fz;
    }

    public static float Fbm(float x, float z, int octaves = 4)
    {
        float sum = 0f, amp = 0.5f, freq = 1f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += ValueNoise2D(x * freq, z * freq) * amp;
            norm += amp;
            amp *= 0.5f;
            freq *= 2.03f;
        }
        return sum / norm;
    }

    private static float RidgedFbm(float x, float z, int octaves = 4)
    {
        float sum = 0f, amp = 0.5f, freq = 1f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            float n = ValueNoise2D(x * freq, z * freq);
            float ridge = 1f - MathF.Abs(n * 2f - 1f);
            sum += ridge * ridge * amp;
            norm += amp;
            amp *= 0.5f;
            freq *= 2.07f;
        }
        return sum / norm;
    }

    public static RoadSampleInfo GetRoadSurfaceAt(float x, float z)
    {
        int cx = (int)MathF.Floor(x / RoadGridCell);
        int cz = (int)MathF.Floor(z / RoadGridCell);
        if (!_roadGrid.TryGetValue(RoadCellKey(cx, cz), out var candidates) || candidates.Count == 0)
            return new RoadSampleInfo { Surface = "none", Dist = 9999f, TangentX = 1f };

        float bestScore = -1f, bestDist = 9999f;
        int bestIdx = -1;
        for (int i = 0; i < candidates.Count; i++)
        {
            var seg = candidates[i];
            float t = seg.LenSq > 0 ? Math.Clamp(((x - seg.X1) * seg.Dx + (z - seg.Z1) * seg.Dz) / seg.LenSq, 0f, 1f) : 0f;
            float d = GameMath.Hypot(x - (seg.X1 + t * seg.Dx), z - (seg.Z1 + t * seg.Dz));
            float outer = seg.HalfWidth + 4f;
            if (d > outer) continue;
            float f = d < seg.HalfWidth ? 1f : 1f - (d - seg.HalfWidth) / 4f;
            float prio = seg.Surface == "asphalt" ? f + 0.05f : f;
            if (prio > bestScore)
            {
                bestScore = prio;
                bestDist = d;
                bestIdx = i;
            }
        }
        if (bestIdx < 0)
            return new RoadSampleInfo { Surface = "none", Dist = 9999f, TangentX = 1f };

        var bestSeg = candidates[bestIdx];
        float factor = bestDist < bestSeg.HalfWidth ? 1f : MathF.Max(0f, 1f - (bestDist - bestSeg.HalfWidth) / 4f);
        string surface = bestSeg.Surface;
        if (surface == "asphalt")
        {
            float dmg = Fbm((x + _offsetX) * 0.032f + 12.1f, (z + _offsetZ) * 0.032f - 8.4f, 2);
            if (dmg > 0.59f) surface = "damaged";
        }
        return new RoadSampleInfo
        {
            Factor = factor,
            Surface = surface,
            Dist = bestDist,
            HalfWidth = bestSeg.HalfWidth,
            TangentX = bestSeg.Tx,
            TangentZ = bestSeg.Tz,
        };
    }

    public static float GetRoadFactor(float x, float z) => GetRoadSurfaceAt(x, z).Factor;

    public static float GetRiverCenterX(float z) =>
        MathF.Sin(z * 0.0052f + _riverPhase) * 108f +
        MathF.Cos(z * 0.011f - _riverPhase * 0.6f) * 32f +
        35f + _riverShift;

    private static (float Dist, float T) PolylineDist(float x, float z, (float X, float Z)[] pts)
    {
        float bestD = 9999f, bestT = 0f;
        for (int i = 0; i < pts.Length - 1; i++)
        {
            float x1 = pts[i].X, z1 = pts[i].Z;
            float x2 = pts[i + 1].X, z2 = pts[i + 1].Z;
            float dx = x2 - x1, dz = z2 - z1;
            float lenSq = dx * dx + dz * dz;
            float segT = lenSq > 0 ? Math.Clamp(((x - x1) * dx + (z - z1) * dz) / lenSq, 0f, 1f) : 0f;
            float d = GameMath.Hypot(x - (x1 + segT * dx), z - (z1 + segT * dz));
            if (d < bestD) { bestD = d; bestT = (i + segT) / (pts.Length - 1); }
        }
        return (bestD, bestT);
    }

    private static (float Dist, float T) GetEastCreekDist(float x, float z) => PolylineDist(x, z, new[]
    {
        (388f, -18f), (325f, -4f), (262f, 14f), (232f, 22f), (172f, 28f), (110f, 32f), (52f + _riverShift * 0.6f, 30f)
    });

    private static (float Dist, float T) GetWestCreekDist(float x, float z) => PolylineDist(x, z, new[]
    {
        (-415f, -24f), (-315f, -8f), (-215f, 10f), (-125f, 16f), (-25f + _riverShift * 0.6f, 22f)
    });

    public static float GetSwampFactor(float x, float z)
    {
        float dMain = GameMath.Hypot((x + 455f) * 0.9f, (z - 455f) * 1.05f);
        float f1 = dMain < 185f ? 1f - Smoothstep(MathF.Max(0f, dMain - 75f) / 110f) : 0f;
        float dPocket = GameMath.Hypot(x - 360f, z - 660f);
        float f2 = dPocket < 115f ? 1f - Smoothstep(MathF.Max(0f, dPocket - 45f) / 70f) : 0f;
        return MathF.Max(f1, f2);
    }

    public static float GetPlainsFactor(float x, float z)
    {
        float n = Fbm((x + _biomeOffsetX) * 0.0022f + 51.3f, (z + _biomeOffsetZ) * 0.0022f - 27.4f, 3);
        float central = MathF.Max(0f, 1f - GameMath.Hypot(x + 90f, z - 290f) / 315f);
        float eastMeadow = MathF.Max(0f, 1f - GameMath.Hypot(x - 420f, z - 360f) / 230f);
        float westMeadow = MathF.Max(0f, 1f - GameMath.Hypot(x + 250f, z - 35f) / 195f);
        float raw = MathF.Max(central * 0.85f, MathF.Max(eastMeadow * 0.8f, westMeadow * 0.78f)) + (n - 0.5f) * 0.55f;
        return Math.Clamp((raw - 0.35f) * 2.4f, 0f, 1f);
    }

    public static float GetForestDensityAt(float x, float z)
    {
        float bx = x + _biomeOffsetX * 0.7f, bz = z + _biomeOffsetZ * 0.7f;
        float warpX = bx + (Fbm(bx * 0.004f + 3.1f, bz * 0.004f - 7.2f, 2) - 0.5f) * 90f;
        float warpZ = bz + (Fbm(bx * 0.004f - 8.4f, bz * 0.004f + 5.9f, 2) - 0.5f) * 90f;
        float grove = Fbm(warpX * 0.0075f + 17.2f, warpZ * 0.0075f + 31.8f, 3);
        float micro = Fbm(bx * 0.022f - 4.1f, bz * 0.022f + 9.3f, 2);
        return Math.Clamp(grove * 0.75f + micro * 0.25f, 0f, 1f);
    }

    public static float GetTerrainHeight(float x, float z)
    {
        float sx = x + _offsetX;
        float sz = z + _offsetZ;

        float r = GameMath.Hypot(x, z);
        float islandMask = Math.Clamp(1f - MathF.Pow(r / (GameConstants.WorldHalfSize - 85f), 3.1f), 0f, 1f);
        float isletWest = MathF.Max(0f, 1f - GameMath.Hypot(x + 980f, z + 380f) / 215f);
        float isletEast = MathF.Max(0f, 1f - GameMath.Hypot(x - 1020f, z - 660f) / 205f);
        islandMask = MathF.Max(islandMask, MathF.Max(isletWest * 0.86f, isletEast * 0.86f));

        float warpX = sx + (Fbm(sx * 0.0018f + 2.4f, sz * 0.0018f - 5.1f, 2) - 0.5f) * 160f;
        float warpZ = sz + (Fbm(sx * 0.0018f - 6.7f, sz * 0.0018f + 8.3f, 2) - 0.5f) * 160f;

        float macro = Fbm(warpX * 0.0017f + 10.2f, warpZ * 0.0017f + 10.2f, 4);
        float meso = Fbm(warpX * 0.0061f - 5.0f, warpZ * 0.0061f + 3.0f, 3);
        float detail = Fbm(sx * 0.019f + 1.3f, sz * 0.019f - 2.7f, 2);
        float ridge = RidgedFbm(warpX * 0.0028f + _ridgeOffsetX * 0.01f + 14.5f, warpZ * 0.0028f + _ridgeOffsetZ * 0.01f - 9.2f, 4);

        float rawHills = macro * 31f + meso * 11.5f + (ridge - 0.35f) * 14f + (detail - 0.5f) * 2.8f - 5.2f;
        const float stepSize = 10.5f;
        float modVal = ((rawHills % stepSize) + stepSize) % stepSize;
        float plateauBand = MathF.Floor(rawHills / stepSize) * stepSize + Smoothstep(modVal / stepSize) * stepSize;
        float plateauWeight = Smoothstep((macro - 0.44f) * 3.2f) * 0.45f;
        float h = (rawHills * (1f - plateauWeight) + plateauBand * plateauWeight) * islandMask;

        float valleyNoise = Fbm(warpX * 0.0032f - 12.1f, warpZ * 0.0032f + 19.4f, 2);
        if (valleyNoise < 0.37f && islandMask > 0.32f)
            h -= (0.37f - valleyNoise) * 22f * islandMask;

        float road = GetRoadSurfaceAt(x, z).Factor;
        float gorgeLine = MathF.Abs(Fbm(warpX * 0.0025f + 41.2f, warpZ * 0.0025f - 18.7f, 2) - 0.5f);
        if (gorgeLine < 0.052f && islandMask > 0.4f)
        {
            float gf = 1f - gorgeLine / 0.052f;
            h -= MathF.Pow(gf, 1.45f) * 9.5f * (1f - road);
        }

        float mtnNorth = GameMath.Hypot(x + 60f + _mtnNorthShiftX, z + 640f + _mtnNorthShiftZ);
        if (mtnNorth < 395f)
            h += MathF.Pow(1f - mtnNorth / 395f, 1.55f) * (40f + ridge * 30f) * (0.68f + 0.38f * meso);

        float mtnEast = GameMath.Hypot(x - 395f, z - 25f);
        if (mtnEast < 245f)
            h += MathF.Pow(1f - mtnEast / 245f, 1.65f) * (25f + ridge * 18f) * (0.68f + 0.36f * meso);

        float mtnNorthWest = GameMath.Hypot(x + 670f, z + 610f);
        if (mtnNorthWest < 260f)
            h += MathF.Pow(1f - mtnNorthWest / 260f, 1.68f) * (24f + ridge * 18f);

        float mtnSouthRidge = GameMath.Hypot(x - 25f + _mtnSouthShiftX, z - 690f + _mtnSouthShiftZ);
        if (mtnSouthRidge < 210f)
            h += MathF.Pow(1f - mtnSouthRidge / 210f, 1.72f) * (18f + ridge * 15f) * (1f - road * 0.75f);

        float cliffWest = GameMath.Hypot((x + 760f) * 1.2f, (z - 220f) * 0.65f);
        if (cliffWest < 195f)
            h += Smoothstep(1f - cliffWest / 195f) * (14.5f + ridge * 6f);

        float plains = GetPlainsFactor(x, z);
        if (plains > 0.05f)
        {
            float gentleH = 4.8f + macro * 5.6f + (meso - 0.5f) * 2.2f;
            h = h * (1f - plains * 0.68f) + gentleH * (plains * 0.68f);
        }

        float swamp = GetSwampFactor(x, z);
        if (swamp > 0.02f)
        {
            float hummock = Fbm(sx * 0.045f + 7.1f, sz * 0.045f - 3.3f, 2);
            float swampTarget = -0.65f + hummock * 1.75f;
            h = h * (1f - swamp * 0.92f) + swampTarget * (swamp * 0.92f);
        }

        if (islandMask < 0.24f)
            h -= (0.24f - islandMask) * 32f;

        float riverX = GetRiverCenterX(z);
        float riverDist = MathF.Abs(x - riverX);
        if (riverDist < 28f && MathF.Abs(z) < GameConstants.WorldHalfSize - 140f)
        {
            float factor = MathF.Cos((riverDist / 28f) * (MathF.PI * 0.5f));
            float bankNoise = (Fbm(sx * 0.04f, sz * 0.04f, 2) - 0.5f) * 0.75f;
            float carved = -2.6f - factor * 3.5f + bankNoise * (1f - factor);
            h = h * (1f - factor * 0.88f) + carved * (factor * 0.88f);
        }

        float tarnD = GameMath.Hypot(x - 392f, z + 18f);
        if (tarnD < 44f)
        {
            float tf = MathF.Cos((tarnD / 44f) * (MathF.PI * 0.5f));
            h = h * (1f - tf * 0.82f) + (8.4f - tf * 1.4f) * (tf * 0.82f);
        }

        var eastCreek = GetEastCreekDist(x, z);
        if (eastCreek.Dist < 13f && eastCreek.T > 0.04f)
        {
            float cf = MathF.Cos((eastCreek.Dist / 13f) * (MathF.PI * 0.5f));
            float drop = Smoothstep((eastCreek.T - 0.42f) / 0.16f);
            float creekBed = 10.5f * (1f - drop) + 0.8f * drop - eastCreek.T * 2.2f - cf * 1.3f;
            h = h * (1f - cf * 0.78f) + creekBed * (cf * 0.78f);
        }

        var westCreek = GetWestCreekDist(x, z);
        if (westCreek.Dist < 11f)
        {
            float cf = MathF.Cos((westCreek.Dist / 11f) * (MathF.PI * 0.5f));
            float creekBed = 2.8f - westCreek.T * 3.8f - cf * 1.1f;
            h = h * (1f - cf * 0.75f) + creekBed * (cf * 0.75f);
        }

        float lakeD = GameMath.Hypot(x + 120f, z - 520f);
        if (lakeD < 82f)
            h -= MathF.Cos((lakeD / 82f) * (MathF.PI * 0.5f)) * 10.5f;

        float northPondD = GameMath.Hypot(x + 215f, z + 315f);
        if (northPondD < 40f)
        {
            float pf = MathF.Cos((northPondD / 40f) * (MathF.PI * 0.5f));
            h = h * (1f - pf * 0.78f) + (1.6f - pf * 1.6f) * (pf * 0.78f);
        }

        if (road > 0.05f && riverDist > 26f && h > GameConstants.WaterLevel + 0.45f)
        {
            float macroN = (
                Fbm((warpX + 10f) * 0.0017f + 10.2f, warpZ * 0.0017f + 10.2f, 3) +
                Fbm((warpX - 10f) * 0.0017f + 10.2f, warpZ * 0.0017f + 10.2f, 3) +
                Fbm(warpX * 0.0017f + 10.2f, (warpZ + 10f) * 0.0017f + 10.2f, 3) +
                Fbm(warpX * 0.0017f + 10.2f, (warpZ - 10f) * 0.0017f + 10.2f, 3)) * 0.25f;
            float targetGrade = MathF.Max(GameConstants.WaterLevel + 1.1f, macroN * 26f + 3.2f);
            float blend = road * 0.42f;
            h = h * (1f - blend) + targetGrade * blend;
        }

        foreach (var poi in GameData.Instance.Pois)
        {
            if (poi.Type == "oil_rig") continue;
            float d = GameMath.Hypot(x - poi.X, z - poi.Z);
            float outer = poi.Radius + 32f;
            if (d < outer)
            {
                float targetH = poi.PadHeight ?? 8.5f;
                float blend = d < poi.Radius ? 1f : 1f - Smoothstep((d - poi.Radius) / 32f);
                h = h * (1f - blend) + targetH * blend;
            }
        }

        float siloD = GameMath.Hypot(x - MissileSiloPos[0], z - MissileSiloPos[1]);
        if (siloD < MissileSiloPos[3] + 5f)
        {
            float shaftFloor = MissileSiloPos[4] - 0.35f;
            if (siloD <= MissileSiloPos[3] - 1.5f) h = shaftFloor;
            else
            {
                float t = Smoothstep((siloD - (MissileSiloPos[3] - 1.5f)) / 6.5f);
                h = shaftFloor * (1f - t) + MissileSiloPos[2] * t;
            }
        }

        return h;
    }

    public static float GetTerrainSlope(float x, float z)
    {
        const float eps = 2f;
        float hL = GetTerrainHeight(x - eps, z);
        float hR = GetTerrainHeight(x + eps, z);
        float hD = GetTerrainHeight(x, z - eps);
        float hU = GetTerrainHeight(x, z + eps);
        float dx = (hR - hL) / (2f * eps);
        float dz = (hU - hD) / (2f * eps);
        float grad = GameMath.Hypot(dx, dz);
        return grad / MathF.Sqrt(1f + grad * grad);
    }

    public static WaterSurfaceInfo GetWaterSurfaceAt(float x, float z)
    {
        float groundH = GetTerrainHeight(x, z);
        bool frozen = z < -420f;

        float tarnD = GameMath.Hypot(x - 392f, z + 18f);
        var eastCreek = GetEastCreekDist(x, z);
        if ((tarnD < 36f || (eastCreek.Dist < 8.5f && eastCreek.T <= 0.48f)) && groundH < 11.4f)
        {
            float wy = tarnD < 36f ? 11.2f : 11.2f - eastCreek.T * 1.4f;
            if (groundH < wy)
                return new WaterSurfaceInfo { HasWater = true, WaterY = wy, FlowX = tarnD < 36f ? -0.15f : -0.95f, FlowZ = tarnD < 36f ? 0.05f : 0.25f, Depth = wy - groundH, Kind = tarnD < 36f ? "lake" : "creek" };
        }
        if (eastCreek.Dist < 8.5f && eastCreek.T > 0.48f && groundH < 2.2f)
        {
            float wy = MathF.Max(GameConstants.WaterLevel, 2.0f - (eastCreek.T - 0.48f) * 3.8f);
            if (groundH < wy)
                return new WaterSurfaceInfo { HasWater = true, WaterY = wy, FlowX = -0.95f, FlowZ = 0.12f, Depth = wy - groundH, Kind = "creek" };
        }

        var westCreek = GetWestCreekDist(x, z);
        if (westCreek.Dist < 7.2f)
        {
            float wy = MathF.Max(GameConstants.WaterLevel, 2.1f - westCreek.T * 2.2f);
            if (groundH < wy)
                return new WaterSurfaceInfo { HasWater = true, WaterY = wy, FlowX = 0.94f, FlowZ = 0.18f, Depth = wy - groundH, Kind = "creek" };
        }

        float northPondD = GameMath.Hypot(x + 215f, z + 315f);
        if (northPondD < 30f && groundH < 2.1f)
            return new WaterSurfaceInfo { HasWater = true, WaterY = 2.1f, FlowX = 0.2f, FlowZ = 0.1f, Depth = 2.1f - groundH, Kind = "lake" };

        float swamp = GetSwampFactor(x, z);
        if (swamp > 0.28f && groundH < 0.22f)
            return new WaterSurfaceInfo { HasWater = true, WaterY = 0.22f, FlowX = 0.03f, FlowZ = 0.02f, Depth = 0.22f - groundH, Kind = "swamp" };

        float siloD = GameMath.Hypot(x - MissileSiloPos[0], z - MissileSiloPos[1]);
        if (siloD > MissileSiloPos[3] + 6f && groundH < GameConstants.WaterLevel)
        {
            float riverDist = MathF.Abs(x - GetRiverCenterX(z));
            float lakeD = GameMath.Hypot(x + 120f, z - 520f);
            bool isRiver = riverDist < 28f && MathF.Abs(z) < GameConstants.WorldHalfSize - 140f;
            bool isLake = lakeD < 82f;
            return new WaterSurfaceInfo
            {
                HasWater = true,
                WaterY = GameConstants.WaterLevel,
                FlowX = isRiver ? MathF.Cos(z * 0.0052f + _riverPhase) * 0.45f : 0.05f,
                FlowZ = isRiver ? 0.85f : 0.04f,
                Frozen = frozen && (isRiver || groundH > -4.0f),
                Depth = GameConstants.WaterLevel - groundH,
                Kind = isRiver ? "river" : isLake ? "lake" : "ocean",
            };
        }

        return new WaterSurfaceInfo { Kind = "ocean" };
    }

    public static string GetBiome(float x, float z)
    {
        if (GameMath.Hypot(x - MissileSiloPos[0], z - MissileSiloPos[1]) < MissileSiloPos[3] + 8f)
            return "snow";
        float h = GetTerrainHeight(x, z);
        if (h < GameConstants.WaterLevel - 0.15f)
            return GetSwampFactor(x, z) > 0.35f ? "swamp" : "ocean";
        if (GetSwampFactor(x, z) > 0.36f && h < 3.2f) return "swamp";
        if (h < 2.2f) return "beach";
        float tempJitter = (Fbm((x + _biomeOffsetX) * 0.0028f, (z + _biomeOffsetZ) * 0.0028f, 2) - 0.5f) * 90f;
        if (z + tempJitter < -425f || h > 29f) return "snow";
        if (z + tempJitter > 300f && x - tempJitter * 0.4f > 140f && GetSwampFactor(x, z) < 0.2f) return "desert";
        if (h > 20.5f || GetTerrainSlope(x, z) > 0.43f) return "mountain";
        if (GetPlainsFactor(x, z) > 0.4f && GetForestDensityAt(x, z) < 0.58f) return "plains";
        return "forest";
    }

    public static bool IsBuildableZone(float x, float z)
    {
        float h = GetTerrainHeight(x, z);
        if (h < GameConstants.WaterLevel + 0.5f) return false;
        if (GetRoadFactor(x, z) > 0.15f) return false;
        if (GetTerrainSlope(x, z) > 0.22f) return false;
        foreach (var poi in GameData.Instance.Pois)
        {
            if (GameMath.Hypot(x - poi.X, z - poi.Z) < poi.Radius + 14f) return false;
        }
        foreach (var mp in GameData.Instance.MicroPois)
        {
            if (GameMath.Hypot(x - mp.X, z - mp.Z) < mp.Radius + 6f) return false;
        }
        return true;
    }

    public static float GetZoneRadiation(float x, float z)
    {
        float maxRad = 0f;
        foreach (var poi in GameData.Instance.Pois)
        {
            if (poi.Radiation <= 0) continue;
            float d = GameMath.Hypot(x - poi.X, z - poi.Z);
            if (d < poi.Radius)
            {
                float intensity = poi.Radiation * (1f - (d / poi.Radius) * 0.45f);
                if (poi.Type == "missile_silo" && GetTerrainHeight(x, z) < 6f) intensity *= 1.35f;
                else if (poi.Type == "oil_rig" && d < 28f) intensity *= 1.3f;
                if (intensity > maxRad) maxRad = intensity;
            }
        }
        return maxRad;
    }

    public static bool IsInSafeZone(float x, float z)
    {
        foreach (var poi in GameData.Instance.Pois)
        {
            if (poi.SafeZone == true && GameMath.Hypot(x - poi.X, z - poi.Z) <= poi.Radius)
                return true;
        }
        return false;
    }

    public static PoiDef? GetNearestPoiName(float x, float z)
    {
        foreach (var poi in GameData.Instance.Pois)
        {
            if (GameMath.Hypot(x - poi.X, z - poi.Z) <= poi.Radius + 12f)
                return poi;
        }
        return null;
    }

    public static int GetAmbientTemp(float x, float z, float timeOfDay)
    {
        string biome = GetBiome(x, z);
        float dayWarmth = MathF.Sin(timeOfDay * MathF.PI) * 10f - 5f;
        float b = biome switch
        {
            "snow" => -11f,
            "desert" => 34f,
            "mountain" or "ocean" => 7f,
            "swamp" => 15f,
            "plains" => 20f,
            "beach" => 21f,
            _ => 18f,
        };
        return (int)MathF.Round(b + dayWarmth);
    }

    public static Vector3 GetSpawnPoint(int seedIndex)
    {
        var candidates = new (float X, float Z)[]
        {
            (-160f, 460f), (40f, 430f), (-340f, 390f),
            (250f, 540f), (-245f, 615f), (-70f, 620f),
        };
        var pt = candidates[Math.Abs(seedIndex) % candidates.Length];
        float y = MathF.Max(GameConstants.WaterLevel + 1.2f, GetTerrainHeight(pt.X, pt.Z)) + 0.25f;
        return new Vector3(pt.X, y, pt.Z);
    }

    public static string GetMapGridCoord(float x, float z)
    {
        int col = Math.Clamp((int)MathF.Floor(((x + GameConstants.WorldHalfSize) / (GameConstants.WorldHalfSize * 2f)) * GameConstants.MapGridCols), 0, GameConstants.MapGridCols - 1);
        int row = Math.Clamp((int)MathF.Floor(((z + GameConstants.WorldHalfSize) / (GameConstants.WorldHalfSize * 2f)) * GameConstants.MapGridCols) + 1, 1, GameConstants.MapGridCols);
        return $"{(char)('A' + col)}{row}";
    }

    public static ((float X, float Z, float W, float L) Center, (float X, float Z, float W, float L) North) GetBridgeSites() =>
        ((_bridgeCenterX, 45f, 9f, 56f), (_bridgeNorthX, -360f, 9f, 56f));
}
