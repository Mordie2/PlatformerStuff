"""Standalone exporter. Run from the Unity project root with Python 3.9+."""
import gzip
import io
import json
import re
import tarfile
import tempfile
from pathlib import Path

ROOT = Path("Packages/com.treeclimb.runtime")
POLICY = json.loads(Path(__file__).with_name("inventory.json").read_text())
SCENE = "Runtime/Scenes/TreeClimb.unity"
DEFAULT = "Runtime/Configuration/Audio/DefaultAudioProfile.asset"
DENY = re.compile(
    rb"AgentExperiment|AgentSoundDesign|Tools[/\\]SoundSourcing|Scripts[/\\]Playtesting|"
    rb"PerformanceMonitor|FPSCounter|ClimbGhost|PatternDebugOverlay|BalanceLab|ClimbSimulationRunner|"
    rb"5a41a26266f320047a1bdf55bfa74639|BEGIN [A-Z ]*PRIVATE KEY|gh[pousr]_[A-Za-z0-9]{30,}|"
    rb"(?:password|api[_-]?key|access[_-]?token)\s*[:=]\s*['" + b'"' + rb"]?\S{6,}", re.I)


def require(ok, message):
    if not ok:
        raise ValueError(message)


def validate(files):
    expected = set(POLICY["files"])
    for name in POLICY["files"]:
        expected.add(name + ".meta")
        for parent in Path(name).parents:
            if parent.name and not parent.name.endswith("~"):
                expected.add(parent.as_posix() + ".meta")
    require(expected == files.keys(), f"Unexpected or missing package paths: {expected ^ files.keys()}")
    info = json.loads(files["package.json"])
    require(info["name"] == ROOT.name, "Wrong package name")
    require(re.fullmatch(r"(?:0|[1-9]\d*)(?:\.(?:0|[1-9]\d*)){2}", info["version"]), "Use release SemVer")
    require(info["dependencies"] == {
        "com.unity.2d.sprite": "1.0.0", "com.unity.ugui": "2.0.0",
        "com.unity.inputsystem": "1.20.0", "com.unity.render-pipelines.universal": "17.3.0"
    }, "Review package dependency changes")
    guids = dict(POLICY["unity"])
    for name, data in files.items():
        if name.endswith(".meta"):
            guid = re.search(rb"^guid: ([0-9a-f]{32})", data, re.M)[1].decode()
            require(guid not in guids, "Duplicate GUID in " + name)
            guids[guid] = name[:-5]
    scripts = 0
    for name, data in files.items():
        if name.endswith((".png", ".ttf")):
            require(data.startswith((b"\x89PNG\r\n\x1a\n", b"\x00\x01\x00\x00")), "Unexpected binary " + name)
            continue
        data.decode("utf-8-sig")
        require(not DENY.search(data), "Restricted content in " + name)
        # Friend assembly grants confer access in the source project without linking those assemblies.
        clean = re.sub(rb'^\[assembly: InternalsVisibleTo\("TreeClimb\.Development(?:\.Editor)?"\)\]\r?$',
                       b"", data, flags=re.M) if name == "Runtime/AssemblyInfo.cs" else data
        require(b"TreeClimb.Development" not in clean and b"Assembly-CSharp::" not in data, "Assembly leak " + name)
        if name.endswith((".prefab", ".unity", ".asset", ".mat", ".mixer", ".meta")):
            for guid in re.findall(rb"fileID: -?\d+,\s*guid: ([a-f0-9]{32})", data):
                path = guids.get(guid.decode())
                require(path and (name.startswith("Samples~/") or not path.startswith("Samples~/")),
                        f"Unresolved or external GUID {guid} in {name}")
            for ref in re.findall(rb"^  m_Script: (.+)", data, re.M):
                guid = re.search(rb"guid: ([a-f0-9]{32})", ref)
                require(guid and guids[guid[1].decode()].endswith(".cs"), "Missing script in " + name)
                scripts += 1
    require(guids.get("c739cb5857566014eb71fe2e2f094abc") == SCENE, "Wrong scene GUID")
    require(guids.get("723f31a28f48adb47a3c400cb762eb6a") == DEFAULT, "Wrong default audio GUID")
    require(re.findall(rb"^  audioProfile: .*guid: (\w+)", files[SCENE], re.M) ==
            [b"723f31a28f48adb47a3c400cb762eb6a"], "Unexpected scene audio")
    for profile in (DEFAULT, "Samples~/EditableProfiles/EditableAudioProfile.asset"):
        refs = set(re.findall(rb"guid: ([0-9a-f]{32})", files[profile]))
        require(refs == {b"69d9f4422def5814fa84f050c3d6be8f", b"26ef814656acf054fbf9c2d39d4b993c"},
                "Unexpected audio dependency or missing mixer in " + profile)
    for name in re.findall(rb"m_MethodName: (\w+)", files[SCENE]):
        require(b"public void " + name + b"()" in files["Runtime/Scripts/Core/GameManager.cs"],
                "Missing event target " + name.decode())
    for name in ("TreeClimb.Runtime", "TreeClimb.Runtime.Editor"):
        folder = "Editor/" if name.endswith(".Editor") else "Runtime/"
        assembly = json.loads(files[folder + name + ".asmdef"])
        allowed = {"UnityEngine.UI", "Unity.InputSystem", "Unity.RenderPipelines.Universal.Runtime",
                   "Unity.RenderPipelines.Core.Runtime", "TreeClimb.Runtime"}
        require(assembly["name"] == name and set(assembly["references"]) <= allowed, "Unexpected assembly")
        require(assembly.get("includePlatforms", []) == (["Editor"] if folder == "Editor/" else []),
                "Check assembly platform restrictions")
    require(files[SCENE].count(b"m_TargetAssemblyTypeName: TreeClimb.GameManager, TreeClimb.Runtime") == 12,
            "Check scene event bindings")
    return info["version"], scripts


def build():
    files = {}
    for path in sorted(ROOT.rglob("*")):
        require(not path.is_symlink(), "Unexpected link " + str(path))
        if path.is_file():
            files[path.relative_to(ROOT).as_posix()] = path.read_bytes()
    version, scripts = validate(files)
    destination = Path("Builds/Packages") / f"{ROOT.name}-{version}.tgz"
    destination.parent.mkdir(exist_ok=True, parents=True)
    with tempfile.TemporaryDirectory(dir=destination.parent) as temp:
        target = Path(temp) / destination.name
        with gzip.GzipFile(target, "wb", mtime=0) as compressed:
            with tarfile.open(fileobj=compressed, mode="w", format=tarfile.USTAR_FORMAT) as archive:
                for name, data in files.items():
                    entry = tarfile.TarInfo("package/" + name)
                    entry.size = len(data)
                    archive.addfile(entry, io.BytesIO(data))
        actual = {}
        with tarfile.open(target, "r:gz") as archive:
            for entry in archive:
                name = entry.name.removeprefix("package/")
                require(entry.isfile() and entry.name == "package/" + name and name in files and name not in actual,
                        "Unsafe or duplicate tar entry " + entry.name)
                actual[name] = archive.extractfile(entry).read()
        require(actual == files, "Archive differs from source")
        validate(actual)
        target.replace(destination)
    print(f"{destination}: {len(actual)} files, {scripts} script references, {destination.stat().st_size} bytes")


if __name__ == "__main__":
    build()
