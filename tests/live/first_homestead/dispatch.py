"""Check the actual mod DLL inside a release ZIP. Requires dnfile and dncil.
This checks reachability through direct calls, not a live resident's decisions.
"""
import sys
from zipfile import ZipFile

import dnfile
from dncil.cil.body.reader import read_method_body_from_bytes

# Only pin edges relevant to the first home. Other duties can change independently.
REQUIRED = {
    "Resident.OnGameTick": ["Resident.AmbientTick"],
    "Resident.AmbientTick": ["Resident.AtTheGate", "Membership.FirstSupplies"],
    "Membership.FirstSupplies": ["Membership.FirstFood", "Membership.FirstTimber",
                                 "Membership.FirstReeds", "Membership.SuppliesCottage", "Membership.ProvideBoard"],
    "Membership.FirstReeds": ["Resident.PreviousReeds", "Membership.Fetchable", "Resident.StartReeds"],
    "Resident.StartReeds": ["ReedWork.Ticket", "Resident.StartAside"],
    "Resident.SideTick": ["Resident.TrySpecificSide", "Resident.RememberBasket"],
    "Resident.TrySpecificSide": ["Resident.ReedOrder", "Resident.Take", "Membership.WeaveHere"],
    "Membership.WeaveHere": ["ReedWork.Weave", "Membership.PlaceBasket"],
    "Resident.PutAway": ["Resident.KeepFirstReeds"],
    "Membership.FirstTimber": ["Resident.FellForHearth"],
    "Membership.FirstFood": ["Resident.StartFirstFood"],
    "Membership.AskBuilder": ["Membership.AskForHome"],
    "Membership.AskForHome": ["Membership.ThinkOfHome/3"],
    "Membership.WantRoofs": ["Membership.ThinkOfHome/3", "Membership.ThinkOfCottage"],
    "Membership.ThinkOfCottage": ["Membership.ThinkOfHome/7", "Membership.Cottages"],
    "Membership.ThinkOfHome/3": ["Membership.FirstStores", "Membership.ThinkOfHome/7", "Membership.Cottages"],
    "BasketOffer.StartServerSide": ["delegate:BasketOffer.Offer", "event:add_OnPlayerInteractEntity"],
    "BasketOffer.Offer": ["Membership.FirstBasket"],
    "Membership.FirstBasket": ["Membership.OreBasket", "Membership.SuppliesCottage",
                               "Membership.FirstStores", "ReedWork.Weave"],
}


def verify(data):
    pe = dnfile.dnPE(data=data, clr_lazy_load=True)
    try:
        tables = pe.net.mdtables
        names = {
            row.row_index: f"{kind.TypeName}.{row.row.Name}"
            for kind in tables.TypeDef if str(kind.TypeNamespace) == "VillageSample"
            for row in kind.MethodList
        }
        for index, name in names.items():
            if name == "Membership.ThinkOfHome":
                # Optional arguments still call the full overload in the DLL.
                args = tables.MethodDef.rows[index - 1].ParamList
                names[index] = name + "/" + str(sum(p.row.Sequence > 0 for p in args))
        missing = set(REQUIRED)
        for index, name in names.items():
            if name not in REQUIRED:
                continue
            method = tables.MethodDef.rows[index - 1]
            code = read_method_body_from_bytes(pe.get_data(method.Rva, 65536))
            calls = []
            for op in code.instructions:
                if op.opcode.name not in ("call", "callvirt", "ldftn"):
                    continue
                if op.operand.table == 6:
                    target = names.get(op.operand.rid, "")
                    calls.append("delegate:" + target if op.opcode.name == "ldftn" else target)
                elif op.operand.table == 10 and op.opcode.name in ("call", "callvirt"):
                    member = tables.MemberRef.rows[op.operand.rid - 1]
                    if str(member.Name).startswith("add_"):
                        calls.append("event:" + str(member.Name))
            expected = REQUIRED[name]
            if [target for target in calls if target in expected] == expected:
                missing.discard(name)
        if missing:
            raise ValueError("Missing or reordered first-house calls in " + ", ".join(sorted(missing)))
    finally:
        pe.close()


if __name__ == "__main__":
    with ZipFile(sys.argv[1]) as archive:
        verify(archive.read("kinandcraft.dll"))
    print("PASS first-house calls in the compiled package")
