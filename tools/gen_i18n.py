"""Génère src/PerfPilot.Core/Localization/{fr,en}.json et vérifie la cohérence des clés."""
import json, re, glob, os, sys
sys.path.insert(0, os.path.dirname(__file__))
from i18n_fr import FR
from i18n_en import EN
root = os.path.join(os.path.dirname(__file__), '..')
assert set(FR) == set(EN), (set(FR) ^ set(EN))
for k in FR:
    pf = sorted(set(re.findall(r'\{\d+\}', FR[k]))); pe = sorted(set(re.findall(r'\{\d+\}', EN[k])))
    assert pf == pe, (k, pf, pe)
out = os.path.join(root, 'src/PerfPilot.Core/Localization')
for name, d in (('fr', FR), ('en', EN)):
    with open(os.path.join(out, name + '.json'), 'w', encoding='utf-8') as f:
        json.dump(dict(sorted(d.items())), f, ensure_ascii=False, indent=2)
        f.write('\n')
print(len(FR), 'keys')
