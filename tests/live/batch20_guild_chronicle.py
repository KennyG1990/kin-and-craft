"""Live VS Live Editor trial for Wave 11 (#815): Village Guild Commissions & Creature Chronicle Hooks.

    python -B tests/live/batch20_guild_chronicle.py run/sim-v61-rc2/engine
"""
import json
import re
import sys
import time

from chronicle import book, check, close, settle
from editor import ROOT, Session


def run_json_cmd(s, cmd, prefix):
    reply = s.command(cmd, prefix)
    assert prefix in reply, reply
    raw = reply.split(prefix, 1)[1].strip()
    return json.loads(raw)


def main(engine):
    trial = Session(engine, [ROOT / "Villagers", ROOT / "tests/live/Site", ROOT / "tests/live/ChronicleProbe"])
    if trial.desk or trial.out.exists() or not trial.world.startswith("vs-live-test-"):
        raise RuntimeError("Use a dedicated, idle VS Live copy with a fresh test world.")
    print(trial.world, flush=True)
    with trial as s:
        s.command("gamemode creative", "")
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        settle(s, 0)
        settle(s, 1)

        # Open once before sightings so "Since last reading" highlights the new guild/wildlife entries.
        book(s, present=2)
        close(s)

        # Push an Elder Sovereign Wyrm (apex) + Juvenile Canopy Stag (non-apex) sighting over the real EventBus.
        res = run_json_cmd(s, "testsite batch20_push_sighting", "Batch20 ")
        print("PUSH:", res, flush=True)
        assert res["sightings"] == 2, res
        assert res["commissions"] == 1, res
        assert res["cacheSteel"] >= 4, res
        assert res["boostBrass"] == 5, res
        assert res["boostSteel"] == 8, res
        assert res["boostSnare"] == 3, res
        assert "Guild board active" in res["fangStatus"], res

        # Verify Chronicle book packet + live rendered UI on History tab.
        book(s, present=2)
        inspected = check(s, "inspect", sightings=2, commissions=1)
        print("INSPECT:", inspected, flush=True)
        s.photo("guild-chronicle-history")
        check(s, "Number6", tab=5)
        s.photo("guild-chronicle-news")
        close(s)

        # Verify resting-mod isolation zeroes boosts and ignores new sightings while resting.
        rest = run_json_cmd(s, "testsite batch20_check_resting", "Batch20Rest ")
        print("REST:", rest, flush=True)
        assert rest["activeBrass"] == 5 and rest["activeSteel"] == 8, rest
        assert rest["restBrass"] == 2 and rest["restSteel"] == 4, rest
        assert rest["cacheWhileResting"] == 0, rest
        assert rest["ignoredWhileResting"] is True, rest
        assert rest["restoredBrass"] == 5 and rest["restoredSteel"] == 8, rest
        assert rest["cacheAfterRestore"] >= 5, rest

        # Save/reload persistence check.
        s.stop()
        s.play()
        time.sleep(1)
        book(s, present=2)
        reloaded = check(s, "inspect", sightings=2, commissions=1)
        print("RELOADED:", reloaded, flush=True)
        close(s)
        s.stop()

        # Verify server log hygiene.
        log_text = (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")
        bad_lines = [ln for ln in log_text.splitlines() if re.search(r"\[(Error|Fatal)\]", ln)]
        mod_warnings = [ln for ln in log_text.splitlines() if "[Warning]" in ln and ("kinandcraft" in ln.lower() or "villager" in ln.lower() or "chronicle" in ln.lower() or "guild" in ln.lower())]
        print(f"LOG ERRORS={len(bad_lines)} MOD_WARNINGS={len(mod_warnings)}", flush=True)
        if bad_lines:
            print("\n".join(bad_lines[:10]), flush=True)
        if mod_warnings:
            print("\n".join(mod_warnings[:10]), flush=True)
        assert len(bad_lines) == 0, bad_lines
        assert len(mod_warnings) == 0, mod_warnings

    print("PASS", trial.world, flush=True)


if __name__ == "__main__":
    main(sys.argv[1])
