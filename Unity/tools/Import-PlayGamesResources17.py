"""Import public Play Console IDs, never credentials. Run before opening Unity."""
import argparse
import re
from pathlib import Path
import xml.etree.ElementTree as ET

parser = argparse.ArgumentParser()
parser.add_argument('xml', type=Path)
args = parser.parse_args()
root = Path(__file__).resolve().parents[1]
items = {e.attrib['name']: (e.text or '').strip() for e in ET.parse(args.xml).getroot().findall('string')}
assert set(items) == {'app_id', 'package_name', 'achievement', 'achievement_2', 'achievement_3'}
assert items['package_name'] == 'com.precipi.pickdoll'
assert items['app_id'].isdigit() and int(items['app_id']) > 0
assert all(re.fullmatch(r'[A-Za-z0-9_-]{1,64}', items[k]) for k in ('achievement', 'achievement_2', 'achievement_3'))
assert len({items[k] for k in ('achievement', 'achievement_2', 'achievement_3')}) == 3
config = root / 'Assets/PickDoll/Resources/GameServicesConfiguration.asset'
body = config.read_text(encoding='utf-8')
for field, key in [('applicationId', 'app_id'), ('achievement10', 'achievement'), ('achievement20', 'achievement_2'), ('achievement50', 'achievement_3')]:
    body, count = re.subn(rf'^  {field}:.*$', f'  {field}: {items[key]}', body, flags=re.M)
    assert count == 1, field
config.write_text(body, encoding='utf-8')
template = (root / 'Assets/GooglePlayGames/com.google.play.games/Editor/template-Constants.txt').read_text(encoding='utf-8')
constants = '\n'.join(f'    public const string {k} = "{items[k]}";' for k in ('app_id', 'package_name', 'achievement', 'achievement_2', 'achievement_3'))
generated = template.replace('__NameSpaceStart__', 'namespace PickDoll\n{').replace('__NameSpaceEnd__', '}').replace('__Class__', 'PlayGamesIds').replace('__Constant_Properties__', constants)
(root / 'Assets/PickDoll/Scripts/Runtime/PlayGamesIds.cs').write_text(generated, encoding='utf-8')
(root / 'Assets/PickDoll/Scripts/Editor/PlayGamesIds.xml').write_bytes(args.xml.read_bytes())
print('PUBLIC_IDS_IMPORTED: app/package + achievement->10, achievement_2->20, achievement_3->50')
