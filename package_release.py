"""Package only the app, authored source, required resources and license notices."""
from pathlib import Path
import hashlib
import json
from zipfile import ZipFile, ZIP_DEFLATED

ROOT = Path(__file__).resolve().parent
DIST = ROOT / 'dist'
VERSION = '0.2.2'
exe = DIST / ('v' + VERSION) / 'DumpsterGang-ModManager.exe'
assert exe.is_file(), 'Run build.ps1 first'
licenses = ROOT / 'licenses'
licenses.mkdir(exist_ok=True)
with ZipFile(ROOT / 'resources/loader.zip') as z:
    (licenses / 'UE4SS-MIT.txt').write_bytes(z.read('RaccoonGame/Binaries/Win64/ue4ss/LICENSE'))
    (licenses / 'DumpsterGangAPI-MIT.txt').write_bytes(z.read('RaccoonGame/Binaries/Win64/ue4ss/Mods/shared/DumpsterGangAPI/LICENSE'))
release = {exe.name: exe, 'README.md': ROOT / 'README.md', 'COMPATIBILITY.md': ROOT / 'COMPATIBILITY.md', 'LICENSE': ROOT / 'LICENSE'}
release.update({'licenses/' + p.name: p for p in licenses.iterdir() if p.is_file()})
source = {p.name: p for p in [ROOT / n for n in ['README.md', 'COMPATIBILITY.md', 'LICENSE', 'NEXUS-PAGE.txt', 'build.ps1', 'prepare_resources.py', 'package_release.py', '.gitignore']]}
for folder in ['src', 'resources', 'licenses']:
    source.update({p.relative_to(ROOT).as_posix(): p for p in (ROOT / folder).rglob('*') if p.is_file()})
source['tests/Tests.cs'] = ROOT / 'tests/Tests.cs'
source['tests/CompatibilityTests.cs'] = ROOT / 'tests/CompatibilityTests.cs'
source.update({p.relative_to(ROOT).as_posix(): p for p in (ROOT / 'tests/fixtures').glob('SixPlayers-v*.lua')})
for suffix, files in [('', release), ('-source', source)]:
    target = DIST / f'DumpsterGang-ModManager-v{VERSION}{suffix}.zip'
    hashes = '\n'.join(f'{hashlib.sha256(path.read_bytes()).hexdigest()}  {name}' for name, path in sorted(files.items())) + '\n'
    with ZipFile(target, 'w', ZIP_DEFLATED) as z:
        for name, path in sorted(files.items()):
            z.write(path, name)
        z.writestr('SHA256SUMS.txt', hashes)
    with ZipFile(target) as z:
        assert z.testzip() is None
        assert not any('runtime/' in n or 'RaccoonGame-Win64-Shipping.exe' in n for n in z.namelist())
    print(f'{target.name}: {target.stat().st_size:,} bytes')
artifacts = [DIST / f'DumpsterGang-ModManager-v{VERSION}.zip', exe, DIST / f'DumpsterGang-ModManager-v{VERSION}-source.zip']
for algo in (hashlib.sha256, hashlib.md5):
    sums = ''.join(f'{algo(p.read_bytes()).hexdigest()}  {p.relative_to(DIST).as_posix()}\n' for p in artifacts)
    (DIST / f'{algo().name.upper()}SUMS-v{VERSION}.txt').write_text(sums)
    if algo == hashlib.sha256:
        (DIST / 'SHA256SUMS.txt').write_text(sums)
    print(sums.strip())
