"""#255. Makes the one file that a server or a player puts into their Mods folder.

    python scripts/package.py <folder with SocietySim.Cli.dll> [<game folder>]

It holds the mod, compiled, and the simulation that it was tested with. The result is in run/package.
"""
import hashlib
import json
import os
import subprocess
import sys
import tempfile
import zipfile
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MOD = ROOT / "Villagers"
# The runtime of the game also runs these. The .exe beside them would only work on Windows.
ENGINE = "SocietySim.Cli.dll", "SocietySim.dll", "SocietySim.Cli.deps.json", "SocietySim.Cli.runtimeconfig.json"
# What the game itself gives to a mod that it compiles. With anything more it could work here and nowhere else.
USES = ("VintagestoryAPI.dll", "Mods/VSSurvivalMod.dll", "Mods/VSEssentials.dll", "Mods/VSCreativeMod.dll",
        "Lib/Newtonsoft.Json.dll", "Lib/cairo-sharp.dll", "Lib/protobuf-net.dll")


def names(data, person=Path.home().name):
    """#268. What a compiled file says about the folders of this computer. Debug data can be packed inside of it."""
    parts = [data]
    at = data.find(b"MPDB")
    while at >= 0:
        try:
            parts.append(zlib.decompressobj(-15).decompress(data[at + 8:]))
        except zlib.error:
            pass  # These four letters by chance.
        at = data.find(b"MPDB", at + 4)
    # A path of Windows or Linux, in either way of writing text down.
    me, found = person.lower().encode(), set()
    for part in parts:
        for text in (part.lower(), part.lower().replace(b"\0", b"")):
            for word in (b"\\users\\", b"/users/", b"/home/", b"\\" + me + b"\\", b"/" + me + b"/"):
                at = text.find(word)
                if at >= 0:
                    found.add(bytes(c for c in text[max(0, at - 10):at + 40] if 31 < c < 127).decode())
    return sorted(found)


def compiled(game, folder, mod=MOD, name="kinandcraft", more=()):
    """The library of a mod, from its sources."""
    folder.mkdir(parents=True, exist_ok=True)
    project = folder / f"{name}.csproj"
    uses = ";".join(str(game / u) for u in (*USES, *more))
    project.write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultItems>false</EnableDefaultItems><LangVersion>latest</LangVersion>
    <NoWarn>CS0436;MSB3277</NoWarn><AssemblyName>{name}</AssemblyName><DebugType>embedded</DebugType><Deterministic>true</Deterministic>
    <PathMap>{mod}={mod.name},{folder}=build</PathMap><GenerateDependencyFile>false</GenerateDependencyFile></PropertyGroup>
  <ItemGroup><Compile Include="{mod}/**/*.cs" /><Reference Include="{uses}" Private="false" /></ItemGroup>
</Project>""", "utf-8")
    done = subprocess.run(["dotnet", "build", str(project), "-c", "Release", "-v", "quiet", "--nologo", "-o", str(folder / "out")],
                          capture_output=True, text=True)
    if done.returncode:
        raise SystemExit("\n".join(sorted({line for line in done.stdout.splitlines() if " error " in line})) or done.stdout)
    return folder / "out" / f"{name}.dll"


def package(engine, game, to=ROOT / "run/package"):
    missing = [name for name in ENGINE if not (engine / name).is_file()]
    if missing:
        raise SystemExit(f"{engine} has no {', '.join(missing)}.")
    info = json.loads((MOD / "modinfo.json").read_text("utf-8-sig"))
    to.mkdir(parents=True, exist_ok=True)
    target = to / f"{info['modid']}_{info['version']}.zip"
    with tempfile.TemporaryDirectory() as temp, zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as out:
        def add(path, name):
            # Without the time, so that the same content makes the same file.
            entry = zipfile.ZipInfo(name, (2020, 1, 1, 0, 0, 0))
            entry.compress_type, entry.external_attr = zipfile.ZIP_DEFLATED, 0o644 << 16
            data = path.read_bytes()
            if told := names(data):
                raise SystemExit(f"{path} names folders of this computer, and everybody would get it: {told}")
            out.writestr(entry, data)
        add(MOD / "modinfo.json", "modinfo.json")
        if (MOD / "modicon.png").is_file():
            add(MOD / "modicon.png", "modicon.png")
        add(ROOT / "LICENSE", "LICENSE.txt")
        add(ROOT / "NOTICE", "NOTICE.txt")
        add(compiled(game, Path(temp)), "kinandcraft.dll")
        for path in sorted((MOD / "assets").rglob("*")):
            if path.is_file():
                add(path, path.relative_to(MOD).as_posix())
        # The game loads no code from a folder with this name.
        for name in ENGINE:
            add(engine / name, "native/engine/" + name)
    return target


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        raise SystemExit(__doc__)
    made = package(Path(sys.argv[1]), Path(sys.argv[2]) if len(sys.argv) == 3 else Path(os.environ["APPDATA"]) / "Vintagestory")
    print(made, f"{made.stat().st_size / 1e6:.1f} MB", hashlib.sha256(made.read_bytes()).hexdigest())
