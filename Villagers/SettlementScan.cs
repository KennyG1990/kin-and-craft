using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    /// <summary>Discovers usable village stations, storage, beds, and sheltered ground inside loaded chunks.</summary>
    internal static class SettlementScan
    {
        /// <summary>Every loaded block entity within the village, once.</summary>
        internal static IEnumerable<(BlockPos At, BlockEntity Entity)> Stations(ICoreServerAPI api, Site centre)
        {
            var seenPos = new HashSet<BlockPos>();
            foreach (var entry in api.WorldManager.AllLoadedChunks.Values.ToArray())
            {
                if (entry?.BlockEntities == null || entry.BlockEntities.Count == 0) continue;
                foreach (var kv in entry.BlockEntities)
                {
                    var pos = kv.Key;
                    if (pos == null || !SettlementLogic.InBounds(centre, pos.dimension, pos.X, pos.Y, pos.Z) ||
                        !seenPos.Add(pos.Copy())) continue;
                    yield return (pos, kv.Value);
                }
            }
        }

        internal static SettlementSnapshot Scan(ICoreServerAPI api, Register village, IPlayer owner)
        {
            if (api?.World == null || village?.Centre == null) return null;
            var world = api.World;
            var access = world.BlockAccessor;
            var centre = village.Centre;
            var features = new List<VillageFeature>();
            foreach (var (pos, entity) in Stations(api, centre))
            {
                var block = access.GetBlock(pos);
                var kind = ResolveEntityFeature(entity, block);
                if (kind == null) continue;

                bool usable = IsUsable(world, pos, owner, kind.Value, entity);
                features.Add(new VillageFeature(kind.Value, pos.dimension, pos.X, pos.Y, pos.Z,
                    block?.Code?.ToString() ?? "", usable));
            }

            AddShelterCells(world, access, centre, owner, features);
            return new SettlementSnapshot(centre.Dimension, centre.X, centre.Y, centre.Z,
                Environment.TickCount64, features.ToArray());
        }

        static VillageFeatureKind? ResolveEntityFeature(BlockEntity be, Block block)
        {
            var code = block?.Code?.ToString() ?? "";
            if (code.Contains("-feet-", StringComparison.Ordinal)) return null;
            var byCode = SettlementLogic.ClassifyBlockCode(code);
            if (byCode != null) return byCode;
            return be switch
            {
                BlockEntityBed => VillageFeatureKind.Bed,
                BlockEntityQuern => VillageFeatureKind.Quern,
                BlockEntityForge => VillageFeatureKind.Forge,
                BlockEntityAnvil => VillageFeatureKind.Anvil,
                BlockEntityOven => VillageFeatureKind.Oven,
                BlockEntityFirepit => VillageFeatureKind.Firepit,
                BlockEntityBloomery => VillageFeatureKind.Bloomery,
                BlockEntityPitKiln => VillageFeatureKind.Kiln,
                _ => null
            };
        }

        static bool IsUsable(IWorldAccessor world, BlockPos pos, IPlayer owner, VillageFeatureKind kind, BlockEntity be)
        {
            if (owner != null && world.Claims.TestAccess(owner, pos, EnumBlockAccessFlags.Use) != EnumWorldAccessResponse.Granted)
                return false;
            return kind switch
            {
                VillageFeatureKind.Bed => be is BlockEntityBed bed && bed.MountedBy == null,
                VillageFeatureKind.Chest => owner == null || Resident.Storehouse(world, pos, owner) != null,
                VillageFeatureKind.Basket => owner == null || Resident.Basket(world, pos, owner) != null,
                VillageFeatureKind.Quern => owner == null || Resident.Quern(world, pos, owner) != null,
                VillageFeatureKind.Oven => owner == null || Resident.ValidOven(world, pos, owner),
                VillageFeatureKind.Firepit => owner == null || Resident.ValidFirepit(world, pos, owner),
                VillageFeatureKind.Bloomery => owner == null || Resident.ValidBloomery(world, pos, owner),
                _ => true
            };
        }

        // #342. Below the surface of the land, and rock or earth above it that nobody put there. That is no shelter to walk to.
        static bool Cave(IBlockAccessor access, BlockPos p)
        {
            if (p.Y >= access.GetTerrainMapheightAt(p)) return false;
            for (int up = 2; up <= 24; up++)
                if (access.GetBlock(p.UpCopy(up)) is { Id: > 0 } block && !block.RainPermeable)
                    return block.Code.Domain == "game" && block.FirstCodePart() is "rock" or "crackedrock" or "ore" or "soil" or "forestfloor" or "regolith" or "gravel" or "sand" or "muddygravel" or "rawclay" or "peat" or "stalagsection" or "stalactite" or "saltpeterdeposit" or "looseores";
            return false;
        }

        internal static bool HasRoofCover(IBlockAccessor access, int x, int y, int z, int dim)
        {
            int rainY = access.GetRainMapHeightAt(x, z);
            if (rainY >= y + 2 && access.GetChunkAtBlockPos(x, rainY, z) != null)
            {
                var top = access.GetBlock(new BlockPos(x, rainY, z, dim));
                if (top.Id != 0 && !top.RainPermeable) return true;
            }
            for (int dy = 2; dy <= 14; dy++)
            {
                var pos = new BlockPos(x, y + dy, z, dim);
                if (access.GetChunkAtBlockPos(pos) == null) break;
                var block = access.GetBlock(pos);
                if (block.Id != 0 && !block.RainPermeable) return true;
            }
            return false;
        }

        static bool IsWallBlock(IBlockAccessor access, int x, int y, int z, int dim)
        {
            var p = new BlockPos(x, y + 1, z, dim);
            if (access.GetChunkAtBlockPos(p) == null) return false;
            var b = access.GetBlock(p);
            if (b.Id == 0 || (b.GetCollisionBoxes(access, p)?.Length ?? 0) == 0) return false;
            var path = b.Code?.Path ?? "";
            return !path.Contains("fence", StringComparison.Ordinal) &&
                !path.StartsWith("log-grown-", StringComparison.Ordinal) &&
                !path.StartsWith("table", StringComparison.Ordinal) &&
                !path.StartsWith("bed-", StringComparison.Ordinal) &&
                !path.StartsWith("quern", StringComparison.Ordinal);
        }

        static bool IsDoorBoundary(IBlockAccessor access, int x, int y, int z, int dim, int dx, int dz)
        {
            var basePos = new BlockPos(x, y, z, dim);
            if (access.GetChunkAtBlockPos(basePos) != null &&
                access.GetBlockEntity(basePos)?.GetBehavior<BEBehaviorDoor>() != null)
                return true;
            var lintel = new BlockPos(x, y + 2, z, dim);
            if (access.GetChunkAtBlockPos(lintel) == null) return false;
            var lb = access.GetBlock(lintel);
            if (lb.Id == 0 || (lb.GetCollisionBoxes(access, lintel)?.Length ?? 0) == 0) return false;
            return dx != 0
                ? IsWallBlock(access, x, y, z - 1, dim) && IsWallBlock(access, x, y, z + 1, dim)
                : IsWallBlock(access, x - 1, y, z, dim) && IsWallBlock(access, x + 1, y, z, dim);
        }

        /// <summary>Verifies a roof-continuous 4-walled interior shelter cell, excluding open sheds, eaves, and doorway jambs.</summary>
        internal static bool IsEnclosedShelter(IBlockAccessor access, int x, int y, int z, int dim)
        {
            if (access == null || !HasRoofCover(access, x, y, z, dim)) return false;

            bool e = IsWallBlock(access, x + 1, y, z, dim);
            bool w = IsWallBlock(access, x - 1, y, z, dim);
            bool s = IsWallBlock(access, x, y, z + 1, dim);
            bool n = IsWallBlock(access, x, y, z - 1, dim);
            if ((w && e && !n && !s) || (n && s && !w && !e)) return false;

            static bool CoveredOrWall(IBlockAccessor a, int nx, int ny, int nz, int nd) =>
                HasRoofCover(a, nx, ny, nz, nd) || IsWallBlock(a, nx, ny, nz, nd);

            if (!CoveredOrWall(access, x + 1, y, z, dim) || !CoveredOrWall(access, x - 1, y, z, dim) ||
                !CoveredOrWall(access, x, y, z + 1, dim) || !CoveredOrWall(access, x, y, z - 1, dim))
                return false;

            bool WallAxis(int dx, int dz)
            {
                for (int d = 1; d <= 8; d++)
                {
                    int tx = x + dx * d, tz = z + dz * d;
                    if (IsWallBlock(access, tx, y, tz, dim) || IsDoorBoundary(access, tx, y, tz, dim, dx, dz))
                        return true;
                    if (!HasRoofCover(access, tx, y, tz, dim))
                        return false;
                }
                return false;
            }
            return WallAxis(0, 1) && WallAxis(0, -1) && WallAxis(1, 0) && WallAxis(-1, 0);
        }

        static void AddShelterCells(IWorldAccessor world, IBlockAccessor access, Site centre, IPlayer owner,
            List<VillageFeature> features)
        {
            const int radius = 32;
            const int vertical = 8;
            var shelters = new List<(int DistSq, VillageFeature Feature)>();
            for (int dx = -radius; dx <= radius; dx += 2)
            {
                int wx = centre.X + dx;
                for (int dz = -radius; dz <= radius; dz += 2)
                {
                    int wz = centre.Z + dz;
                    for (int y = centre.Y - vertical; y <= centre.Y + vertical; y++)
                    {
                        var p = new BlockPos(wx, y, wz, centre.Dimension);
                        if (access.GetChunkAtBlockPos(p) == null) break;
                        if (access.GetBlock(p).Id != 0 || access.GetBlock(p.UpCopy()).Id != 0)
                            continue;
                        if (!access.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index])
                            continue;
                        if (!IsEnclosedShelter(access, wx, y, wz, centre.Dimension) || Cave(access, p))
                            continue;
                        if (owner != null && world.Claims.TestAccess(owner, p, EnumBlockAccessFlags.Use) != EnumWorldAccessResponse.Granted)
                            continue;
                        int dy = y - centre.Y;
                        shelters.Add((dx * dx + dy * dy + dz * dz,
                            new VillageFeature(VillageFeatureKind.Shelter, centre.Dimension, wx, y, wz, "shelter", true)));
                        break;
                    }
                }
            }
            features.AddRange(shelters.OrderBy(s => s.DistSq).Take(48).Select(s => s.Feature));
        }

        internal static string FormatSummary(Register village, SettlementSnapshot snap)
        {
            if (village == null || snap == null) return "Scan unavailable.";
            int beds = snap.Count(VillageFeatureKind.Bed);
            int storage = snap.Count(VillageFeatureKind.Chest) + snap.Count(VillageFeatureKind.Basket);
            int stations = snap.Count(VillageFeatureKind.Quern) + snap.Count(VillageFeatureKind.Forge) +
                snap.Count(VillageFeatureKind.Anvil) + snap.Count(VillageFeatureKind.Oven) +
                snap.Count(VillageFeatureKind.Firepit) + snap.Count(VillageFeatureKind.Bloomery) +
                snap.Count(VillageFeatureKind.Kiln);
            int shelters = snap.Count(VillageFeatureKind.Shelter);
            return $"{village.Name} scan · beds {beds}, storage {storage}, stations {stations}, shelter cells {shelters} (life {(village.Living ? "on" : "off")}).";
        }
    }
}
