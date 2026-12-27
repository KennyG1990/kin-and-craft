"""Exercise a marked date and cross the year boundary on the default nine-day VS calendar.

    python -B tests/live/chronicle_almanac.py run/local-01/engine

Use only the disposable Session in chronicle.py. No calendar changes in an existing world.
"""
from chronicle import book, check, close, settle


def exercise(s):
    book(s, people=-1)
    check(s, "Number1", date=-1)
    close(s)
    s.command("gamemode creative", "")
    s.command("time set 12", "1. May, Year 0")
    s.command("time calendarspeedmul 0.1", "")
    for n in range(6):
        settle(s, n)
    book(s, present=6, date=-1)
    check(s, "click 205 351", date=36, dated=6)
    s.photo("may")
    check(s, "click 696 412", page=1)
    check(s, "click 546 166", tab=1)
    check(s, "click 100 412", tab=0, page=1, date=36, dated=6)
    check(s, "Left", date=27, dated=0)
    check(s, "click 100 301", date=28, dated=0)
    check(s, "click 310 415", date=36, dated=6)  # skip straight to the next recorded day
    check(s, "Left", date=27)
    check(s, "click 685 111", date=36, dated=6)
    check(s, "Right", date=36)  # future months unavailable
    check(s, "click 180 410", tab=0, date=-1)
    close(s)

    # 36 + 73 = 109 (Jan 2, Year 1). Do not assume the residents stayed or made no other records.
    s.command("time add 73 days", "2. January, Year 1")
    book(s, False)
    check(s, "click 126 200", date=109)
    s.photo("january")
    check(s, "click 59 111")
    dec = check(s)["date"]
    assert 99 <= dec < 108
    s.photo("december")
    for month in range(10, 3, -1):
        picked = check(s, "Left")["date"]
        assert picked // 9 == month
        if month in (9, 6):
            s.photo("october" if month == 9 else "july")
    check(s, "click 60 302", date=36)
    check(s, "click 674 110", date=109)
    assert check(s, "click 91 418")["date"] < 109
    close(s)
    s.command("time add 35 days", "1. May, Year 1")
    book(s)
    check(s, "click 191 350", date=144)
    check(s, "click 581 413", date=36, dated=6)
    close(s)


if __name__ == "__main__":
    import sys
    from editor import ROOT, Session

    trial = Session(sys.argv[1], [ROOT / "Villagers", ROOT / "tests/live/Site", ROOT / "tests/live/ChronicleProbe"])
    if trial.desk or trial.out.exists() or not trial.world.startswith("vs-live-test-"):
        raise RuntimeError("Use a dedicated, idle VS Live copy with a fresh test world.")
    with trial as session:
        exercise(session)
        session.editor("open", {"mod": str(session.mods / "Villagers")})
        session.stop()
        session.play()
        book(session, date=-1)
        check(session, "click 201 352", date=144)
        check(session, "click 578 415", date=36, dated=6)
        session.photo("may-reopened")
        close(session)
        session.stop()
    print("PASS", trial.world)
