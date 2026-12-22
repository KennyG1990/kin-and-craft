"""Native agreement widgets in a fresh isolated Oak fixture. No OS input or inference."""
import json
import re
import sys
import time
from in_game_smith import h, world, home, guard, command, photo, tool, read, aim, save
from in_game_overnight import clock
import chat
from dialogue import command as client

def expect(text,fragment):
    result=client(text)
    print(text,result,flush=True)
    assert any(fragment in line for line in result),result

def case(name,duty,review,point,button):
    guard()
    key=name.lower()
    assert not h.api("entities?code=villagersample:resident-"+key)["server"]
    entity=tool("vs_spawn_entity",code="villagersample:resident-"+key,
                x=512000.5+point[0],y=4.1,z=512000.5+point[1])
    time.sleep(1)
    person=read(key)[0]
    assert person["id"]==entity["id"] and person["watched"]["village:name"]==name
    aim((512052.5,3.75,512034.5),(512051.5,4,512032.5))
    if duty=="smith": command("villagepact found Oak","Founded Oak.")
    command("villagepact bed","Selected bed")
    previous={v["Grant"] for v in clock()["People"].values()} if (home/"residents").exists() else set()
    if duty in ("smith","home"):
        command(f"villagepact offer {person['id']} mill","cannot take that duty",True)
    expect(".villagechat "+name,"Opening local conversation")
    expect(".checktalk terms","pressed terms True")
    expect(".checktalk confirm","disabled confirm")
    photo(key+"-terms")
    if duty=="home":
        expect(".checktalk work","disabled work")
    if duty in ("home","garden"):
        expect(".checktalk day","disabled day")
    expect(".checktalk "+button,"pressed "+button+" True")
    time.sleep(2)
    expect(".checktalk termsstate","review=True joined=False")
    expect(".checktalk reviewed",review)
    command("villagepact roster","population 0")
    photo(key+"-review")
    expect(".checktalk confirm","pressed confirm True")
    time.sleep(2)
    expect(".checktalk termsstate","review=False joined=True")
    expect(".checktalk confirm","disabled confirm")
    photo(key+"-accepted")
    expect(".checktalk leave","pressed leave True")
    command("villagepact roster",person["watched"]["village:identity"][:8]+" "+duty)
    granted,=set(v["Grant"] for v in clock()["People"].values())-previous
    assert re.fullmatch("[a-f0-9]{32}",granted)
    command("villagepact confirm "+granted,"Joined previously.")
    if duty=="smith":
        import in_game_overnight as overnight
        save("bera",person)
        overnight.run("overnight")
        overnight.verify("overnight")
        return
    command("villagepact end "+granted,"Rights withdrawn.")
    command("villagepact confirm "+granted,"Closed receipt")
    command("villagepact roster","population 0")
    save(key+"-checked",dict(id=person["id"],button=button,duty=duty,ticket=granted))
    guard()

def run():
    guard()
    expect(".villageai","Player2 off.")
    chat.PROBE=chat.PROBE.replace('or "work" or "confirm"', 'or "work" or "day" or "confirm"').replace(
        'if (test == "termsstate")',
        'if (test == "reviewed") return TextCommandResult.Success(c.GetDynamicText("termsText").Text);\n        if (test == "termsstate")')
    chat.join()
    guard()
    command("time set 20","")
    command("time calendarspeedmul 0.01","")
    case("Bera","smith","Smithing in exchange for lodging. Full 24-hour",(50,30),"day")

def other_roles():
    import in_game_smith as smith
    smith.continuing="resumed"
    guard()
    assert read("bera")[0]["watched"]["village:orders"]=="2"
    grant,=clock()["People"].values()
    command("villagepact end "+grant["Grant"],"Rights withdrawn.")
    for row in (("Nell","garden","Gardening in exchange for lodging.",(49,30),"work"),
                ("Orin","mill","Milling in exchange for lodging.",(48,30),"work"),
                ("Aldo","home","Housing only. No work.",(51,31),"home")):
        case(*row)
    expect(".villageai","Player2 off.")
    assert not h.api("failures")["failures"]
    print("PASS native offer, review, authorization, release and stale replay for four profiles")

if __name__=="__main__":
    assert __debug__ and re.fullmatch("smith23-[a-z0-9]+",sys.argv[1]) and home.name==sys.argv[1]
    world.select("run/paired/"+sys.argv[1])
    if sys.argv[2:]==["others"]: other_roles()
    else: run()
