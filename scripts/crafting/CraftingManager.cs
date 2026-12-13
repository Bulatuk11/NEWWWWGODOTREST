using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;
using IronfallGodot.Inventory;
using IronfallGodot.Player;

namespace IronfallGodot.Crafting;

public class CraftQueueJob
{
    public string RecipeId { get; set; } = "";
    public string OutputItemId { get; set; } = "";
    public int OutputQty { get; set; } = 1;
    public float TotalTime { get; set; } = 1f;
    public float TimeLeft { get; set; } = 1f;
    public List<RecipeIngredient> RefundIngredients { get; set; } = new();
}

public partial class CraftingManager : Node
{
    public readonly HashSet<string> UnlockedRecipes = new();
    public readonly List<CraftQueueJob> Queue = new();
    public int NearbyWorkbenchTier { get; private set; }

    private InventorySystem _inv = null!;
    private PlayerVitals _vitals = null!;

    public event Action? QueueUpdated;

    public override void _Ready()
    {
        _inv = GetParent().GetNode<InventorySystem>("InventorySystem");
        _vitals = GetParent().GetNode<PlayerVitals>("PlayerVitals");
        ResetDefaultUnlocks();
    }

    public void ResetDefaultUnlocks()
    {
        UnlockedRecipes.Clear();
        foreach (var r in GameData.Instance.Recipes)
        {
            if (r.DefaultUnlocked) UnlockedRecipes.Add(r.Id);
        }
    }

    public void SetNearbyWorkbenchTier(int tier)
    {
        if (tier != NearbyWorkbenchTier)
        {
            NearbyWorkbenchTier = tier;
            EventBus.Instance.EmitWorkbenchProximityChanged(tier);
        }
    }

    public bool IsRecipeUnlocked(string recipeId) => UnlockedRecipes.Contains(recipeId);

    public bool CanCraft(RecipeDef recipe)
    {
        if (!IsRecipeUnlocked(recipe.Id)) return false;
        if (recipe.WorkbenchLevel > NearbyWorkbenchTier) return false;
        foreach (var ing in recipe.Ingredients)
        {
            if (_inv.CountItem(ing.ItemId) < ing.Qty) return false;
        }
        return true;
    }

    public bool EnqueueCraft(string recipeId, float craftScale = 1f)
    {
        if (!GameData.Instance.RecipesById.TryGetValue(recipeId, out var recipe)) return false;
        if (!CanCraft(recipe)) return false;

        foreach (var ing in recipe.Ingredients)
            _inv.ConsumeItem(ing.ItemId, ing.Qty);

        float dur = MathF.Max(0.4f, recipe.CraftTime / MathF.Max(0.25f, craftScale));
        Queue.Add(new CraftQueueJob
        {
            RecipeId = recipe.Id,
            OutputItemId = recipe.OutputItemId,
            OutputQty = recipe.OutputQty,
            TotalTime = dur,
            TimeLeft = dur,
            RefundIngredients = new List<RecipeIngredient>(recipe.Ingredients),
        });
        QueueUpdated?.Invoke();
        return true;
    }

    public void CancelJob(int idx)
    {
        if (idx < 0 || idx >= Queue.Count) return;
        var job = Queue[idx];
        foreach (var ing in job.RefundIngredients)
            _inv.AddItem(ing.ItemId, ing.Qty);
        Queue.RemoveAt(idx);
        QueueUpdated?.Invoke();
    }

    public bool IsTechNodeResearchable(TechTreeNodeDef node)
    {
        if (IsRecipeUnlocked(node.RecipeId)) return false;
        if (NearbyWorkbenchTier < node.WorkbenchTier) return false;
        if (node.ParentIds.Count == 0) return true;
        if (!GameData.Instance.TechTrees.TryGetValue(node.WorkbenchTier, out var tree)) return false;
        foreach (var pid in node.ParentIds)
        {
            var parent = tree.Find(n => n.Id == pid);
            if (parent != null && IsRecipeUnlocked(parent.RecipeId)) return true;
        }
        return false;
    }

    public bool UnlockTechNode(TechTreeNodeDef node)
    {
        if (!IsTechNodeResearchable(node)) return false;
        if (_inv.CountItem("scrap") < node.ScrapCost) return false;
        if (!_inv.ConsumeItem("scrap", node.ScrapCost)) return false;
        UnlockedRecipes.Add(node.RecipeId);
        _vitals.GrantXp(25);
        EventBus.Instance.EmitNotification("Изучено!", GameData.Instance.GetItem(GameData.Instance.RecipesById[node.RecipeId].OutputItemId)?.Name ?? node.RecipeId, "success");
        QueueUpdated?.Invoke();
        return true;
    }

    public bool ResearchBlueprintFromItem(ItemStack itemToLearn)
    {
        var recipe = GameData.Instance.Recipes.Find(r => r.OutputItemId == itemToLearn.ItemId);
        if (recipe == null || IsRecipeUnlocked(recipe.Id)) return false;
        int cost = recipe.BlueprintCost ?? 75;
        if (_inv.CountItem("scrap") < cost) return false;
        if (!_inv.ConsumeItem("scrap", cost)) return false;
        UnlockedRecipes.Add(recipe.Id);
        itemToLearn.Qty -= 1;
        EventBus.Instance.EmitInventoryChanged();
        _vitals.GrantXp(40);
        EventBus.Instance.EmitNotification("Чертёж изучен", GameData.Instance.GetItem(recipe.OutputItemId)?.Name ?? recipe.OutputItemId, "success");
        return true;
    }

    public override void _Process(double delta)
    {
        if (Queue.Count == 0) return;
        var head = Queue[0];
        head.TimeLeft -= (float)delta;
        if (head.TimeLeft <= 0f)
        {
            _inv.AddItem(head.OutputItemId, head.OutputQty);
            _vitals.ItemsCrafted += head.OutputQty;
            _vitals.GrantXp(8);
            Queue.RemoveAt(0);
            EventBus.Instance.EmitNotification("Скрафчено", $"{GameData.Instance.GetItem(head.OutputItemId)?.Name ?? head.OutputItemId} x{head.OutputQty}", "info");
        }
        QueueUpdated?.Invoke();
    }
}
