# Prints how many lines the tests reach per file, and fails below the limits.
#   coverage.py win.xml mac.json per-file all "win files" "mac files"
import json, os, sys
import xml.etree.ElementTree as ET

xml, js = sys.argv[1], sys.argv[2]
want, all_want = float(sys.argv[3]), float(sys.argv[4])
win, mac = sys.argv[5].split(), sys.argv[6].split()

lines = {}
for m in ET.parse(xml).iter('method'):
    name = os.path.basename(m.get('filename') or '')
    for s in m.iter('statement'):
        d = lines.setdefault(name, {})
        n = int(s.get('line'))
        d[n] = max(d.get(n, 0), int(s.get('counter')))

rows = []
for f in win:
    d = lines.get(f + '.cs', {})
    rows.append((
        'src/' + f + '.cs',
        sum(1 for v in d.values() if v),
        len(d),
        [n for n in sorted(d) if not d[n]],
    ))
for f in json.load(open(js))['data'][0]['files']:
    l = f['summary']['lines']
    rows.append(('mac/' + os.path.basename(f['filename']), l['covered'], l['count'], []))
assert len(rows) == len(win) + len(mac), rows

low = 0
print('\nLines reached by the tests')
for name, hit, all_, missed in rows:
    p = 100.0 * hit / all_ if all_ else 0
    low += p < want
    print('  %-22s %5.1f %%  %4d of %4d  %s%s' % (
        name,
        p,
        hit,
        all_,
        'BELOW %d %%' % want if p < want else '',
        '  not: ' + ' '.join(map(str, missed)) if missed else '',
    ))

h, a = sum(r[1] for r in rows), sum(r[2] for r in rows)
together = 100.0 * h / a
print('  %-22s %5.1f %%  %4d of %4d  %s' % (
    'together', together, h, a, 'BELOW %d %%' % all_want if together < all_want else ''))
sys.exit(1 if low or together < all_want else 0)
