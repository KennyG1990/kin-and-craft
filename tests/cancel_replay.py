"""Challenge the exact host request against copies of both engine checkpoints."""
import json
import os
from pathlib import Path
import shutil
import subprocess
from tempfile import TemporaryDirectory


def replay(journal):
    home = Path(os.environ["VILLAGE_SOCIETY_HOME"]).resolve(strict=True)
    assert __debug__ and home.parent==Path(__file__).resolve().parents[1]/"run"
    row = json.loads(journal.read_bytes())
    req = row["request"]
    assert journal.resolve()==home/"actions"/row["world"]/(row["context"]+"-"+req["evidenceId"]+".json")
    assert row["Progress"]==row["Ticks"]==0 and row["Settled"] and row["HandEmpty"] and row["OutputEmpty"]
    assert row["Count"]==1 and row["Material"]=="game:grain-spelt" and req["tick"]<row["Due"]
    actor = {"actorId":req["actorId"]}
    order = ("orderStatus",{"orderId":req["orderId"]})
    status = ("autonomyStatus",actor)
    energy = ("behaviorStatus",dict(**actor,targetId="pause"))
    def run(snapshot,*requests):
        with TemporaryDirectory() as tmp:
            slot = Path(tmp)/"trial.sim"
            shutil.copyfile(journal.with_suffix(snapshot),slot)
            cfg = Path(tmp)/"behavior.json"
            shutil.copyfile(journal.with_name("behavior-v1.json"),cfg)
            env = dict(os.environ,SOCIETYSIM_ALLOW_METERED_PLAYER2="0")
            for key in ("OPENROUTER_API_KEY","PLAYER2_API_KEY"):
                env.pop(key,None)
            result = subprocess.run([home/"engine/SocietySim.Cli.exe","connect",cfg,slot],env=env,
                input="".join(json.dumps(dict(id=i,op=op,data=data))+"\n" for i,(op,data) in enumerate(requests,1)),
                timeout=15,encoding="utf-8",capture_output=True,check=True,cwd=tmp)
            hello,*replies = map(json.loads,result.stdout.splitlines())
            assert hello["ready"] and hello["world"]==row["world"]
            assert [r["id"] for r in replies]==list(range(1,len(requests)+1))
            return replies
    changes = [dict(actorId="npc/other"),dict(identity=req["identity"]+1),dict(assignment=req["assignment"]+1),
               dict(sessionId="foreign"),dict(token="other"),dict(evidenceId=""),dict(unconsumed=False),
               dict(authority="other"),dict(work=req["work"]|dict(quantity=2))]
    cancel = ("cancelOperation",req)
    bad = [("cancelOperation",req|change) for change in changes]
    before = run(".before",status,order,energy,*bad,status,order,cancel,order,energy)
    assert all(not r["ok"] for r in before[3:-5])
    assert [r["result"] for r in before[:2]]==[r["result"] for r in before[-5:-3]]
    state = before[0]["result"]
    assert state["actor"]["step"]["token"]==req["token"] and state["tick"]==req["tick"]
    assert before[1]["result"]["pending"]["operation"]=="grind"
    late = run(".before",("advanceAutonomy",dict(batch=state["batch"]+1,until=row["Due"],budget=32)),
               ("cancelOperation",req|dict(tick=row["Due"])))
    assert late[0]["result"]["caughtUp"] and not late[1]["ok"]
    after = run(".after",order,cancel,cancel,order,energy,("cancelOperation",req|dict(evidenceId="other")))
    assert after[1]["result"]==after[2]["result"]==before[-3]["result"]
    assert after[1]["result"]["kind"]=="cancelled" and not after[-1]["ok"]
    view = after[0]["result"]
    assert view==after[3]["result"]==before[-2]["result"] and not view.get("pending")
    assert view["blocker"]=="interrupted" and view["condition"]=="grind"
    for r in (before[2],before[-1],after[4]):
        assert next(n["level"] for n in r["result"]["levels"] if n["needId"]=="energy")==row["Energy"]
    print("PASS original pending step, nine invalid requests, deadline, restored cancellation and replay")
    return row
