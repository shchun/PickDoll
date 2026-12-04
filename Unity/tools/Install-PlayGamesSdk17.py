"""Install the pinned official Unity SDK package without executing an import or replacing local files."""
import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import tarfile

ROOT = Path(__file__).resolve().parents[1]
SHA256 = '1b0ecc5e2fd5437e1c26863f63367f5c983452afc4eeae8a1e5dcaa07b9e7518'
parser = argparse.ArgumentParser()
parser.add_argument('package', type=Path)
args = parser.parse_args()
assert hashlib.sha256(args.package.read_bytes()).hexdigest() == SHA256, 'Official package hash mismatch'
installed, skipped = [], []
with tarfile.open(args.package, 'r:gz') as archive:
    members = {member.name: member for member in archive.getmembers()}
    for name in sorted(members):
        if not name.endswith('/pathname'):
            continue
        guid = name.rsplit('/', 1)[0]
        text = archive.extractfile(members[name]).read().decode('utf-8-sig').strip()
        path = PurePosixPath(text)
        assert not path.is_absolute() and '..' not in path.parts
        assert str(path).startswith(('Assets/GooglePlayGames/', 'Assets/ExternalDependencyManager/', 'Assets/Plugins/Android/GooglePlayGamesManifest.androidlib')) or str(path) in ('Assets/GooglePlayGames', 'Assets/ExternalDependencyManager')
        # The official download includes an obsolete nested installer, not runtime code.
        if '/current-build' in str(path):
            skipped.append(str(path))
            continue
        destination = (ROOT / str(path)).resolve()
        assert destination.is_relative_to(ROOT.resolve())
        asset_member = members.get(guid + '/asset')
        meta_member = members.get(guid + '/asset.meta')
        if asset_member is None:
            destination.mkdir(parents=True, exist_ok=True)
        else:
            destination.parent.mkdir(parents=True, exist_ok=True)
            data = archive.extractfile(asset_member).read()
            if destination.exists():
                assert destination.read_bytes() == data, f'Refusing to replace local asset: {destination}'
            else:
                destination.write_bytes(data)
            installed.append(str(path))
        if meta_member is not None:
            meta = Path(str(destination) + '.meta')
            data = archive.extractfile(meta_member).read()
            if meta.exists():
                assert meta.read_bytes() == data, f'Refusing to replace local metadata: {meta}'
            else:
                meta.write_bytes(data)
manifest = ROOT / 'Builds/Week17/SDK/import-manifest.json'
manifest.write_text(json.dumps({'release': 'v2.3.0', 'sha256': SHA256, 'installed': installed, 'skipped': skipped}, indent=2) + '\n', encoding='utf-8')
print('Imported', len(installed), 'official files; skipped nested installer:', len(skipped))
