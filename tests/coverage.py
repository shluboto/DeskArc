# Prints how many lines the tests reach per file, and fails below the limits.
#   coverage.py win.xml mac.json per-file all "win files" "mac files"
import json, os, sys
import xml.etree.ElementTree as ET

windows_xml = sys.argv[1]
mac_json = sys.argv[2]
want = float(sys.argv[3])
all_want = float(sys.argv[4])
win = sys.argv[5].split()
mac = sys.argv[6].split()

# per file: line number -> how often the tests ran it
counts = {}
for method in ET.parse(windows_xml).iter('method'):
    name = os.path.basename(method.get('filename') or '')
    for statement in method.iter('statement'):
        file_counts = counts.setdefault(name, {})
        line = int(statement.get('line'))
        file_counts[line] = max(file_counts.get(line, 0), int(statement.get('counter')))

rows = []
for name in win:
    file_counts = counts.get(name + '.cs', {})
    rows.append((
        'src/' + name + '.cs',
        sum(1 for count in file_counts.values() if count),
        len(file_counts),
        [line for line in sorted(file_counts) if not file_counts[line]],
    ))

for entry in json.load(open(mac_json))['data'][0]['files']:
    summary = entry['summary']['lines']
    name = 'mac/' + os.path.basename(entry['filename'])
    rows.append((name, summary['covered'], summary['count'], []))

assert len(rows) == len(win) + len(mac), rows

low = 0
print('\nLines reached by the tests')
for name, hit, total, missed in rows:
    percent = 100.0 * hit / total if total else 0
    low += percent < want
    print('  %-22s %5.1f %%  %4d of %4d  %s%s' % (
        name,
        percent,
        hit,
        total,
        'BELOW %d %%' % want if percent < want else '',
        '  not: ' + ' '.join(map(str, missed)) if missed else '',
    ))

hit = sum(row[1] for row in rows)
total = sum(row[2] for row in rows)
together = 100.0 * hit / total
print('  %-22s %5.1f %%  %4d of %4d  %s' % (
    'together',
    together,
    hit,
    total,
    'BELOW %d %%' % all_want if together < all_want else '',
))

sys.exit(1 if low or together < all_want else 0)
