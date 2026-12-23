"""#112 paired Oak verification: unobserved shortcut, mid-crossing StopWalk replan, shared doorway reservation, and total-block refusal."""
import base64
import json
import os
from pathlib import Path
import re
import shutil
import sys
import time

if not __debug__:
    raise RuntimeError("Run without -O")

MOD = Path(__file__).resolve().parents[1]
LIVE = MOD.parent / "vs-live"
if Path.cwd() != LIVE:
    raise RuntimeError(f"Run from {LIVE}")
home = Path(os.environ["VILLAGE_SOCIETY_HOME"]).resolve(strict=True)
if home.parent != MOD / "run" or os.environ.get("VILLAGE_SEMANTIC") != "0":
    raise RuntimeError("Set VILLAGE_SOCIETY_HOME under vs-villagers/run and VILLAGE_SEMANTIC=0")
if not (home / "engine/SocietySim.Cli.exe").is_file():
    raise RuntimeError("Missing SocietySim.Cli.exe in VILLAGE_SOCIETY_HOME")

sys.path.insert(0, str(LIVE / "scripts/harness/paired"))
sys.path.insert(0, str(MOD / "tests"))
import condition
import doors
import navigation as nav
import trades
import world
from world import h, load, save
from shift import command, photo, read, tool
import in_game_smith as smith
import in_game_arborist as forest


def pos(x, z, y=4):
    return (512000 + x, y, 512000 + z)


def at(x, z, y=4):
    return (512000 + x, y, 512000 + z)


DOOR1 = pos(50, 27)
DOOR1_EXIT = pos(50, 26)
DOOR2 = pos(53, 30)
DOOR2_EXIT = pos(54, 30)


def log_snapshot():
    logs = h.logs_dir()
    return {
        name: (logs / name).stat().st_size if (logs / name).is_file() else 0
        for name in ("client-main.log", "server-main.log")
    }


def assert_clean_logs(before):
    logs = h.logs_dir()
    out = {}
    for name, offset in before.items():
        path = logs / name
        if not path.is_file():
            out[name] = ""
            continue
        with path.open("rb") as f:
            f.seek(offset)
            added = f.read().decode("utf-8-sig", errors="replace")
        bad = [line for line in added.splitlines() if "[Error]" in line or "[Fatal]" in line]
        assert not bad, (name, bad)
        out[name] = added
    return out


def guard(expected_pid=None):
    name, root, _ = world.context()
    status = h.api("status")
    assert name == status["world"] == load("fixture")["world"]
    pid = expected_pid if expected_pid is not None else load("initial")["process"]
    assert status["process"] == pid, (status["process"], pid)
    view = h.api("viewport")
    assert view["mode"] == "free" and not view["mouseGrabbed"]
    assert view["captures"] == 0 and view["pointerMoves"] == 0, view
    return name, root, pid


def aim(point, stand, pid=None):
    guard(pid)
    h.api("teleport", dict(zip("xyz", stand)))
    time.sleep(0.55)
    h.api("look", dict(zip("xyz", point)))
    time.sleep(0.45)


def clock():
    data, = list((home / "residents").glob("*/latest.json"))
    return json.loads(data.read_text(encoding="utf8"))


def routefix(op):
    res = h.api("command", dict(text="/routefix " + op, wait_ms=800))
    replies = [r["text"] for r in res["replies"] if r["type"] == "CommandSuccess"]
    assert len(replies) == 1, (op, res)
    return replies[0]


def door_states():
    d1 = nav.block(DOOR1)["server"]["blockEntityData"]["opened"] == "True"
    d2 = nav.block(DOOR2)["server"]["blockEntityData"]["opened"] == "True"
    return d1, d2


def set_speed(current, want):
    if current != want:
        command(f"time calendarspeedmul {want}", "")
    return want


def parse_clock():
    text = routefix("time")
    m = re.fullmatch(r"hour=([0-9.]+) tod=(\d\d):(\d\d) len=([0-9.]+)", text)
    assert m, text
    return float(m.group(1)), int(m.group(2)), int(m.group(3)), float(m.group(4))


ROUTE_HELPER = r"""
    static BlockPos BlockAt(int x, int z, int y = 4) => new BlockPos(512000 + x, y, 512000 + z, 0);
    bool armedBlockPrimary;
    long armTickId;
    string armedBlockState = "idle";
    string armedBlockOwnerUid;

    void DisarmBlockPrimary(ICoreServerAPI api)
    {
        armedBlockPrimary = false;
        if (armTickId != 0)
        {
            api.Event.UnregisterGameTickListener(armTickId);
            armTickId = 0;
        }
    }

    void TryArmedBlockPrimary(ICoreServerAPI api)
    {
        if (!armedBlockPrimary) return;
        var w = api.World;
        var map = w.BlockAccessor;
        var d1 = BlockBehaviorDoor.getDoorAt(w, BlockAt(50, 27));
        if (d1 == null || !d1.Opened) return;
        Vintagestory.API.Common.Entities.Entity bera = null;
        foreach (var e in w.LoadedEntities.Values)
        {
            if (e != null && e.Alive && e.Code != null && e.Code.ToString() == "villagersample:resident-bera")
            {
                bera = e;
                break;
            }
        }
        if (bera == null) return;
        if (bera.WatchedAttributes.GetString("village:decision") != "walk") return;
        double bx = bera.ServerPos.X;
        double bz = bera.ServerPos.Z;
        if (Math.Abs(bx - 512050.5) > 1.2 || bz < 512027.35 || bz > 512029.5) return;
        var target = BlockAt(50, 26);
        var owner = string.IsNullOrEmpty(armedBlockOwnerUid) ? null : w.PlayerByUid(armedBlockOwnerUid);
        if (owner == null ||
            w.Claims.TestAccess(owner, target, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted ||
            w.Claims.TestAccess(owner, target.UpCopy(), EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted)
        {
            armedBlockState = "error:No claim access or owner";
            DisarmBlockPrimary(api);
            return;
        }
        if (w.GetIntersectingEntities(target, new[]{ new Cuboidf(0, 0, 0, 1, 2, 1) }, e => e.Alive).Length > 0)
        {
            armedBlockState = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "error:Obstruction cell occupied at {0:F2},{1:F2}", bx, bz);
            DisarmBlockPrimary(api);
            return;
        }
        var stone = w.GetBlock(new AssetLocation("game:rock-granite"));
        if (stone == null)
        {
            armedBlockState = "error:Missing granite";
            DisarmBlockPrimary(api);
            return;
        }
        map.SetBlock(stone.Id, target);
        map.MarkBlockDirty(target);
        map.SetBlock(stone.Id, target.UpCopy());
        map.MarkBlockDirty(target.UpCopy());
        armedBlockState = string.Format(System.Globalization.CultureInfo.InvariantCulture, "blocked:{0:F2},{1:F2}", bx, bz);
        DisarmBlockPrimary(api);
    }

    TextCommandResult RouteOp(ICoreServerAPI api, IPlayer player, string op)
    {
        var w = api.World;
        var map = w.BlockAccessor;
        if (w.WorldName != "@WORLD@" || w.WorldName != Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD") ||
            player.Entity.Pos.Dimension != 0 || w.AllOnlinePlayers.Length != 1)
            return TextCommandResult.Error("Wrong fixture");
        if (op == "time")
        {
            double len = w.Calendar.HoursPerDay;
            double tod = w.Calendar.HourOfDay;
            int mins = (int)Math.Floor((tod % len) * 60);
            return TextCommandResult.Success(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "hour={0:R} tod={1:00}:{2:00} len={3:R}", w.Calendar.TotalHours, mins / 60, mins % 60, len));
        }
        var d1Pos = BlockAt(50, 27);
        var d2Pos = BlockAt(53, 30);
        if (op == "place-alt")
        {
            var block = w.GetBlock(new AssetLocation("game:door-solid-oak"));
            if (block == null || map.GetBlock(d2Pos).Id != 0 || map.GetBlock(d2Pos.UpCopy()).Id != 0 ||
                !map.GetBlock(d2Pos.DownCopy()).SideSolid[BlockFacing.UP.Index] ||
                !map.GetBlock(BlockAt(52, 30, 3)).SideSolid[BlockFacing.UP.Index] ||
                !map.GetBlock(BlockAt(54, 30, 3)).SideSolid[BlockFacing.UP.Index] ||
                map.GetBlock(BlockAt(52, 30)).Id != 0 || map.GetBlock(BlockAt(54, 30)).Id != 0 ||
                w.GetIntersectingEntities(d2Pos, new[]{ new Cuboidf(0, 0, 0, 1, 2, 1) }, e => e.Alive).Length > 0)
                return TextCommandResult.Error("Unsafe door2 site");
            var hit = new BlockSelection { Position = d2Pos.Copy(), Face = BlockFacing.UP,
                HitPosition = new Vec3d(.5, 1, .5), DidOffset = true, Block = map.GetBlock(d2Pos.DownCopy()) };
            string reason = null;
            if (!block.TryPlaceBlock(w, player, new ItemStack(block), hit, ref reason))
                return TextCommandResult.Error("Refused door2 " + reason);
            var placed = BlockBehaviorDoor.getDoorAt(w, d2Pos);
            if (placed == null || placed.facingWhenClosed.Axis != EnumAxis.X || placed.Opened)
                return TextCommandResult.Error("Door2 facing or state wrong: " + placed?.facingWhenClosed.Code);
            return TextCommandResult.Success("Door2 closed facing " + placed.facingWhenClosed.Code);
        }
        if (op is "block-primary" or "unblock-primary" or "block-alt" or "unblock-alt")
        {
            bool primary = op.EndsWith("primary", StringComparison.Ordinal);
            bool block = op.StartsWith("block-", StringComparison.Ordinal);
            var target = primary ? BlockAt(50, 26) : BlockAt(54, 30);
            if (w.Claims.TestAccess(player, target, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted ||
                w.Claims.TestAccess(player, target.UpCopy(), EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted)
                return TextCommandResult.Error("No claim access");
            if (block)
            {
                if (w.GetIntersectingEntities(target, new[]{ new Cuboidf(0, 0, 0, 1, 2, 1) }, e => e.Alive).Length > 0)
                    return TextCommandResult.Error("Obstruction cell occupied");
                var stone = w.GetBlock(new AssetLocation("game:rock-granite"));
                if (stone == null) return TextCommandResult.Error("Missing granite");
                map.SetBlock(stone.Id, target);
                map.SetBlock(stone.Id, target.UpCopy());
                return TextCommandResult.Success("Blocked " + (primary ? "primary" : "alt"));
            }
            map.SetBlock(0, target);
            map.SetBlock(0, target.UpCopy());
            return TextCommandResult.Success("Unblocked " + (primary ? "primary" : "alt"));
        }
        if (op == "plant-near")
        {
            const int tx = 512045, tz = 512020;
            var log = w.GetBlock(new AssetLocation("game:log-grown-pine-ud"));
            var leaf = w.GetBlock(new AssetLocation("game:leaves-grown1-pine"));
            if (log == null || leaf == null) return TextCommandResult.Error("Missing pine blocks");
            var plan = new System.Collections.Generic.List<(BlockPos pos, Block block)>();
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                var floor = new BlockPos(tx + dx, 3, tz + dz, 0);
                if (map.GetChunkAtBlockPos(floor) == null || !map.GetBlock(floor).SideSolid[BlockFacing.UP.Index])
                    return TextCommandResult.Error("Need solid floor at " + floor);
                for (int y = 4; y <= 8; y++)
                {
                    var p = new BlockPos(tx + dx, y, tz + dz, 0);
                    if (map.GetBlock(p).Id != 0 || map.GetBlockEntity(p) != null ||
                        w.Claims.TestAccess(player, p, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted)
                        return TextCommandResult.Error("Occupied tree cell " + p);
                    if (dx == 0 && dz == 0 && y <= 7) plan.Add((p, log));
                    else if (y >= 6) plan.Add((p, leaf));
                }
            }
            foreach (var step in plan) map.SetBlock(step.block.Id, step.pos);
            return TextCommandResult.Success("Planted near pine");
        }
        if (op == "doors")
        {
            var d1 = BlockBehaviorDoor.getDoorAt(w, d1Pos);
            var d2 = BlockBehaviorDoor.getDoorAt(w, d2Pos);
            if (d1 == null || d2 == null) return TextCommandResult.Error("Missing door");
            return TextCommandResult.Success($"door1={d1.Opened} door2={d2.Opened}");
        }
        if (op == "reset-hearth")
        {
            var pitPos = BlockAt(47, 30);
            var forgePos = BlockAt(47, 32);
            var pit = w.GetBlock(new AssetLocation("game:firepit-cold"));
            var forge = w.GetBlock(new AssetLocation("game:forge"));
            if (pit == null || forge == null) return TextCommandResult.Error("Missing hearth blocks");
            if (w.Claims.TestAccess(player, pitPos, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted ||
                w.Claims.TestAccess(player, forgePos, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted)
                return TextCommandResult.Error("No claim access");
            map.SetBlock(0, pitPos);
            map.SetBlock(pit.Id, pitPos);
            map.MarkBlockDirty(pitPos);
            map.SetBlock(0, forgePos);
            map.SetBlock(forge.Id, forgePos);
            map.MarkBlockDirty(forgePos);
            return TextCommandResult.Success("Reset hearth");
        }
        if (op == "arm-block-primary")
        {
            var target = BlockAt(50, 26);
            var d1 = BlockBehaviorDoor.getDoorAt(w, d1Pos);
            if (w.Claims.TestAccess(player, target, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted ||
                w.Claims.TestAccess(player, target.UpCopy(), EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted)
                return TextCommandResult.Error("No claim access");
            if (map.GetBlock(target).Id != 0 || map.GetBlock(target.UpCopy()).Id != 0)
                return TextCommandResult.Error("Target not air");
            if (d1 == null || d1.Opened)
                return TextCommandResult.Error("Door1 not closed");
            armedBlockOwnerUid = player.PlayerUID;
            armedBlockPrimary = true;
            armedBlockState = "armed";
            if (armTickId == 0)
                armTickId = api.Event.RegisterGameTickListener(_ => TryArmedBlockPrimary(api), 20);
            return TextCommandResult.Success("Armed block-primary");
        }
        if (op == "arm-status")
            return TextCommandResult.Success(armedBlockState);
        return TextCommandResult.Error("Unknown route op " + op);
    }
"""


def build_fixture():
    cells, ports = nav.layout()
    assert pos(50, 27) in ports
    stone = cells[at(50, 27, 3)]
    assert "granite" in stone
    for x in range(46, 54):
        for z in range(28, 35):
            floor = at(x, z, 3)
            if floor in cells and "planks" in cells[floor]:
                cells[floor] = stone
    # Carve Door 2 at (53, 4..5, 30) and ensure flat stone floor at Entry/At/Exit.
    for cx, cz in ((52, 30), (53, 30), (54, 30)):
        cells[at(cx, cz, 3)] = stone
        for cy in (4, 5):
            cells.pop(at(cx, cz, cy), None)
    for cx, cz in ((50, 26), (50, 28)):
        for cy in (4, 5):
            cells.pop(at(cx, cz, cy), None)
    cells[at(50, 30, 7)] = "game:paperlantern-on"
    cells[at(75, 19, 7)] = "game:paperlantern-on"
    cells[at(52, 34, 7)] = "game:paperlantern-on"

    rows = [
        (48, 24, "chest-south", "firewood:1 charcoal:10 nugget-nativecopper:20 firestarter:1 tongs:1 crucible-blue-fired:1"),
        (47, 30, "firepit-cold", ""),
        (47, 31, "ingotmold-blue-fired", ""),
        (47, 32, "forge", ""),
        (49, 32, "anvil-copper", ""),
        (50, 32, "chest-north", "hammer-copper:1 stick:1"),
        (51, 28, "chest-west", ""),
        (52, 29, "chest-west", "axe-felling-copper:1 treeseed-pine:2"),
        (45, 24, "chest-east", ""),
    ]
    plan = []
    for x, z, code, stock in rows:
        a, b, c = pos(x, z)
        assert (a, b, c) not in cells and (a, b + 1, c) not in cells
        plan.append(f'(new BlockPos({a},{b},{c},0),"game:{code}","{cells[a,3,c]}","{stock}"),')
    save("site", rows)

    equip = trades.EQUIP.replace("@ROWS@", "\n".join(plan)).replace(
        'var item=w.GetItem(new AssetLocation("game",pair[0]));',
        'CollectibleObject item=(CollectibleObject)w.GetItem(new AssetLocation("game",pair[0])) ?? w.GetBlock(new AssetLocation("game",pair[0]));',
    )
    door = doors.FIXTURE.replace("@EQUIP@", equip).replace("512048,4,512010", "512050,4,512027")
    marker_if = '        if (op=="survey"'
    assert door.count(marker_if) == 1
    door = door.replace(marker_if, smith.RESTOCK + marker_if)
    cmd_anchor = '        api.ChatCommands.Create("testdoor")'
    assert door.count(cmd_anchor) == 1
    door = door.replace(
        cmd_anchor,
        '''        api.ChatCommands.Create("arboristfix").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)
            .WithArgs(api.ChatCommands.Parsers.Word("op"))
            .HandleWith(args => ArboristOp(api, args.Caller.Player, (string)args[0], "1"));
        api.ChatCommands.Create("routefix").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)
            .WithArgs(api.ChatCommands.Parsers.Word("op"))
            .HandleWith(args => RouteOp(api, args.Caller.Player, (string)args[0]));
''' + cmd_anchor,
    )
    class_marker = "public sealed class TradeFixture : ModSystem\n{"
    assert door.count(class_marker) == 1
    door = door.replace(class_marker, class_marker + "\n" + forest.ARBORIST_HELPER + "\n" + ROUTE_HELPER)
    raw = "\n".join(f"{x},{y},{z},{code}" for (x, y, z), code in sorted(cells.items(), key=lambda t: t[0][1]))
    layout = nav.FIXTURE.replace("@DATA@", base64.b64encode(raw.encode()).decode())
    src = (
        layout.replace("public class NavFixture", "using Vintagestory.GameContent;\npublic class NavFixture")
        + "\npublic sealed class TradeFixture"
        + door.split("public sealed class TradeFixture", 1)[1]
    )
    return src, len(plan)


def setup_world():
    condition.start()
    name, root, pid = guard()
    mod_dir = root / "Villagers"
    shutil.copytree(MOD / "Villagers", mod_dir)
    res = h.editor("open", {"mod": str(mod_dir)})
    save("villagers-open", res)
    assert res["joined"] and not res["engineRelaunched"], res

    src, count = build_fixture()
    folder = root / "RouteFixture"
    folder.mkdir()
    (folder / "modinfo.json").write_text(json.dumps(dict(type="code", name="RouteFixture", modid="routefixture", version="0.0.1")))
    (folder / "Fixture.cs").write_text(src.replace("@WORLD@", name), encoding="utf-8")
    fix = h.editor("open", {"mod": str(folder)})
    save("fixture-open", fix)
    assert fix.get("joined") and not fix["engineRelaunched"], fix

    command("testplot", "Player clear")
    command("testlayout", "differences 0")
    time.sleep(0.8)
    command("testdoor survey", f"Ready {count}")
    command("testdoor equip", f"Equipped {count}")
    # Place Door 1 (Z-axis) and Door 2 (X-axis).
    aim(at(50.5, 27.5, 4.3), at(50.5, 25.5))
    command("testdoor place", "Door closed")
    command("testdoor inspect", "Door closed")
    aim(at(53.5, 30.5, 4.3), at(55.5, 30.5))
    assert "Door2 closed facing" in routefix("place-alt")
    assert routefix("plant-near") == "Planted near pine"
    command("time calendarspeedmul 0.01", "")
    command("time set 07", "")
    assert door_states() == (False, False)

    # Spawn & contract Bera inside the smithy.
    aim((512052.5, 3.75, 512034.5), (512051.5, 4, 512032.5))
    assert not h.api("entities?code=villagersample:resident-bera")["server"]
    spawned = tool("vs_spawn_entity", code="villagersample:resident-bera", x=512050.5, y=4.1, z=512030.5)
    time.sleep(1.0)
    bera = read("bera")[0]
    assert bera["id"] == spawned["id"] and bera["watched"]["village:trade"] == "Smith"
    save("bera-init", bera)
    command("villagepact found Oak", "Founded Oak.")
    time.sleep(0.5)
    command("villagepact bed", "Selected bed")
    offer = h.api("command", dict(text=f"/villagepact offer {bera['id']} smith day", wait_ms=750))
    ticket = next(re.search(r"Considering ([a-f0-9]{32})", r["text"])[1] for r in offer["replies"] if r["type"] == "CommandSuccess")
    time.sleep(2.5)
    command("villagepact review " + ticket, "Full 24-hour agreement")
    command("villagepact confirm " + ticket, "Joined Oak.")
    time.sleep(2.5)
    command("villagepact roster", "population 1")
    aim(at(51.5, 29.0, 5.2), at(52.4, 29.2))
    photo("setup-two-routes")
    return pid, ticket


def wait_cold_hearth(pid, burn_speed=1, burn_deadline=30):
    assert routefix("reset-hearth") == "Reset hearth"
    time.sleep(0.5)
    command(f"time calendarspeedmul {burn_speed}", "")
    deadline = time.monotonic() + burn_deadline
    last_print = 0.0
    while float(nav.block(pos(47, 30))["server"]["blockEntityData"]["fuelBurnTime"]) > 0:
        guard(pid)
        now = time.monotonic()
        if now - last_print >= 30:
            last_print = now
            print("hearth burn remaining:", nav.block(pos(47, 30))["server"]["blockEntityData"]["fuelBurnTime"], flush=True)
        assert now < deadline, "Firepit fuel still burning"
        time.sleep(1.0)
    command("time calendarspeedmul 8", "")
    cool_deadline = time.monotonic() + 90
    try:
        while True:
            guard(pid)
            pit = nav.block(pos(47, 30))["server"]["blockEntityData"]
            forge = nav.block(pos(47, 32))["server"]["blockEntityData"]
            if pit["canIgniteFuel"] == "False" and forge["burning"] == "0":
                return
            assert time.monotonic() < cool_deadline, ("Hearth still smouldering", pit, forge)
            time.sleep(0.5)
    finally:
        command("time calendarspeedmul 0.05", "")


def check_stored_hammers(expected_count, pid=None):
    guard(pid)
    store = tool("vs_get_block", x=512051, y=4, z=512028, condition_world=load("fixture")["world"])
    slots = [s for s in store["server"]["inventory"]["slots"] if s["count"]]
    client_slots = [s for s in store["inventory"]["slots"] if s["count"]]
    assert [{k: v for k, v in s.items() if k != "condition"} for s in slots] == client_slots, (slots, client_slots)
    assert len(slots) == expected_count, slots
    for s in slots:
        assert s["code"] == "game:hammer-copper" and s["count"] == 1
        assert s["condition"] == dict(nominal=500, remaining=500, explicitWear=False), s
    return slots


def hammer_cmd(actor):
    last = actor["watched"].get("village:smithOrder", "")
    return f"villagepact hammer {actor['id']}" + (" " + last if last else "")


def scenario_a_shortcut(pid):
    logs0 = log_snapshot()
    assert routefix("block-primary") == "Blocked primary"
    assert door_states() == (False, False)

    speed = set_speed(None, 0.1)
    bera0 = read("bera")[0]
    aim(at(50.5, 28.5, 4.8), at(51.6, 31.8))
    command(hammer_cmd(bera0), "Copper hammer ordered.")

    saw_d2_open_out = False
    saw_d1_out = False
    unblocked = False
    gathered = False
    saw_d1_return = False
    saw_d2_return = False
    trace = []
    start_t = time.monotonic()
    while time.monotonic() - start_t < 320:
        guard(pid)
        s, _ = read("bera")
        w = s["watched"]
        act = w.get("village:activity", "")
        dec = w.get("village:decision", "")
        res = w.get("village:result", "")
        d1, d2 = door_states()
        x, y, z = s["x"], s["y"], s["z"]
        row = dict(t=round(time.monotonic() - start_t, 2), x=round(x - 512000, 2), z=round(z - 512000, 2),
                   act=act, dec=dec, res=res, d1=d1, d2=d2)
        if not trace or (trace[-1]["act"], trace[-1]["dec"], trace[-1]["res"], trace[-1]["d1"], trace[-1]["d2"]) != (act, dec, res, d1, d2):
            trace.append(row)
            print("A:", row, flush=True)
        if not unblocked:
            if d1:
                saw_d1_out = True
            if (d2 or (x >= 512052.2 and z >= 512029.5)) and not saw_d2_open_out:
                saw_d2_open_out = True
                h.api("teleport", dict(zip("xyz", at(55.5, 29.0, 5.2))))
                h.api("look", dict(x=x, y=y + 0.85, z=z))
                photo("alt-route-door2")
            if (dec == "gather" or (res == "walk completed" and z < 512026)) and z < 512026:
                save("scenario-a-at-yard-clock", clock())
                assert routefix("unblock-primary") == "Unblocked primary"
                unblocked = True
                print("A: Unblocked shortcut at yard", flush=True)
        else:
            if res == "gather completed":
                gathered = True
            if gathered and dec == "walk" and w.get("village:orders", "0") == "0":
                if (d1 or (z >= 512026.2 and abs(x - 512050.5) < 1.2)) and not saw_d1_return:
                    saw_d1_return = True
                    h.api("teleport", dict(zip("xyz", at(51.8, 25.0, 4.9))))
                    h.api("look", dict(x=x, y=y + 0.85, z=z))
                    photo("shortcut-door1-return")
                if d2:
                    saw_d2_return = True
        if w.get("village:job") == "blocked" or res == "deposit completed":
            break
        if act == "Sleeping":
            speed = set_speed(speed, 18)
            time.sleep(0.25)
        elif act.startswith("Cooling"):
            speed = set_speed(speed, 2)
            time.sleep(0.2)
        elif act.startswith(("Smelting", "Heating")):
            speed = set_speed(speed, 1)
            time.sleep(0.2)
        else:
            speed = set_speed(speed, 0.1)
            time.sleep(0.04)

    save("scenario-a-trace", trace)
    final_s = read("bera")[0]
    assert final_s["watched"]["village:result"] == "deposit completed", final_s["watched"]
    assert final_s["watched"]["village:orders"] == "1"
    assert saw_d2_open_out and not saw_d1_out, (saw_d2_open_out, saw_d1_out)
    assert saw_d1_return and not saw_d2_return, (saw_d1_return, saw_d2_return)
    assert door_states() == (False, False)
    yard_conns = load("scenario-a-at-yard-clock")["Connections"]
    assert any(len(k.split(">")) == 2 and "/yard/" in k.split(">")[1] and v >= 4 for k, v in yard_conns.items()), yard_conns
    check_stored_hammers(1, pid)
    added = assert_clean_logs(logs0)
    passages = re.findall(r"Village passage \S+ entry at (\d+, \d+, \d+),", added["server-main.log"])
    assert passages == ["512053, 4, 512030", "512050, 4, 512027"], passages
    print("PASS Scenario A: unobserved shortcut skipped Door 1 until opened, then returned via Door 1")


def scenario_b_obstruction_and_reopen():
    name, _, pid = guard()
    wait_cold_hearth(pid)
    aim(at(50.5, 29.0, 4.5), at(51.6, 31.8), pid)
    command("testdoor restock", "Fresh timber")
    logs0 = log_snapshot()

    speed = set_speed(None, 0.1)
    bera0 = read("bera")[0]
    order1 = bera0["watched"]["village:smithOrder"]
    assert routefix("arm-block-primary") == "Armed block-primary"
    command(hammer_cmd(bera0), "Copper hammer ordered.")
    order2 = read("bera")[0]["watched"]["village:smithOrder"]
    assert order2 != order1

    obstructed = False
    saw_stop = False
    saw_d2 = False
    pack_snapshot = None
    trace = []
    start_t = time.monotonic()
    while time.monotonic() - start_t < 320:
        guard(pid)
        s, _ = read("bera")
        w = s["watched"]
        act = w.get("village:activity", "")
        dec = w.get("village:decision", "")
        res = w.get("village:result", "")
        d1, d2 = door_states()
        x, y, z = s["x"], s["y"], s["z"]
        row = dict(t=round(time.monotonic() - start_t, 2), x=round(x - 512000, 2), z=round(z - 512000, 2),
                   act=act, dec=dec, res=res, d1=d1, d2=d2)
        if not trace or (trace[-1]["act"], trace[-1]["dec"], trace[-1]["res"], trace[-1]["d1"], trace[-1]["d2"]) != (act, dec, res, d1, d2):
            trace.append(row)
            print("B:", row, flush=True)

        if not obstructed and nav.block(DOOR1_EXIT)["server"]["block"] == "game:rock-granite":
            pack_snapshot = s["villagerInventory"]
            obstructed = True
            h.api("teleport", dict(zip("xyz", at(51.5, 29.5, 5.2))))
            h.api("look", dict(x=x, y=y + 0.85, z=z))
            photo("mid-crossing-obstructed")
            print("B: Mid-crossing obstruction observed outside Door 1", flush=True)
        if not obstructed and time.monotonic() - start_t > 12:
            st = routefix("arm-status")
            assert not st.startswith("error:"), st

        if obstructed:
            if res == "walk stopped":
                saw_stop = True
            if d2 and dec == "walk":
                if not saw_d2:
                    h.api("teleport", dict(zip("xyz", at(55.5, 29.0, 5.2))))
                    h.api("look", dict(x=x, y=y + 0.85, z=z))
                    photo("replan-door2")
                saw_d2 = True

        if w.get("village:job") == "blocked" or res == "deposit completed":
            break
        if act == "Sleeping":
            speed = set_speed(speed, 18)
            time.sleep(0.25)
        elif act.startswith("Cooling"):
            speed = set_speed(speed, 2)
            time.sleep(0.2)
        elif act.startswith(("Smelting", "Heating")):
            speed = set_speed(speed, 1)
            time.sleep(0.2)
        else:
            speed = set_speed(speed, 0.1)
            time.sleep(0.04)

    save("scenario-b-trace", trace)
    assert obstructed and saw_stop and saw_d2, (obstructed, saw_stop, saw_d2)
    arm_st = routefix("arm-status")
    assert arm_st.startswith("blocked:"), arm_st
    final_s = read("bera")[0]
    assert final_s["watched"]["village:result"] == "deposit completed", final_s["watched"]
    assert final_s["watched"]["village:orders"] == "2"
    assert final_s["watched"]["village:unsettled"] == ""
    assert pack_snapshot is not None and any(s["code"] for s in pack_snapshot["slots"])
    clk = clock()
    person, = clk["People"].values()
    assert person["StopSite"] and "/stop/" in person["StopSite"] and person["StopPosition"], person
    check_stored_hammers(2, pid)
    aim(at(51.0, 28.0, 4.9), at(52.2, 29.8), pid)
    photo("hammer2-delivered")

    added = assert_clean_logs(logs0)
    assert "Village passage obstructed at" in added["server-main.log"]

    # Explicit save and reopen persistence check.
    before_reopen = dict(
        watched=final_s["watched"],
        pack=final_s["villagerInventory"],
        clock=clk,
        pid=pid,
        store=check_stored_hammers(2, pid),
    )
    save("scenario-b-before-reopen", before_reopen)
    world.stop()
    new_pid = world.play()
    assert new_pid != pid
    save("reopened", dict(process=new_pid))
    time.sleep(2.0)
    guard(new_pid)
    re_s, re_c = read("bera")
    assert re_s["watched"] == before_reopen["watched"]
    assert re_s["watched"]["village:identity"] == re_c["watched"]["village:identity"]
    assert re_s["villagerInventory"] == before_reopen["pack"]
    assert clock() == before_reopen["clock"]
    check_stored_hammers(2, new_pid)
    assert not h.api("failures")["failures"]
    print("PASS Scenario B: mid-crossing StopWalk -> alternate Door 2 delivery + reopen persistence", new_pid)
    return new_pid


def scenario_d_shared_doorway(pid, bera_ticket):
    logs0 = log_snapshot()
    assert routefix("unblock-primary") == "Unblocked primary"
    d1, _ = door_states()
    if d1:
        aim(at(50.5, 27.5, 4.4), at(50.5, 25.5), pid)
        command("testdoor close", "Door closed")
    assert routefix("block-alt") == "Blocked alt"
    assert door_states()[0] is False

    # Roll forward strictly to next morning and renew Bera's agreement so Scenario D & C run uninterrupted in daylight.
    command("villagepact end " + bera_ticket, "Agreement ended. Rights withdrawn.")
    wait_cold_hearth(pid, burn_speed=1, burn_deadline=30)
    _, hh, _, _ = parse_clock()
    add_h = 31 - hh if hh >= 6 else 7 - hh
    command(f"time add {add_h} hours", "")
    time.sleep(1.0)
    aim((512052.5, 3.75, 512034.5), (512051.5, 4, 512032.5), pid)
    command("villagepact bed", "Selected bed")
    bera_now = read("bera")[0]
    aim((bera_now["x"], 4.8, bera_now["z"]), at(51.6, 31.8), pid)
    boffer = h.api("command", dict(text=f"/villagepact offer {bera_now['id']} smith day", wait_ms=750))
    bticket2 = next(re.search(r"Considering ([a-f0-9]{32})", r["text"])[1] for r in boffer["replies"] if r["type"] == "CommandSuccess")
    time.sleep(2.5)
    command("villagepact review " + bticket2, "Full 24-hour agreement")
    command("villagepact confirm " + bticket2, "Joined Oak.")
    time.sleep(2.5)
    command("villagepact roster", "population 1")

    aim(at(50.5, 29.0, 4.5), at(51.6, 31.8), pid)
    command("testdoor restock", "Fresh timber")

    # Spawn & hire Arborist Ivo equidistant outside Door 1 so both converge on closed Door 1 simultaneously.
    assert not h.api("entities?code=villagersample:resident-ivo")["server"]
    ivo_spawn = tool("vs_spawn_entity", code="villagersample:resident-ivo", x=512049.5, y=4.1, z=512024.5)
    time.sleep(1.0)
    ivo = read("ivo")[0]
    assert ivo["id"] == ivo_spawn["id"]
    aim(forest.BED, forest.BED_STAND, pid)
    command("villagepact bed", "Selected bed")
    aim((ivo["x"], 4.8, ivo["z"]), at(49.5, 23.0), pid)
    offer = h.api("command", dict(text=f"/villagepact offer {ivo['id']} arborist day", wait_ms=750))
    ticket = next(re.search(r"Considering ([a-f0-9]{32})", r["text"])[1] for r in offer["replies"] if r["type"] == "CommandSuccess")
    time.sleep(2.5)
    command("villagepact review " + ticket, "Full 24-hour agreement")
    command("villagepact confirm " + ticket, "Joined Oak.")
    time.sleep(2.5)
    command("villagepact roster", "population 2")

    # Schedule both for the exact same minute so both survey & approach Door 1 together.
    _, hh, mm, day_len = parse_clock()
    total_mins = (hh * 60 + mm + 5) % (int(round(day_len)) * 60)
    start_str = f"{total_mins // 60:02d}:{total_mins % 60:02d}"
    command("time calendarspeedmul 0.01", "")
    command("villagepact startat " + start_str, "New specialist orders start at " + start_str)
    bera = read("bera")[0]
    aim(at(50.5, 28.5, 4.8), at(51.6, 31.8), pid)
    command(hammer_cmd(bera), "Copper hammer ordered.")

    aim(pos(52, 29), at(52.5, 30.6), pid)
    command("villagepact supply", "Selected supply at 52, 4, 29")
    aim(pos(45, 24), at(46.5, 24.5), pid)
    command("villagepact store", "Selected store at 45, 4, 24")
    aim(pos(45, 20, 3.8), at(45.5, 22.5), pid)
    command(f"villagepact timber {ivo['id']}", "Timber harvest ordered.")

    assert read("bera")[0]["watched"]["village:activity"] == "Waiting for shift"
    assert read("ivo")[0]["watched"]["village:activity"] == "Waiting for shift"

    # Advance swiftly to the shift minute, then slow down to observe the doorway queue cleanly.
    h.api("command", dict(text="/time calendarspeedmul 10", wait_ms=50))
    until_start = time.monotonic() + 30
    while time.monotonic() < until_start:
        guard(pid)
        ba = read("bera")[0]["watched"].get("village:activity", "")
        ia = read("ivo")[0]["watched"].get("village:activity", "")
        if ba != "Waiting for shift" or ia != "Waiting for shift":
            break
        time.sleep(0.05)
    h.api("command", dict(text="/time calendarspeedmul 0.1", wait_ms=50))
    speed = 0.1

    saw_queued = False
    bera_crossed = False
    ivo_entered = False
    d1_cycles = 0
    prev_d1 = False
    trace = []
    start_t = time.monotonic()
    while time.monotonic() - start_t < 320:
        guard(pid)
        bs, _ = read("bera")
        is_, _ = read("ivo")
        bw, iw = bs["watched"], is_["watched"]
        d1, d2 = door_states()
        assert not d2, "Door 2 is blocked and must never open"
        if d1 and not prev_d1:
            d1_cycles += 1
        prev_d1 = d1
        bact, iact = bw.get("village:activity", ""), iw.get("village:activity", "")
        bres, ires = bw.get("village:result", ""), iw.get("village:result", "")
        for who, a in (("bera", bact), ("ivo", iact)):
            assert "Door unavailable, changed or restricted" not in a, (who, a, bw, iw)
            if a == "Waiting for the workshop door" and not saw_queued:
                saw_queued = True
                h.api("teleport", dict(zip("xyz", at(51.8, 29.2, 5.1))))
                h.api("look", dict(x=512050.5, y=4.8, z=512027.5))
                photo("shared-doorway-queue")
        row = dict(t=round(time.monotonic() - start_t, 2), d1=d1,
                   bz=round(bs["z"] - 512000, 2), bact=bact, bdec=bw.get("village:decision", ""), bres=bres,
                   iz=round(is_["z"] - 512000, 2), iact=iact, idec=iw.get("village:decision", ""), ires=ires)
        if not trace or (trace[-1]["bact"], trace[-1]["iact"], trace[-1]["d1"], trace[-1]["bres"], trace[-1]["ires"]) != (bact, iact, d1, bres, ires):
            trace.append(row)
            print("D:", row, flush=True)
        if bs["z"] < 512026:
            bera_crossed = True
        if is_["z"] > 512027.5:
            ivo_entered = True
        if bres == "deposit completed" and ires == "deposit completed":
            break
        if bact == "Sleeping" or iact == "Sleeping":
            speed = set_speed(speed, 18)
            time.sleep(0.25)
        elif bact.startswith("Cooling"):
            speed = set_speed(speed, 2)
            time.sleep(0.2)
        elif bact.startswith(("Smelting", "Heating")):
            speed = set_speed(speed, 1)
            time.sleep(0.2)
        else:
            speed = set_speed(speed, 0.1)
            time.sleep(0.04)

    save("scenario-d-trace", trace)
    assert saw_queued, "Expected peer doorway queue message 'Waiting for the workshop door'"
    assert read("bera")[0]["watched"]["village:orders"] == "3"
    assert read("ivo")[0]["watched"]["village:orders"] == "1"
    check_stored_hammers(3, pid)
    ivo_store = tool("vs_get_block", x=512045, y=4, z=512024, condition_world=load("fixture")["world"])
    ivo_items = [(s["code"], s["count"]) for s in ivo_store["server"]["inventory"]["slots"] if s["count"]]
    assert ("game:log-placed-pine-ud", 4) in ivo_items, ivo_items
    for _ in range(40):
        if door_states()[0] is False:
            break
        time.sleep(0.25)
    assert door_states()[0] is False
    aim(at(51.0, 28.0, 4.9), at(52.2, 29.8), pid)
    photo("shared-both-delivered")
    added = assert_clean_logs(logs0)
    d1_entries = re.findall(r"Village passage \S+ entry at 512050, 4, 512027,", added["server-main.log"])
    d2_entries = re.findall(r"Village passage \S+ entry at 512053, 4, 512030,", added["server-main.log"])
    assert not d2_entries, d2_entries
    assert bera_crossed and ivo_entered and (d1_cycles >= 2 or len(d1_entries) >= 2), (bera_crossed, ivo_entered, d1_cycles, len(d1_entries))
    print("PASS Scenario D: shared closed Door 1 queued cleanly, zero door errors, both delivered")
    return ticket


def scenario_c_total_block(pid, ivo_ticket):
    command("villagepact end " + ivo_ticket, "Agreement ended. Rights withdrawn.")
    if door_states()[0]:
        aim(at(50.5, 27.5, 4.4), at(50.5, 25.5), pid)
        command("testdoor close", "Door closed")
    wait_cold_hearth(pid)
    aim(at(50.5, 29.0, 4.5), at(51.6, 31.8), pid)
    command("testdoor restock", "Fresh timber")
    logs0 = log_snapshot()

    assert door_states()[0] is False
    yard_before = tool("vs_get_block", x=512048, y=4, z=512024, condition_world=load("fixture")["world"])["server"]["inventory"]["slots"]
    store_before = check_stored_hammers(3, pid)
    pack_before = read("bera")[0]["villagerInventory"]

    command("time calendarspeedmul 0.1", "")
    bera0 = read("bera")[0]
    assert routefix("arm-block-primary") == "Armed block-primary"
    command(hammer_cmd(bera0), "Copper hammer ordered.")

    both_blocked = False
    saw_stop = False
    start_t = time.monotonic()
    while time.monotonic() - start_t < 60:
        guard(pid)
        s, _ = read("bera")
        w = s["watched"]
        act = w.get("village:activity", "")
        dec = w.get("village:decision", "")
        res = w.get("village:result", "")
        d1, _ = door_states()
        if not both_blocked and nav.block(DOOR1_EXIT)["server"]["block"] == "game:rock-granite":
            both_blocked = True
        if not both_blocked and time.monotonic() - start_t > 12:
            st = routefix("arm-status")
            assert not st.startswith("error:"), st
        if both_blocked and res == "walk stopped":
            saw_stop = True
        if w.get("village:job") == "blocked":
            break
        time.sleep(0.05)

    assert both_blocked and saw_stop, (both_blocked, saw_stop)
    arm_st = routefix("arm-status")
    assert arm_st.startswith("blocked:"), arm_st
    end_s = read("bera")[0]
    ew = end_s["watched"]
    assert ew["village:job"] == "blocked" and ew["village:orders"] == "3"
    assert ew["village:activity"] == "Action suspended. Review required." or "Trying again soon" in ew["village:activity"], ew
    assert end_s["villagerInventory"] == pack_before
    yard_after = tool("vs_get_block", x=512048, y=4, z=512024, condition_world=load("fixture")["world"])["server"]["inventory"]["slots"]
    assert yard_after == yard_before
    assert check_stored_hammers(3, pid) == store_before
    clk = clock()
    bera_node = next(v for k, v in clk["People"].items() if v["Training"] == "smith")
    assert bera_node["StopSite"] and "/stop/" in bera_node["StopSite"] and bera_node["Pending"] is None and bera_node["Completed"] == 3
    stop_edge = next(e for e in clk["Closed"] if e.startswith(bera_node["StopSite"] + ">"))
    assert stop_edge in clk["Closed"]
    h.api("teleport", dict(zip("xyz", at(51.5, 29.5, 5.2))))
    h.api("look", dict(x=end_s["x"], y=end_s["y"] + 0.85, z=end_s["z"]))
    photo("total-block-refusal")
    added = assert_clean_logs(logs0)
    assert "No authorized action. Check route, needs and supplies." in added["server-main.log"]
    print("PASS Scenario C: total obstruction refused cleanly with Closed kept and supplies intact")


def run():
    pid, bera_ticket = setup_world()
    scenario_a_shortcut(pid)
    pid = scenario_b_obstruction_and_reopen()
    ivo_ticket = scenario_d_shared_doorway(pid, bera_ticket)
    scenario_c_total_block(pid, ivo_ticket)
    world.stop()
    print("PASS #112 ALL SCENARIOS COMPLETE (A shortcut, B mid-crossing replan + reload, D shared door queue, C total-block refusal)")


if __name__ == "__main__":
    assert re.fullmatch(r"route112-[a-z0-9]+|route112[a-z0-9]*", sys.argv[1]) and home.name == sys.argv[1]
    world.select("run/paired/" + sys.argv[1])
    run()
