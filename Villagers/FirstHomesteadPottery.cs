using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #817. Persist only Product. The recipe number is valid for this server
    // and this lookup only. Bind again before starting or resuming clay work.
    internal sealed record FirstHomesteadPottery(FirstHomesteadMolds Product, int RecipeId, Trade Work)
    {
        internal readonly record struct Entry(int Id, string Raw, bool Eligible, FirstHomesteadMolds Form, int Voxels);

        internal static FirstHomesteadPottery Bind(ICoreServerAPI api,
            FirstHomesteadMolds saved, bool freeProduction, bool supplied)
        {
            if (api?.World?.Side!=EnumAppSide.Server || saved==null || freeProduction || supplied ||
                saved.Ingredient() is not { } material ||
                api.World.GetItem(new AssetLocation(material)) is not { } item ||
                item.Code?.ToString()!=material) return null;
            // A partly shaped piece has already spent some of the clay. Check the
            // recipe against its ingredient here. The supply order still requests
            // the whole cost and the potter verifies the actual stack at pickup.
            var clay=new ItemStack(item);
            Entry Read(ClayFormingRecipe recipe)
            {
                var path=recipe.Output?.ResolvedItemstack?.Collectible?.Code?.ToString();
                bool eligible=recipe.Enabled && path==saved.Raw &&
                    recipe.Ingredient?.SatisfiesAsIngredient(clay,true)==true;
                // Keep competing outputs even if they fail the volume or kiln check.
                return new(recipe.RecipeId,path,eligible,
                    eligible ? FirstHomesteadMolds.Resolve(api.World,recipe,clay) : null,
                    eligible && recipe.Voxels!=null ? recipe.Voxels.Cast<bool>().Count(v=>v) : 0);
            }
            var recipes=api.GetClayformingRecipes();
            if (recipes==null || recipes.Any(r=>r==null)) return null;
            return Select(saved,recipes.Select(Read),Trade.All["potter"],freeProduction,supplied);
        }

        internal static FirstHomesteadPottery Select(FirstHomesteadMolds saved, IEnumerable<Entry> recipes,
            Trade normal, bool freeProduction, bool supplied)
        {
            if (saved==null || saved.Clay<=0 || string.IsNullOrEmpty(saved.Raw) ||
                saved.Fired?.StartsWith("game:",StringComparison.Ordinal)!=true || recipes==null ||
                freeProduction || supplied || normal?.FreeInputs!=false ||
                !ReferenceEquals(normal,Trade.All["potter"])) return null;
            var all=recipes.ToArray();
            var candidates=all.Where(r=>r.Eligible && r.Raw==saved.Raw).ToArray();
            if (candidates.Length!=1) return null;
            var chosen=candidates[0];
            if (chosen.Id<0 || chosen.Form!=saved || all.Count(r=>r.Id==chosen.Id)!=1 ||
                saved.Ingredient() is not { } material ||
                FirstHomesteadMolds.Match(material,saved.Raw,saved.Fired,1,1,chosen.Voxels)!=saved)
                return null;
            var goods=normal.Goods;
            if (normal.Place!="kiln" || normal.Kind!="pit" || !normal.Stores || normal.Free<1 ||
                !normal.Stations.Any(s=>s.Place=="bench" && s.Kind=="floor") ||
                goods is not [{Code:"clay-blue",Count:1},{Code:"drygrass",Count:10},
                    {Code:"stick",Count:8},{Code:"firewood",Count:4},{Code:"firestarter",Count:1,Uses:1}] ||
                goods.Any(g=>g.Place!="supply" || g.Fits!=null || g.Or!=null || g.Holds!=null)) return null;
            var supply=(Good[])goods.Clone();
            supply[0]=goods[0] with {Code=material[5..],Count=saved.Clay,
                Name=material=="game:clay-red" ? "red clay" : goods[0].Name};
            var order=normal with {Goods=supply,Makes=new[]{saved.Fired[5..]}};
            return new(saved,chosen.Id,order);
        }
    }
}
