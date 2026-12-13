using Godot;
using System;
using System.Threading.Tasks;
using IronfallGodot.Core;
using IronfallGodot.World;

namespace IronfallGodot.UI;

public partial class WorldMapUI : Control
{
    private const int MapTexSize = 512;
    private ImageTexture? _mapTex;
    private bool _generating;
    private float _zoom = 1.0f;
    private Vector2 _pan = Vector2.Zero;
    private bool _dragging;

    private WorldSession? _session;

    public void BindSession(WorldSession session)
    {
        _session = session;
        if (_mapTex == null && !_generating)
            GenerateMapTextureAsync();
    }

    private async void GenerateMapTextureAsync()
    {
        _generating = true;
        byte[] rgba = await Task.Run(() =>
        {
            var buf = new byte[MapTexSize * MapTexSize * 4];
            float half = GameConstants.WorldHalfSize;
            float span = half * 2f;
            for (int py = 0; py < MapTexSize; py++)
            {
                float wz = -half + (py / (float)(MapTexSize - 1)) * span;
                for (int px = 0; px < MapTexSize; px++)
                {
                    float wx = -half + (px / (float)(MapTexSize - 1)) * span;
                    float h = WorldNoise.GetTerrainHeight(wx, wz);
                    string biome = WorldNoise.GetBiome(wx, wz);
                    var road = WorldNoise.GetRoadSurfaceAt(wx, wz);

                    byte r, g, b;
                    if (h < GameConstants.WaterLevel)
                    {
                        float depth = Math.Clamp(-h / 12f, 0f, 1f);
                        r = (byte)(24 - depth * 12);
                        g = (byte)(68 - depth * 32);
                        b = (byte)(106 - depth * 35);
                    }
                    else
                    {
                        (r, g, b) = biome switch
                        {
                            "snow" => ((byte)214, (byte)224, (byte)232),
                            "desert" => ((byte)184, (byte)152, (byte)96),
                            "mountain" => ((byte)108, (byte)112, (byte)118),
                            "beach" => ((byte)196, (byte)176, (byte)128),
                            "swamp" => ((byte)64, (byte)78, (byte)46),
                            "plains" => ((byte)96, (byte)124, (byte)58),
                            _ => ((byte)64, (byte)96, (byte)48),
                        };
                        float shade = Math.Clamp((h - 2f) / 38f, -0.15f, 0.25f);
                        r = (byte)Math.Clamp(r + shade * 45, 0, 255);
                        g = (byte)Math.Clamp(g + shade * 45, 0, 255);
                        b = (byte)Math.Clamp(b + shade * 45, 0, 255);
                        if (road.Factor > 0.35f)
                        {
                            r = road.Surface == "dirt" ? (byte)115 : (byte)72;
                            g = road.Surface == "dirt" ? (byte)98 : (byte)74;
                            b = road.Surface == "dirt" ? (byte)76 : (byte)78;
                        }
                    }

                    int idx = (py * MapTexSize + px) * 4;
                    buf[idx] = r; buf[idx + 1] = g; buf[idx + 2] = b; buf[idx + 3] = 255;
                }
            }
            return buf;
        });

        var img = Image.CreateFromData(MapTexSize, MapTexSize, false, Image.Format.Rgba8, rgba);
        _mapTex = ImageTexture.CreateFromImage(img);
        _generating = false;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (Visible) QueueRedraw();
    }

    public override void _GuiInput(InputEvent ev)
    {
        if (ev is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
            {
                _zoom = Math.Clamp(_zoom * 1.15f, 1.0f, 4.5f);
                QueueRedraw();
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
            {
                _zoom = Math.Clamp(_zoom / 1.15f, 1.0f, 4.5f);
                if (_zoom <= 1.01f) _pan = Vector2.Zero;
                QueueRedraw();
            }
            else if (mb.ButtonIndex == MouseButton.Left)
            {
                _dragging = mb.Pressed;
            }
        }
        else if (ev is InputEventMouseMotion mm && _dragging)
        {
            _pan += mm.Relative;
            QueueRedraw();
        }
    }

    private Vector2 WorldToMap(float wx, float wz, Rect2 rect)
    {
        float u = (wx + GameConstants.WorldHalfSize) / (GameConstants.WorldHalfSize * 2f);
        float v = (wz + GameConstants.WorldHalfSize) / (GameConstants.WorldHalfSize * 2f);
        return rect.Position + new Vector2(u * rect.Size.X, v * rect.Size.Y);
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.04f, 0.06f, 0.08f, 0.94f));

        float side = MathF.Min(Size.X, Size.Y) * 0.88f * _zoom;
        Vector2 origin = (Size - new Vector2(side, side)) * 0.5f + _pan;
        var mapRect = new Rect2(origin, new Vector2(side, side));

        if (_mapTex != null)
            DrawTextureRect(_mapTex, mapRect, false);
        else
            DrawString(ThemeDB.FallbackFont, Size * 0.5f - new Vector2(90, 0), "Рендер карты острова...", HorizontalAlignment.Left, -1, 16, Colors.White);

        // 26x26 A-Z / 1-26 grid
        var gridCol = new Color(1f, 1f, 1f, 0.14f);
        for (int i = 0; i <= GameConstants.MapGridCols; i++)
        {
            float t = i / (float)GameConstants.MapGridCols;
            float gx = mapRect.Position.X + t * mapRect.Size.X;
            float gy = mapRect.Position.Y + t * mapRect.Size.Y;
            DrawLine(new Vector2(gx, mapRect.Position.Y), new Vector2(gx, mapRect.End.Y), gridCol, 1f);
            DrawLine(new Vector2(mapRect.Position.X, gy), new Vector2(mapRect.End.X, gy), gridCol, 1f);
            if (i < GameConstants.MapGridCols)
            {
                float cell = mapRect.Size.X / GameConstants.MapGridCols;
                DrawString(ThemeDB.FallbackFont, new Vector2(gx + cell * 0.35f, mapRect.Position.Y - 6f), ((char)('A' + i)).ToString(), HorizontalAlignment.Left, -1, 11, new Color(0.78f, 0.84f, 0.9f));
                DrawString(ThemeDB.FallbackFont, new Vector2(mapRect.Position.X - 20f, gy + cell * 0.65f), (i + 1).ToString(), HorizontalAlignment.Left, -1, 11, new Color(0.78f, 0.84f, 0.9f));
            }
        }

        // POIs
        foreach (var poi in GameData.Instance.Pois)
        {
            Vector2 p = WorldToMap(poi.X, poi.Z, mapRect);
            Color c = poi.SafeZone == true ? new Color(0.25f, 0.92f, 0.52f)
                : poi.Radiation > 0 ? new Color(0.96f, 0.72f, 0.20f)
                : new Color(0.92f, 0.95f, 0.98f);
            DrawCircle(p, 4.5f, c);
            DrawString(ThemeDB.FallbackFont, p + new Vector2(6f, 4f), poi.Name, HorizontalAlignment.Left, -1, 11, c);
        }

        if (_session == null) return;

        // Sleeping bags
        foreach (var bag in _session.SleepingBags)
        {
            Vector2 bp = WorldToMap(bag.X, bag.Z, mapRect);
            DrawCircle(bp, 5f, new Color(0.2f, 0.82f, 0.45f));
            DrawString(ThemeDB.FallbackFont, bp + new Vector2(6, 3), "Спальник", HorizontalAlignment.Left, -1, 10, new Color(0.4f, 0.95f, 0.6f));
        }

        // Last death
        if (_session.Player.Vitals.LastDeathPos is { } dpos)
        {
            Vector2 dp = WorldToMap(dpos.X, dpos.Z, mapRect);
            DrawLine(dp - new Vector2(6, 6), dp + new Vector2(6, 6), Colors.Red, 2.5f);
            DrawLine(dp + new Vector2(-6, 6), dp + new Vector2(6, -6), Colors.Red, 2.5f);
        }

        // World Events
        if (_session.Events.ActiveAirdropMapPos is { } air)
        {
            Vector2 ap = WorldToMap(air.X, air.Z, mapRect);
            DrawCircle(ap, 6.5f, new Color(0.98f, 0.55f, 0.14f));
            DrawString(ThemeDB.FallbackFont, ap + new Vector2(8, 4), "AIRDROP", HorizontalAlignment.Left, -1, 11, Colors.Orange);
        }
        if (_session.Events.ActiveHeliMapPos is { } heli)
        {
            Vector2 hp = WorldToMap(heli.X, heli.Z, mapRect);
            DrawCircle(hp, 6.5f, Colors.Red);
            DrawString(ThemeDB.FallbackFont, hp + new Vector2(8, 4), "HELI", HorizontalAlignment.Left, -1, 11, Colors.Red);
        }
        if (_session.Events.ActiveLockedCrateMapPos is { } lc)
        {
            Vector2 lp = WorldToMap(lc.X, lc.Z, mapRect);
            DrawCircle(lp, 5.5f, Colors.Yellow);
            DrawString(ThemeDB.FallbackFont, lp + new Vector2(8, 4), "LOCKED CRATE", HorizontalAlignment.Left, -1, 11, Colors.Yellow);
        }

        // Local player marker & heading arrow
        Vector3 pPos = _session.Player.GlobalPosition;
        Vector2 mp = WorldToMap(pPos.X, pPos.Z, mapRect);
        float yaw = -_session.Player.BodyYaw;
        Vector2 fwd = new Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw)) * 12f;
        DrawCircle(mp, 6f, Colors.Cyan);
        DrawLine(mp, mp + fwd, Colors.White, 2.5f);
        DrawString(ThemeDB.FallbackFont, mp + new Vector2(8, -6), $"{GameConfig.Instance.Current.PlayerName} ({WorldNoise.GetMapGridCoord(pPos.X, pPos.Z)})", HorizontalAlignment.Left, -1, 12, Colors.Cyan);
    }
}
