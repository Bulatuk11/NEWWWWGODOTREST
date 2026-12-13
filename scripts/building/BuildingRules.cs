using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;
using IronfallGodot.World;

namespace IronfallGodot.Building;

public struct EdgeSocket
{
    public float MidX, MidY, MidZ;
    public float OutX, OutZ;
    public float TangentAngle;
    public float TopY;
    public string OwnerId;
}

public static class BuildingRules
{
    public const float TriSide = GameConstants.GridSize;
    public static readonly float TriHeight = TriSide * (MathF.Sqrt(3f) * 0.5f);
    public static readonly float TriInradius = TriHeight / 3f;
    public static readonly float TriCircumradius = (TriHeight * 2f) / 3f;

    public static bool IsFoundation(string t) => t is "foundation" or "triangle_foundation";
    public static bool IsFloorTile(string t) => t is "foundation" or "triangle_foundation" or "ceiling" or "triangle_ceiling" or "balcony";
    public static bool IsWallLike(string t) => t is "wall" or "low_wall" or "high_wall" or "triangle_wall" or "doorway" or "window_wall" or "pillar";
    public static bool IsDeployable(string t) => t is "tool_cupboard" or "sleeping_bag" or "wood_chest" or "workbench_1" or "workbench_2" or "workbench_3" or "campfire" or "furnace" or "refinery" or "research_table";

    public static float GetFloorTopY(StructureState s) =>
        IsFoundation(s.Type) ? s.Y + 0.68f : s.Type is "ceiling" or "triangle_ceiling" or "balcony" ? s.Y + 0.28f : s.Y;

    public static List<EdgeSocket> GetTileEdges(StructureState s)
    {
        var edges = new List<EdgeSocket>();
        float topY = GetFloorTopY(s);
        float c = MathF.Cos(s.RotY);
        float sn = MathF.Sin(s.RotY);

        void AddEdge(float lx, float lz, float ox, float oz, float localTangAng)
        {
            float wx = s.X + lx * c + lz * sn;
            float wz = s.Z - lx * sn + lz * c;
            float wox = ox * c + oz * sn;
            float woz = -ox * sn + oz * c;
            edges.Add(new EdgeSocket
            {
                MidX = wx, MidY = topY, MidZ = wz,
                OutX = wox, OutZ = woz,
                TangentAngle = MathF.Atan2(-woz, wox) + MathF.PI * 0.5f,
                TopY = topY,
                OwnerId = s.Id,
            });
        }

        if (s.Type is "foundation" or "ceiling")
        {
            float h = GameConstants.GridSize * 0.5f;
            AddEdge(0f, h, 0f, 1f, 0f);
            AddEdge(0f, -h, 0f, -1f, MathF.PI);
            AddEdge(h, 0f, 1f, 0f, MathF.PI * 0.5f);
            AddEdge(-h, 0f, -1f, 0f, -MathF.PI * 0.5f);
        }
        else if (s.Type is "triangle_foundation" or "triangle_ceiling")
        {
            AddEdge(0f, TriInradius, 0f, 1f, 0f);
            float angR = MathF.PI / 3f;
            AddEdge(TriInradius * MathF.Sin(angR), -TriInradius * MathF.Cos(angR), MathF.Sin(angR), -MathF.Cos(angR), angR);
            float angL = -MathF.PI / 3f;
            AddEdge(TriInradius * MathF.Sin(angL), -TriInradius * MathF.Cos(angL), MathF.Sin(angL), -MathF.Cos(angL), angL);
        }
        return edges;
    }

    public static bool HasToolCupboardPrivilege(Vector3 pos, string playerId, IEnumerable<StructureState> structures)
    {
        foreach (var s in structures)
        {
            if (s.Type != "tool_cupboard") continue;
            float d = GameMath.Hypot(pos.X - s.X, pos.Z - s.Z);
            if (d <= GameConstants.TcAuthRadius)
            {
                if (s.OwnerId == playerId || s.AuthorizedIds.Contains(playerId))
                    return true;
                return false;
            }
        }
        return true; // No enemy TC in radius
    }

    public static (bool Valid, Vector3 Pos, float RotY, string Reason) ComputeBuildPlacement(
        string type,
        Vector3 rayOrigin,
        Vector3 rayDir,
        float manualRotY,
        string playerId,
        IEnumerable<StructureState> structures)
    {
        // Raycast onto terrain or hit point within 9m
        float dist = 5.5f;
        Vector3 target = rayOrigin + rayDir * dist;
        float terrainY = WorldNoise.GetTerrainHeight(target.X, target.Z);
        if (target.Y < terrainY) target.Y = terrainY;

        // Try snapping to existing structures first
        Vector3 bestPos = new(MathF.Round(target.X / 0.5f) * 0.5f, terrainY, MathF.Round(target.Z / 0.5f) * 0.5f);
        float bestRot = manualRotY;
        bool snapped = false;

        if (IsFoundation(type))
        {
            float bestD = 3.2f;
            foreach (var s in structures)
            {
                if (!IsFoundation(s.Type)) continue;
                foreach (var edge in GetTileEdges(s))
                {
                    float offset = type == "triangle_foundation" ? TriInradius : GameConstants.GridSize * 0.5f;
                    float candX = edge.MidX + edge.OutX * offset;
                    float candZ = edge.MidZ + edge.OutZ * offset;
                    float d = GameMath.Hypot(target.X - candX, target.Z - candZ);
                    if (d < bestD)
                    {
                        bestD = d;
                        bestPos = new Vector3(candX, s.Y, candZ);
                        bestRot = MathF.Atan2(edge.OutX, edge.OutZ);
                        if (type == "triangle_foundation") bestRot += MathF.PI;
                        snapped = true;
                    }
                }
            }
            if (!snapped)
                bestPos = new Vector3(target.X, terrainY - 0.12f, target.Z);
        }
        else if (IsWallLike(type) || type is "ceiling" or "triangle_ceiling" or "roof" or "triangle_roof" or "stairs" or "stairs_frame" or "balcony")
        {
            float bestD = 3.4f;
            foreach (var s in structures)
            {
                if (!IsFloorTile(s.Type)) continue;
                if (IsWallLike(type) || type is "roof" or "triangle_roof")
                {
                    foreach (var edge in GetTileEdges(s))
                    {
                        float d = GameMath.Hypot(target.X - edge.MidX, target.Z - edge.MidZ);
                        if (d < bestD)
                        {
                            bestD = d;
                            bestPos = new Vector3(edge.MidX, edge.TopY, edge.MidZ);
                            bestRot = MathF.Atan2(edge.OutX, edge.OutZ);
                            snapped = true;
                        }
                    }
                }
                else if (type is "ceiling" or "triangle_ceiling")
                {
                    foreach (var edge in GetTileEdges(s))
                    {
                        float offset = type == "triangle_ceiling" ? TriInradius : GameConstants.GridSize * 0.5f;
                        float candX = edge.MidX + edge.OutX * offset;
                        float candZ = edge.MidZ + edge.OutZ * offset;
                        float d = GameMath.Hypot(target.X - candX, target.Z - candZ);
                        if (d < bestD)
                        {
                            bestD = d;
                            bestPos = new Vector3(candX, edge.TopY + GameConstants.WallHeight, candZ);
                            bestRot = MathF.Atan2(edge.OutX, edge.OutZ);
                            snapped = true;
                        }
                    }
                    // Also snap directly above foundation if wall exists nearby
                    float centerD = GameMath.Hypot(target.X - s.X, target.Z - s.Z);
                    if (centerD < bestD)
                    {
                        bestD = centerD;
                        bestPos = new Vector3(s.X, GetFloorTopY(s) + GameConstants.WallHeight, s.Z);
                        bestRot = s.RotY;
                        snapped = true;
                    }
                }
                else
                {
                    float d = GameMath.Hypot(target.X - s.X, target.Z - s.Z);
                    if (d < bestD)
                    {
                        bestD = d;
                        bestPos = new Vector3(s.X, GetFloorTopY(s), s.Z);
                        bestRot = s.RotY + manualRotY;
                        snapped = true;
                    }
                }
            }
            if (!snapped) return (false, target, manualRotY, "Нет опоры для установки");
        }
        else if (type is "door" or "double_door")
        {
            float bestD = 3.0f;
            foreach (var s in structures)
            {
                if (s.Type != "doorway") continue;
                float d = GameMath.Hypot(target.X - s.X, target.Z - s.Z);
                if (d < bestD)
                {
                    bestD = d;
                    bestPos = new Vector3(s.X, s.Y, s.Z);
                    bestRot = s.RotY;
                    snapped = true;
                }
            }
            if (!snapped) return (false, target, manualRotY, "Установите в дверной проём");
        }
        else if (type == "shutter")
        {
            float bestD = 3.0f;
            foreach (var s in structures)
            {
                if (s.Type != "window_wall") continue;
                float d = GameMath.Hypot(target.X - s.X, target.Z - s.Z);
                if (d < bestD)
                {
                    bestD = d;
                    bestPos = new Vector3(s.X, s.Y, s.Z);
                    bestRot = s.RotY;
                    snapped = true;
                }
            }
            if (!snapped) return (false, target, manualRotY, "Установите в оконный проём");
        }
        else if (type == "hatch")
        {
            float bestD = 3.0f;
            foreach (var s in structures)
            {
                if (s.Type != "ceiling") continue;
                float d = GameMath.Hypot(target.X - s.X, target.Z - s.Z);
                if (d < bestD)
                {
                    bestD = d;
                    bestPos = new Vector3(s.X, GetFloorTopY(s), s.Z);
                    bestRot = s.RotY + manualRotY;
                    snapped = true;
                }
            }
            if (!snapped) return (false, target, manualRotY, "Установите на потолок");
        }
        else
        {
            // Deployables sit on terrain or nearest floor top
            float y = terrainY;
            foreach (var s in structures)
            {
                if (!IsFloorTile(s.Type)) continue;
                if (GameMath.Hypot(target.X - s.X, target.Z - s.Z) < 2.2f)
                {
                    y = MathF.Max(y, GetFloorTopY(s));
                }
            }
            bestPos = new Vector3(target.X, y, target.Z);
            bestRot = manualRotY;
        }

        // Overlap duplicate check
        foreach (var s in structures)
        {
            if (s.Type == type && GameMath.Hypot(s.X - bestPos.X, s.Z - bestPos.Z) < 0.45f && MathF.Abs(s.Y - bestPos.Y) < 0.45f)
                return (false, bestPos, bestRot, "Уже занято");
        }

        // Zone checks
        if (!WorldNoise.IsBuildableZone(bestPos.X, bestPos.Z))
            return (false, bestPos, bestRot, "Строительство запрещено в зоне монумента/дороги");

        if (!HasToolCupboardPrivilege(bestPos, playerId, structures))
            return (false, bestPos, bestRot, "Нет авторизации в шкафу (TC)");

        return (true, bestPos, bestRot, "");
    }
}
