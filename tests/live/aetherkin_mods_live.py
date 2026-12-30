r"""Live verification of K-menu Mods page auto-detection/hover/drop-down and Aetherkin Society Sim wildlife lifecycle + respawning.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/aetherkin_mods_live.py run/local-gemini/engine
"""
import json
import os
from pathlib import Path
import shutil
import sys
import time
import zipfile

from editor import ROOT, Session, wait
sys.path.insert(0, str(ROOT / "scripts"))
from package import compiled  # noqa: E402

MODS_SRC = ROOT.parent
GAME_DIR = Path(os.environ["APPDATA"]) / "Vintagestory"
APPDATA_MODS = Path(os.environ["APPDATA"]) / "VintagestoryData" / "Mods"
ARTIFACT_DIR = ROOT / "run/live/aetherkin_mods_proof"


def pack_code_mod(mod_dir: Path, dll_path: Path, out_zip: Path):
    with zipfile.ZipFile(out_zip, "w", compression=zipfile.ZIP_DEFLATED) as zf:
        for name in ("modinfo.json", "modicon.png"):
            p = mod_dir / name
            if p.is_file():
                zf.write(p, name)
        zf.write(dll_path, dll_path.name)
        assets = mod_dir / "assets"
        if assets.is_dir():
            for f in assets.rglob("*"):
                if f.is_file():
                    zf.write(f, f.relative_to(mod_dir).as_posix())


def stage_ken_mods(mods_dir: Path):
    mods_dir.mkdir(parents=True, exist_ok=True)
    staged = []

    aether_dir = MODS_SRC / "Aetherkin"
    aether_dll = aether_dir / "bin/Release/Aetherkin.dll"
    pack_code_mod(aether_dir, aether_dll, mods_dir / "aetherkin.zip")
    staged.append(mods_dir / "aetherkin.zip")

    ff_dir = MODS_SRC / "FangAndForge"
    ff_dll = ff_dir / "bin/Release/FangAndForge.dll"
    pack_code_mod(ff_dir, ff_dll, mods_dir / "fangforge.zip")
    staged.append(mods_dir / "fangforge.zip")

    for out_name, patterns in (
        ("atlasphysics.zip", ("atlasphysics*.zip", "AtlasCore_*.zip")),
        ("ropewerks.zip", ("ropewerks*.zip", "RopeWerks_*.zip")),
        ("bridgewerks.zip", ("bridgewerks*.zip", "BridgeWerks_*.zip")),
    ):
        matches = [p for pat in patterns for p in APPDATA_MODS.glob(pat) if p.is_file()]
        if matches:
            src = max(matches, key=lambda p: p.stat().st_mtime)
            dst = mods_dir / out_name
            shutil.copy2(src, dst)
            staged.append(dst)

    # Pre-stage compiled Site test harness so VsLive does not hot-open after startup
    # and trigger a patch reload on Aetherkin's entity patches.
    site_src = ROOT / "tests/live/Site"
    site_dst = mods_dir / "villagetestsite"
    shutil.rmtree(site_dst, ignore_errors=True)
    shutil.copytree(site_src, site_dst, ignore=shutil.ignore_patterns("*.cs"))
    dll = compiled(GAME_DIR, mods_dir.parent.parent / "build/villagetestsite", site_src, "villagetestsite", ("VintagestoryLib.dll",))
    shutil.copy2(dll, site_dst / dll.name)
    staged.append(site_dst)

    return staged


def client_cmd(s, text):
    replies = s.api("command", {"text": text, "wait_ms": 600})["replies"]
    return next((r["text"] for r in replies), "")


def main(simulation):
    began = time.monotonic()
    session = Session(simulation, [ROOT / "Villagers"])
    mods_dir = session.out / "data/Mods"
    staged = []
    ARTIFACT_DIR.mkdir(parents=True, exist_ok=True)

    # Clear any stale wildlife / villager state in reusable editor test world if needed
    for old_sub in ("wildlife", "residents", "actions", "days"):
        p = session.society / old_sub
        if p.exists():
            shutil.rmtree(p, ignore_errors=True)

    # If the persistent editor is currently running a game, settle stops it before staging mods.
    if session.desk and session.editor()["gameRunning"]:
        session.editor("stop", {})
        wait(lambda: not session.editor()["gameRunning"], 90, "editor game to stop before staging mods")

    try:
        staged = stage_ken_mods(mods_dir)
        print("Staged mods:", [p.name for p in staged], flush=True)
        with session as s:
            s.command("time set 12", "")
            s.command("time calendarspeedmul 0.2", "")

            # --- PART A: K-Menu Mods Page Auto-Detection, Hover Tooltip & Expandable Drop-Down ---
            assert "Opened mods." in client_cmd(s, ".testmods open"), "failed to open Mods tab"

            def mods_ready():
                raw = client_cmd(s, ".testmods state")
                if not raw.startswith("{"):
                    return None
                data = json.loads(raw)
                mods = {m["Id"]: m for m in (data.get("Mods") or [])}
                needed = {"aetherkin", "fangforge", "atlasphysics", "ropewerks", "bridgewerks"}
                if needed.issubset(mods.keys()):
                    return data, mods
                return None

            data, mods = wait(mods_ready, 25, "all five linked mods to appear on Mods tab")
            print("Mods detected:", list(mods.keys()), flush=True)
            for mid in ("aetherkin", "fangforge", "atlasphysics", "ropewerks", "bridgewerks"):
                m = mods[mid]
                assert m["Here"] and m["Works"], (mid, m)
                assert m.get("Interactions") and len(m["Interactions"]) >= 1, (mid, m)
            assert "prism wright" in mods["aetherkin"]["Trades"], mods["aetherkin"]
            assert mods["bridgewerks"]["Follows"] is False, mods["bridgewerks"]

            time.sleep(0.6)
            s.photo("mods-page-list")
            shutil.copy2(s.out / "mods-page-list.png", ARTIFACT_DIR / "mods-page-list.png")

            # --- PART B: Aetherkin Society Sim Creature Directives & Ecological Respawning ---
            s.command("testwildlife step", "Stepped")

            def wildlife_bootstrapped():
                st = json.loads(s.command("testwildlife status", "stats"))
                stats = st["stats"]
                if stats["EngineActive"] and stats["RespawnsCompleted"] >= 1 and len(st["entities"]) >= 1:
                    return st
                s.command("testwildlife step", "Stepped")
                time.sleep(1.0)
                return None

            w1 = wait(wildlife_bootstrapped, 45, "Society Sim to ecologically spawn and track Aetherkin creatures")
            print("Wildlife after spawn step 1:", w1, flush=True)

            # Second step binds the spawned creature into Society Sim lifecycle ("birth") and ensures active directive
            s.command("testwildlife step", "Stepped")

            def directive_and_birth_confirmed():
                st = json.loads(s.command("testwildlife status", "stats"))
                stats = st["stats"]
                directed = [e for e in st["entities"] if e["alive"] and e["directive"] and "(Society Sim)" in e["activity"]]
                if stats["SimBirths"] >= 1 and len(directed) >= 1:
                    return st, directed[0]
                s.command("testwildlife step", "Stepped")
                time.sleep(1.0)
                return None

            w2, sample_creature = wait(directive_and_birth_confirmed, 45, "Aetherkin creature Society Sim birth & active directive")
            print("Wildlife confirmed with directive:", w2, "sample:", sample_creature, flush=True)

            # Advance time 2 hours so existing directives expire and WildlifeClock.Step issues fresh Society Sim directives!
            s.command("time add 2", "")
            s.command("testwildlife step", "Stepped")
            wait(lambda: json.loads(s.command("testwildlife status", "stats"))["stats"]["DecisionsIssued"] >= 3, 25,
                 "WildlifeClock to issue follow-up Society Sim directives")

            # Re-open Mods tab briefly to capture hover & expanded drop-down with Live Status populated!
            assert "Opened mods." in client_cmd(s, ".testmods open")
            wait(lambda: json.loads(client_cmd(s, ".testmods state")).get("Mods") and
                 any(m["Id"] == "aetherkin" and (m.get("LiveStatus") or "").startswith("Society Sim ecology active")
                     for m in json.loads(client_cmd(s, ".testmods state"))["Mods"]),
                 20, "LiveStatus to refresh on Aetherkin row")

            hover_raw = client_cmd(s, ".testmods hover aetherkin")
            hover_info = json.loads(hover_raw)
            print("Hover card check:", hover_info["insideMouse"], "lines:", len(hover_info["text"].splitlines()), flush=True)
            assert "What Kin & Craft gains:" in hover_info["text"], hover_info
            assert "Live: Society Sim ecology active" in hover_info["text"], hover_info
            time.sleep(0.5)
            s.photo("mods-page-hover")
            shutil.copy2(s.out / "mods-page-hover.png", ARTIFACT_DIR / "mods-page-hover.png")
            client_cmd(s, ".testmods hoveroff aetherkin")

            assert "Expanded aetherkin" in client_cmd(s, ".testmods expand aetherkin")
            time.sleep(0.6)
            s.photo("mods-page-expanded")
            shutil.copy2(s.out / "mods-page-expanded.png", ARTIFACT_DIR / "mods-page-expanded.png")
            expanded_page = client_cmd(s, ".testpage")
            assert "Aetherkin " in expanded_page, expanded_page
            assert "after" in expanded_page, expanded_page
            assert "Clicked." in client_cmd(s, ".testpage after")
            wait(lambda: "Aetherkin " not in client_cmd(s, ".testpage") and any(
                name in client_cmd(s, ".testpage") for name in ("Atlas Core ", "BridgeWerks ", "Fang & Forge ", "RopeWerks ")
            ), 10, "expanded Mods tab '>' button to advance to page 2 without snapping back")
            assert "Clicked." in client_cmd(s, ".testpage before")
            wait(lambda: "Aetherkin " in client_cmd(s, ".testpage"), 10, "Mods tab '<' button to return cleanly to page 1")
            client_cmd(s, ".testpage close")

            # Photograph living Aetherkin creature guided by Society Sim
            s.command("gamemode spectator", "")
            cx, cy, cz = sample_creature["x"], sample_creature["y"], sample_creature["z"]
            s.aim((cx, cy + 0.6, cz), (cx + 6.5, cy + 3.2, cz + 6.5))
            time.sleep(0.6)
            s.photo("aetherkin-living")
            shutil.copy2(s.out / "aetherkin-living.png", ARTIFACT_DIR / "aetherkin-living.png")

            # Kill one living wild Aetherkin creature and verify Society Sim records death and respawns a replacement!
            kill_res = json.loads(s.command("testwildlife kill", "killedId"))
            killed_id = kill_res["killedId"]
            prior_ids = {e["id"] for e in w2["entities"]}
            prior_respawns = w2["stats"]["RespawnsCompleted"]
            print("Killed creature:", kill_res, "prior respawns:", prior_respawns, flush=True)

            s.command("testwildlife step", "Stepped")

            def respawned_after_death():
                st = json.loads(s.command("testwildlife status", "stats"))
                stats = st["stats"]
                new_alive = [e for e in st["entities"] if e["alive"] and e["id"] not in prior_ids]
                if stats["DeathsRecorded"] >= 1 and stats["SimDeaths"] >= 1 and stats["RespawnsCompleted"] > prior_respawns and new_alive:
                    return st, new_alive[0]
                s.command("testwildlife step", "Stepped")
                time.sleep(1.0)
                return None

            w3, newborn = wait(respawned_after_death, 45, "Society Sim to record creature death and respawn replacement")
            print("Wildlife after death + respawn:", w3, "newborn:", newborn, flush=True)

            log_text = (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")
            assert "[kinandcraft] Aetherkin Society Sim wildlife ecology active" in log_text
            assert "Society Sim ecological respawn:" in log_text

            s.healthy()
            s.stop()

        report = {
            "editor": session.facts,
            "world": session.world,
            "minutes": round((time.monotonic() - began) / 60, 2),
            "mods": {k: {fk: mods[k][fk] for fk in ("Name", "Version", "Here", "Works", "Follows", "Trades", "Interactions")} for k in mods},
            "wildlife_before_kill": w2,
            "killed": kill_res,
            "wildlife_after_respawn": w3,
            "newborn": newborn,
        }
        (session.out / "report_aetherkin_mods.json").write_text(json.dumps(report, indent=2), "utf-8")
        print("PASS Aetherkin + K-Menu Mods live verification complete in", report["minutes"], "min", flush=True)
    finally:
        for p in staged:
            try:
                if p.is_dir():
                    shutil.rmtree(p, ignore_errors=True)
                else:
                    p.unlink(missing_ok=True)
            except OSError:
                pass
        if session.desk and session.editor()["gameRunning"]:
            try:
                session.editor("stop", {})
            except Exception:
                pass


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    main(Path(sys.argv[1]).resolve())
