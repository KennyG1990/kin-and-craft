using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VillageSample
{
    // #425. Reads out of the recipes that the game has loaded what people need for a product. Nobody writes that down a second time.
    internal static class Recipes
    {
        // Every way to this product in the crafting grid that people can follow. Why says what is wrong when there is none.
        internal static Craft[] Of(IWorldAccessor world,string product,out string why)
        {
            string full=Codes.Full(product); why=null;
            if (Find(world,product)==null) { why=$"there is no {product} in the game"; return Array.Empty<Craft>(); }
            var all=world.GridRecipes.Where(r=>r.Enabled && r.Output?.ResolvedItemStack is { } o && o.Collectible.Code.ToString()==full).ToArray();
            if (all.Length==0) { why=$"no recipe of the crafting grid makes {product}"; return Array.Empty<Craft>(); }
            var ways=new List<Craft>(); var looks=new List<Dictionary<string,double>>();
            foreach (var recipe in all)
                if (Read(world,recipe,product,out string no) is { } way) { ways.Add(way); looks.Add(Numbers(recipe.Output.ResolvedItemStack)); } else why??=no;
            Recipes.looks[full]=(looks,new());
            if (ways.Count>0) why=null;
            return ways.ToArray();
        }

        // #607. How a new one looks: the numbers that its recipes write on it, and what else is on it when somebody has made one here. Some mods keep a number on a thing that is used up bit by bit,
        // such as the rest of a coil.
        static readonly Dictionary<string,(List<Dictionary<string,double>> New,HashSet<string> Marks)> looks=new();
        static Dictionary<string,double> Numbers(ItemStack stack) => stack.Attributes==null ? new() : stack.Attributes.Where(a=>a.Key!="durability" && !GlobalConstants.IgnoredStackAttributes.Contains(a.Key))
            .Select(a=>(a.Key,Value:a.Value?.GetValue())).Where(a=>a.Value is int or long or float or double).ToDictionary(a=>a.Key,a=>Convert.ToDouble(a.Value));
        internal static void Made(ItemStack stack)
        {
            if (looks.TryGetValue(stack.Collectible.Code.ToString(),out var look)) look.Marks.UnionWith(Numbers(stack).Keys);
        }
        internal static bool Rest(ItemStack stack) => stack!=null && looks.TryGetValue(stack.Collectible.Code.ToString(),out var look) && Craft.Rest(Numbers(stack),look.New,look.Marks);
        internal static void Forget() => looks.Clear();

        static Craft Read(IWorldAccessor world,GridRecipe recipe,string product,out string why)
        {
            var parts=new List<(string Key,string[] Any,int Count)>(); var tools=new List<string>(); int wear=1; why=null;
            if (recipe.RequiresTrait!=null) { why=$"only somebody with the trait {recipe.RequiresTrait} can make {product}"; return null; }
            foreach (var part in recipe.ResolvedIngredients ?? Array.Empty<CraftingRecipeIngredient>())
            {
                if (part==null) continue;
                if (part.ReturnedStack!=null) { why=$"the recipe of {product} gives back what {part} was in"; return null; }
                var fits=world.Collectibles.Where(c=>c?.Code!=null && !c.IsMissing && part.SatisfiesAsIngredient(new ItemStack(c,part.Quantity))).ToArray();
                if (fits.Length==0) { why=$"nothing in the game fits {part} in the recipe of {product}"; return null; }
                if (part.IsTool || !part.Consume)
                {
                    if (fits.Select(f=>f.Tool).FirstOrDefault(t=>t!=null) is not { } tool) { why=$"{part} in the recipe of {product} is no tool that people know"; return null; }
                    tools.Add(tool.ToString().ToLowerInvariant());
                    wear=Math.Max(wear,-part.ConsumeProperties.DurabilityChange);
                    continue;
                }
                // With something in it, or worn, or with a number of its own. People only look at what kind a thing is.
                if (part.Attributes!=null || part.RecipeAttributes!=null) { why=$"the recipe of {product} asks for more of {part} than its kind"; return null; }
                var any=fits.Select(f=>Codes.Short(f.Code.ToString())).Distinct().OrderBy(c=>c,StringComparer.Ordinal).ToArray();
                string key=string.Join('|',any); int n=parts.FindIndex(p=>p.Key==key);
                // The game wants a stack of its own for each of them, and people carry one.
                if (n>=0 && recipe.Shapeless && part.MatchingType!=EnumRecipeMatchType.Exact) { why=$"the recipe of {product} has no pattern and asks for {part} twice"; return null; }
                if (n<0) parts.Add((key,any,part.Quantity)); else parts[n]=parts[n] with {Count=parts[n].Count+part.Quantity};
            }
            if (parts.Count==0) { why=$"the recipe of {product} uses nothing up"; return null; }
            if (tools.Count!=tools.Distinct().Count()) { why=$"the recipe of {product} takes the same tool twice"; return null; }
            return new(product,recipe.Output.ResolvedItemStack.StackSize,tools.ToArray(),wear,parts.Select(p=>new Craft.Part(p.Count,p.Any)).ToArray());
        }

        internal static CollectibleObject Find(IWorldAccessor world,string code)
        {
            var name=new AssetLocation(Codes.Full(code));
            return world.GetBlock(name) is { Id: >0 } block ? block : world.GetItem(name);
        }
    }
}
