using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;

namespace IronfallGodot.Inventory;

public partial class InventorySystem : Node
{
    public const int MainSlotsCount = 24;
    public const int HotbarSlotsCount = 6;
    public static readonly string[] EquipKeys = { "head", "face", "chest", "arms", "gloves", "legs", "feet", "extra" };

    public readonly ItemStack?[] Main = new ItemStack?[MainSlotsCount];
    public readonly ItemStack?[] Hotbar = new ItemStack?[HotbarSlotsCount];
    public readonly Dictionary<string, ItemStack?> Equipment = new();
    public int SelectedHotbarIndex { get; private set; } = 0;

    public override void _EnterTree()
    {
        foreach (var k in EquipKeys) Equipment[k] = null;
    }

    public void GiveStarterKit()
    {
        ClearAll();
        Hotbar[0] = new ItemStack { ItemId = "rock", Qty = 1, Durability = 100f };
        Hotbar[1] = new ItemStack { ItemId = "torch", Qty = 1, Durability = 100f };
        Main[0] = new ItemStack { ItemId = "bandage", Qty = 2 };
        EventBus.Instance.EmitInventoryChanged();
        EventBus.Instance.EmitHotbarSlotSelected(SelectedHotbarIndex);
    }

    public void ClearAll()
    {
        Array.Fill(Main, null);
        Array.Fill(Hotbar, null);
        foreach (var k in EquipKeys) Equipment[k] = null;
    }

    public void SelectHotbar(int idx)
    {
        SelectedHotbarIndex = Math.Clamp(idx, 0, HotbarSlotsCount - 1);
        EventBus.Instance.EmitHotbarSlotSelected(SelectedHotbarIndex);
    }

    public ItemStack? GetActiveHotbarStack() => Hotbar[SelectedHotbarIndex];

    public ItemDef? GetActiveItemDef()
    {
        var st = GetActiveHotbarStack();
        return st != null ? GameData.Instance.GetItem(st.ItemId) : null;
    }

    public int CountItem(string itemId)
    {
        int total = 0;
        foreach (var s in Hotbar) if (s?.ItemId == itemId) total += s.Qty;
        foreach (var s in Main) if (s?.ItemId == itemId) total += s.Qty;
        return total;
    }

    public bool AddItem(string itemId, int qty, int? ammo = null, float? durability = null, List<string>? attachments = null)
    {
        if (qty <= 0) return true;
        var def = GameData.Instance.GetItem(itemId);
        if (def == null) return false;

        int remaining = qty;
        int maxStack = Math.Max(1, def.MaxStack);

        void TryStackInto(ItemStack?[] arr)
        {
            if (maxStack <= 1) return;
            for (int i = 0; i < arr.Length && remaining > 0; i++)
            {
                var s = arr[i];
                if (s != null && s.ItemId == itemId && s.Qty < maxStack)
                {
                    int add = Math.Min(remaining, maxStack - s.Qty);
                    s.Qty += add;
                    remaining -= add;
                }
            }
        }

        void TryEmptyInto(ItemStack?[] arr)
        {
            for (int i = 0; i < arr.Length && remaining > 0; i++)
            {
                if (arr[i] != null) continue;
                int add = Math.Min(remaining, maxStack);
                arr[i] = new ItemStack
                {
                    ItemId = itemId,
                    Qty = add,
                    Ammo = ammo ?? (def.MagSize != null ? 0 : null),
                    Durability = durability ?? ((def.IsRanged == true || def.IsMelee == true || def.EquipSlot != null) ? 100f : null),
                    Attachments = attachments != null ? new List<string>(attachments) : null,
                };
                remaining -= add;
            }
        }

        TryStackInto(Hotbar);
        TryStackInto(Main);
        TryEmptyInto(Hotbar);
        TryEmptyInto(Main);

        EventBus.Instance.EmitInventoryChanged();
        return remaining == 0;
    }

    public bool AddItemStack(ItemStack stack) =>
        AddItem(stack.ItemId, stack.Qty, stack.Ammo, stack.Durability, stack.Attachments);

    public bool ConsumeItem(string itemId, int qty)
    {
        if (CountItem(itemId) < qty) return false;
        int rem = qty;

        void TakeFrom(ItemStack?[] arr)
        {
            for (int i = 0; i < arr.Length && rem > 0; i++)
            {
                var s = arr[i];
                if (s == null || s.ItemId != itemId) continue;
                int take = Math.Min(rem, s.Qty);
                s.Qty -= take;
                rem -= take;
                if (s.Qty <= 0) arr[i] = null;
            }
        }

        TakeFrom(Main);
        TakeFrom(Hotbar);
        EventBus.Instance.EmitInventoryChanged();
        return true;
    }

    public void MoveOrSwap(string srcZone, int srcIdx, string dstZone, int dstIdx)
    {
        var src = GetSlot(srcZone, srcIdx);
        var dst = GetSlot(dstZone, dstIdx);
        if (src == null) return;

        // Validate equipment target
        if (dstZone == "equip")
        {
            var def = GameData.Instance.GetItem(src.ItemId);
            string targetKey = EquipKeys[Math.Clamp(dstIdx, 0, EquipKeys.Length - 1)];
            if (def?.EquipSlot != targetKey) return;
        }
        if (srcZone == "equip" && dst != null)
        {
            var dstDef = GameData.Instance.GetItem(dst.ItemId);
            string srcKey = EquipKeys[Math.Clamp(srcIdx, 0, EquipKeys.Length - 1)];
            if (dstDef?.EquipSlot != srcKey) return;
        }

        // Stack merge if compatible
        if (dst != null && dst.ItemId == src.ItemId)
        {
            var def = GameData.Instance.GetItem(src.ItemId);
            int maxStack = def?.MaxStack ?? 1;
            if (maxStack > 1 && dst.Qty < maxStack)
            {
                int move = Math.Min(src.Qty, maxStack - dst.Qty);
                dst.Qty += move;
                src.Qty -= move;
                if (src.Qty <= 0) SetSlot(srcZone, srcIdx, null);
                EventBus.Instance.EmitInventoryChanged();
                return;
            }
        }

        // Attach weapon mod by dropping attachment onto weapon!
        if (dst != null)
        {
            var slot = GameData.Instance.GetCompatibleAttachmentSlot(dst.ItemId, src.ItemId);
            if (slot != null)
            {
                dst.Attachments ??= new List<string>();
                if (!dst.Attachments.Contains(src.ItemId))
                {
                    dst.Attachments.Add(src.ItemId);
                    src.Qty -= 1;
                    if (src.Qty <= 0) SetSlot(srcZone, srcIdx, null);
                    EventBus.Instance.EmitInventoryChanged();
                    return;
                }
            }
        }

        SetSlot(dstZone, dstIdx, src);
        SetSlot(srcZone, srcIdx, dst);
        EventBus.Instance.EmitInventoryChanged();
        if (srcZone == "hotbar" || dstZone == "hotbar")
            EventBus.Instance.EmitHotbarSlotSelected(SelectedHotbarIndex);
    }

    public void SplitStack(string zone, int idx)
    {
        var st = GetSlot(zone, idx);
        if (st == null || st.Qty <= 1) return;
        int half = st.Qty / 2;
        st.Qty -= half;
        if (!AddItem(st.ItemId, half))
            st.Qty += half;
        EventBus.Instance.EmitInventoryChanged();
    }

    public ItemStack? GetSlot(string zone, int idx)
    {
        if (zone == "main" && idx >= 0 && idx < MainSlotsCount) return Main[idx];
        if (zone == "hotbar" && idx >= 0 && idx < HotbarSlotsCount) return Hotbar[idx];
        if (zone == "equip" && idx >= 0 && idx < EquipKeys.Length) return Equipment[EquipKeys[idx]];
        return null;
    }

    public void SetSlot(string zone, int idx, ItemStack? stack)
    {
        if (zone == "main" && idx >= 0 && idx < MainSlotsCount) Main[idx] = stack;
        else if (zone == "hotbar" && idx >= 0 && idx < HotbarSlotsCount) Hotbar[idx] = stack;
        else if (zone == "equip" && idx >= 0 && idx < EquipKeys.Length) Equipment[EquipKeys[idx]] = stack;
    }

    public (float Armor, float RadProtect, float ColdProtect) GetEquipmentTotals()
    {
        float armor = 0f, rad = 0f, cold = 0f;
        foreach (var s in Equipment.Values)
        {
            if (s == null) continue;
            var d = GameData.Instance.GetItem(s.ItemId);
            if (d == null) continue;
            armor += d.ArmorBonus ?? 0f;
            rad += d.RadProtect ?? 0f;
            cold += d.ColdProtect ?? 0f;
        }
        return (Math.Min(85f, armor), Math.Clamp(rad, 0f, 0.95f), Math.Clamp(cold, 0f, 0.95f));
    }

    public List<ItemStack> DumpAllItems()
    {
        var all = new List<ItemStack>();
        for (int i = 0; i < HotbarSlotsCount; i++) { if (Hotbar[i] != null) all.Add(Hotbar[i]!); Hotbar[i] = null; }
        for (int i = 0; i < MainSlotsCount; i++) { if (Main[i] != null) all.Add(Main[i]!); Main[i] = null; }
        foreach (var k in EquipKeys) { if (Equipment[k] != null) all.Add(Equipment[k]!); Equipment[k] = null; }
        EventBus.Instance.EmitInventoryChanged();
        EventBus.Instance.EmitHotbarSlotSelected(SelectedHotbarIndex);
        return all;
    }
}
