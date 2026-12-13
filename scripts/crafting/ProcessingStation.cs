using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;

namespace IronfallGodot.Crafting;

public class StationRuntimeState
{
    public string StructureId { get; set; } = "";
    public string StationKind { get; set; } = "campfire"; // campfire, furnace, refinery, recycler, research_table
    public bool IsActive { get; set; }
    public ItemStack?[] Slots { get; set; } = new ItemStack?[6];
    public float TickProgress { get; set; }
}

public partial class ProcessingStationManager : Node
{
    public readonly Dictionary<string, StationRuntimeState> Stations = new();
    public event Action<string>? StationUpdated;

    public StationRuntimeState GetOrCreate(string structureId, string kind)
    {
        if (!Stations.TryGetValue(structureId, out var st))
        {
            st = new StationRuntimeState { StructureId = structureId, StationKind = kind };
            Stations[structureId] = st;
        }
        return st;
    }

    public void ToggleStation(string structureId, string kind)
    {
        var st = GetOrCreate(structureId, kind);
        st.IsActive = !st.IsActive;
        st.TickProgress = 0f;
        StationUpdated?.Invoke(structureId);
    }

    public float GetCampfireWarmthNear(Vector3 pos, Dictionary<string, StructureState> structures)
    {
        float best = 0f;
        foreach (var st in Stations.Values)
        {
            if (!st.IsActive || st.StationKind is not ("campfire" or "furnace")) continue;
            if (!structures.TryGetValue(st.StructureId, out var s)) continue;
            float d = pos.DistanceTo(new Vector3(s.X, s.Y, s.Z));
            if (d < 6.5f) best = MathF.Max(best, (1f - d / 6.5f) * 26f);
        }
        return best;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        foreach (var st in Stations.Values)
        {
            if (!st.IsActive) continue;
            st.TickProgress += dt;
            float interval = st.StationKind == "recycler" ? 2.5f : 3.2f;
            if (st.TickProgress < interval) continue;
            st.TickProgress = 0f;

            if (st.StationKind == "recycler")
            {
                bool didRecycle = ProcessRecyclerTick(st);
                if (!didRecycle) st.IsActive = false;
            }
            else
            {
                bool didSmelt = ProcessFuelStationTick(st);
                if (!didSmelt) st.IsActive = false;
            }
            StationUpdated?.Invoke(st.StructureId);
        }
    }

    private static bool ProcessFuelStationTick(StationRuntimeState st)
    {
        // Slot 0 = Fuel (wood), Slot 1..2 = Inputs, Slot 3..5 = Outputs
        var fuel = st.Slots[0];
        if (fuel == null || fuel.ItemId != "wood" || fuel.Qty <= 0) return false;

        fuel.Qty -= 1;
        if (fuel.Qty <= 0) st.Slots[0] = null;

        if (st.StationKind is "furnace" or "campfire")
            AddOutputToStation(st, "charcoal", 1);

        for (int i = 1; i <= 2; i++)
        {
            var inp = st.Slots[i];
            if (inp == null || inp.Qty <= 0) continue;

            if (st.StationKind == "campfire" && GameData.Instance.CampfireCookMap.TryGetValue(inp.ItemId, out var cookOuts))
            {
                inp.Qty -= 1;
                if (inp.Qty <= 0) st.Slots[i] = null;
                foreach (var o in cookOuts) AddOutputToStation(st, o.ItemId, o.Qty);
                break;
            }
            if ((st.StationKind is "furnace" or "refinery") && GameData.Instance.StationSmeltMap.TryGetValue(inp.ItemId, out var smelt))
            {
                if (st.StationKind == "refinery" && inp.ItemId != "crude_oil") continue;
                inp.Qty -= 1;
                if (inp.Qty <= 0) st.Slots[i] = null;
                if (smelt.Out != null)
                    foreach (var o in smelt.Out) AddOutputToStation(st, o.ItemId, o.Qty);
                break;
            }
        }
        return true;
    }

    private static bool ProcessRecyclerTick(StationRuntimeState st)
    {
        for (int i = 0; i < 3; i++)
        {
            var inp = st.Slots[i];
            if (inp == null || inp.Qty <= 0) continue;
            var yields = GameData.Instance.GetRecycleYield(inp.ItemId);
            if (yields == null || yields.Count == 0) continue;

            inp.Qty -= 1;
            if (inp.Qty <= 0) st.Slots[i] = null;
            foreach (var y in yields) AddOutputToStation(st, y.ItemId, y.Qty);
            return true;
        }
        return false;
    }

    private static void AddOutputToStation(StationRuntimeState st, string itemId, int qty)
    {
        int maxStack = GameData.Instance.GetItem(itemId)?.MaxStack ?? 1000;
        for (int i = 3; i < 6; i++)
        {
            if (st.Slots[i] != null && st.Slots[i]!.ItemId == itemId && st.Slots[i]!.Qty < maxStack)
            {
                int add = Math.Min(qty, maxStack - st.Slots[i]!.Qty);
                st.Slots[i]!.Qty += add;
                qty -= add;
                if (qty <= 0) return;
            }
        }
        for (int i = 3; i < 6 && qty > 0; i++)
        {
            if (st.Slots[i] == null)
            {
                int add = Math.Min(qty, maxStack);
                st.Slots[i] = new ItemStack { ItemId = itemId, Qty = add };
                qty -= add;
            }
        }
    }
}
