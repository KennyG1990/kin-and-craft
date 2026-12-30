using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #800. Keep the two full block codes. A tool mold's type follows its
    // firing state. Recipe numbers are local to the running server.
    internal sealed record FirstHomesteadMolds(string Raw,string Fired,int Clay)
    {
        // #854. A pit fires red clay to earthy orange. Beehive kiln
        // colors, including "red", are different recipes. Do not infer a
        // fired name by changing the last word of a saved block code.
        static readonly (string Raw,string Fired,string Material,int Volume)[] Pieces =
            (from type in new[]{
                (Body:"crucible",Tail:"",Volume:113),
                (Body:"ingotmold",Tail:"",Volume:93),
                (Body:"toolmold",Tail:"-hammer",Volume:348),
                (Body:"toolmold",Tail:"-pickaxe",Volume:362),
                (Body:"toolmold",Tail:"-anvil",Volume:750)}
             from clay in new[]{(Input:"blue",Baked:"blue"),(Input:"red",Baked:"earthyorange")}
             select ($"game:{type.Body}-{clay.Input}-raw{type.Tail}",
                 $"game:{type.Body}-{clay.Baked}-fired{type.Tail}","game:clay-"+clay.Input,type.Volume)).ToArray();

        // Use only the saved block pair as identity. Do not persist a second
        // copy of the material or any transient server recipe number.
        internal string Ingredient() => Pieces.FirstOrDefault(p=>p.Raw==Raw && p.Fired==Fired &&
            Pottery.Clay(p.Volume)==Clay).Material;

        internal static FirstHomesteadMolds Match(string material,string raw,string fired,
            int shaped,int baked,int voxels)
        {
            if (shaped!=1 || baked!=1 || !Pieces.Any(p=>p.Raw==raw && p.Fired==fired &&
                p.Material==material && p.Volume==voxels)) return null;
            return new(raw,fired,Pottery.Clay(voxels));
        }

        // Revalidate the actual input, kiln product and clay budget before a
        // worker accepts a recipe. Never infer a mold from a numeric recipe id.
        internal static FirstHomesteadMolds Resolve(IWorldAccessor world,ClayFormingRecipe recipe,ItemStack clay)
        {
            if (world==null || clay?.Collectible?.Code?.ToString() is not ("game:clay-blue" or "game:clay-red") ||
                recipe?.Enabled!=true || recipe.Voxels==null ||
                recipe.Ingredient?.SatisfiesAsIngredient(clay,true)!=true ||
                recipe.Output?.ResolvedItemstack is not { Block: not null } raw ||
                raw.Block.GetBehavior<CollectibleBehaviorGroundStorable>()?.StorageProps?.MaxFireable is not >=1)
                return null;
            var fire=raw.Block.GetCombustibleProperties(world,raw,null);
            if (fire?.SmeltingType!=EnumSmeltType.Fire || fire.SmeltedRatio!=1 ||
                fire.SmeltedStack?.ResolvedItemstack is not { Block: not null } baked) return null;
            return Match(clay.Collectible.Code.ToString(),raw.Block.Code.ToString(),baked.Block.Code.ToString(),
                raw.StackSize,baked.StackSize,recipe.Voxels.Cast<bool>().Count(v=>v));
        }
    }
}
