"""Build the vetted loader resource using the existing local official UE4SS copy."""
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
import hashlib
import json

root = Path(__file__).resolve().parent
base = root.parent / 'dumpster-gang-six-players'
api = root.parent / 'dumpster-gang-mod-api'
files = {}
bin_dir = 'RaccoonGame/Binaries/Win64/'
for name in ['dwmapi.dll', 'ue4ss/UE4SS.dll', 'ue4ss/LICENSE']:
    official = base / 'ue4ss-official' / name
    packaged = base / 'package' / bin_dir / name
    assert hashlib.sha256(official.read_bytes()).digest() == hashlib.sha256(packaged.read_bytes()).digest()
    files[bin_dir + name] = official
files[bin_dir + 'ue4ss/UE4SS-settings.ini'] = base / 'package' / bin_dir / 'ue4ss/UE4SS-settings.ini'
for name in ['BPModLoaderMod', 'BPML_GenericFunctions', 'shared']:
    folder = base / 'ue4ss-official' / 'ue4ss/Mods' / name
    for f in folder.rglob('*'):
        if f.is_file():
            files[bin_dir + 'ue4ss/Mods/' + f.relative_to(base / 'ue4ss-official' / 'ue4ss/Mods').as_posix()] = f
api_path = bin_dir + 'ue4ss/Mods/shared/DumpsterGangAPI/DumpsterGangAPI.lua'
files[api_path] = api / api_path
files[bin_dir + 'ue4ss/Mods/shared/DumpsterGangAPI/LICENSE'] = api / 'LICENSE'
(root / 'resources').mkdir(exist_ok=True)
script = (base / 'source/DumpsterGangSixPlayers/Scripts/main.lua').read_bytes()
assert hashlib.sha256(script).hexdigest() in (root / 'src/GameBuild.cs').read_text()
(root / 'resources/SixPlayers.lua').write_bytes(script)
with ZipFile(root / 'resources/loader.zip', 'w', ZIP_DEFLATED) as z:
    for name, path in sorted(files.items()):
        z.write(path, name)
with ZipFile(root / 'resources/api.zip', 'w', ZIP_DEFLATED) as z:
    z.write(api / api_path, api_path)
    z.write(api / 'LICENSE', bin_dir + 'ue4ss/Mods/shared/DumpsterGangAPI/LICENSE')
(root / 'resources/provenance.json').write_text(json.dumps({
    'six_players_sha256': hashlib.sha256(script).hexdigest(),
    'ue4ss_release': 'v4.0.0',
    'official_archive_sha256': '251ad0d1381a241750e036f5918cbf2b5d7ec58ebc608cb2dd09d459d0c81e45',
    'files': {n: hashlib.sha256(p.read_bytes()).hexdigest() for n, p in sorted(files.items())}
}, indent=2))
print('Prepared loader and API resources;', len(files), 'allowlisted files')
