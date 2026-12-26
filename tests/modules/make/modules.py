"""Writes one JSON file per module from the short notes in notes/. See README.md for the notes."""
import glob, json, os, re

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '../../../Villagers/assets/villagersample/config/villagermodules')
SHARED = json.load(open(OUT + '/shared.json', encoding='utf-8'))['signs']
# Signs for furniture that has a front. A module gets only those that it uses.
SIGNS = {
    'c': 'chest east', 'd': 'chest west', 'e': 'chest south', 'n': 'chest north',
    'b': 'bed south', 'q': 'bed north', 'i': 'bed east', 'z': 'bed west',
    '^': 'stairs north', '>': 'stairs east', '<': 'stairs west', 'V': 'stairs south',
    'S': 'shelf south', 'N': 'shelf north', 'E': 'shelf east', 'W': 'shelf west',
    'L': 'lamp south', 'M': 'lamp north', 'J': 'lamp east', 'Z': 'lamp west',
    'R': 'rack south', '&': 'rack north', '(': 'rack east', ')': 'rack west',
    'D': 'door east', '[': 'door west', '{': 'door south', '}': 'door north',
    '$': 'oven south', '!': 'bloomery south', '+': 'altar south', '`': 'altar north',
    '~': 'trough east', '-': 'trough north', ':': 'sign south', '@': 'chandelier', 'u': 'cloth', 'T': 'logs east',
    ',': 'lantern', '|': 'biggate south', '?': 'biggate north', '=': 'floor', '*': 'skep south', ';': 'churn south',
    '/': 'press north', "'": 'boards', '→': 'sconce east', '←': 'sconce west', '↓': 'sconce south', '↑': 'sconce north',
    '█': 'rock', '¤': 'shaft', '╨': 'ladder north', '╥': 'ladder south', '╞': 'ladder east', '╡': 'ladder west',
    '□': 'hatch', '▒': 'earth', '▓': 'turf', '≡': 'parapet'}
EDGES = {'fence': '.', 'stone': '%', 'glass': 'g', 'wall': '#', 'rock': '█'}
FRONTS = {'c': (1, 0), 'd': (-1, 0), 'e': (0, 1), 'n': (0, -1), '$': (0, 1), '!': (0, 1), '+': (0, 1), '`': (0, -1)}
COUNT = set('bed chest anvil forge firepit oven bloomery mold quern pit table chair barrel crate vessel books shelf rack '
            'hay henbox trough soil'.split())
ORDER = ('name category title good styles storey sides edge connects level over carries underfoot room empty trades holds roof signs '
         'ports ground floor levels above').split()


DOORS = 'D[{}'


def shell(plan, edge):
    """The walls of a plan, for the rows above it that the notes do not draw."""
    high, wide = len(plan), len(plan[0])

    def inside(x, z):
        return 0 <= x < wide and 0 <= z < high and plan[z][x] != ' '

    def upper(x, z, c):
        if c == ' ':
            return ' '
        if any(not inside(x + dx, z + dz) for dx in (-1, 0, 1) for dz in (-1, 0, 1)):
            return c if c in '#%gICP█' else edge if c.isdigit() else '.'
        return '█' if c == '█' and edge == '█' else '.'
    return [''.join(upper(x, z, c) for x, c in enumerate(r)) for z, r in enumerate(plan)]


def put(name, plan, items):
    """Puts single signs into a map: L@2,1 or x@1-3,4-5."""
    rows = [list(r) for r in plan]
    for item in items:
        xs, zs = ([int(n) for n in t.split('-')] for t in item[2:].split(','))
        if zs[-1] >= len(rows) or xs[-1] >= len(rows[0]):
            raise SystemExit(f'{name}: {item} is outside the map')
        for z in range(zs[0], zs[-1] + 1):
            for x in range(xs[0], xs[-1] + 1):
                rows[z][x] = item[0]
    return [''.join(r) for r in rows]


def roof(text):
    parts = []
    for one in text.split(';'):
        words = one.split()
        part = dict(shape=words.pop(0))
        if part['shape'] in ('gable', 'lean-to'):
            part['ridge'] = words.pop(0)
        part['width'] = int(words.pop(0))
        for w in words:
            key, _, value = w.partition('=')
            part[key] = value if key == 'of' else [int(n) for n in value.split(',')]
        parts.append(part)
    return parts[0] if len(parts) == 1 else parts


def dump(module):
    """Maps stay readable: one row on a line."""
    def row(r):
        return json.dumps(r, ensure_ascii=False)
    lines = []
    for key, value in module.items():
        if key in ('floor', 'above', 'ground'):
            lines.append(f'  "{key}": [\n' + ',\n'.join('    ' + row(r) for r in value) + '\n  ]')
        elif key == 'levels':
            lines.append('  "levels": [\n' + ',\n'.join('    [' + ',\n     '.join(map(row, l)) + ']' for l in value) + '\n  ]')
        else:
            lines.append(f'  "{key}": ' + row(value))
    return '{\n' + ',\n'.join(lines) + '\n}\n'


def read(note):
    """One note, from its head line to the next one."""
    head, *lines = note.split('\n')
    path, title, styles, storey = (t.strip() for t in head.split('|'))
    category, name = path.split('/')
    m = dict(name=name, category=category, title=title, styles=styles.split(), storey=storey)
    maps, extra, high, now = {}, {}, 3, None
    for line in lines:
        start = re.fullmatch(r'map(-?\d+|floor|above|ground)?', line.strip())
        if start:
            now = start[1] or '0'
            now = int(now) if now.lstrip('-').isdigit() else now
            maps[now] = []
        elif not line.strip():
            now = None
        elif now is not None:
            maps[now].append(line.rstrip())
        else:
            key, _, value = line.partition(' ')
            if key in ('good', 'underfoot', 'room', 'sides', 'edge', 'connects'):
                m[key] = value
            elif key == 'carries':
                m[key] = True
            elif key == 'inner':
                extra['inner'] = True
            elif key in ('over', 'level', 'empty'):
                m[key] = int(value)
            elif key == 'trades':
                m[key] = value.split()
            elif key == 'roof':
                m[key] = roof(value)
            elif key == 'ports':
                m[key] = dict((t.strip() for t in p.split('=')) for p in value.split(';'))
            elif key == 'high':
                high = int(value)
            elif re.fullmatch(r'y\d+|floor|above', key):
                extra.setdefault(int(key[1:]) if key[0] == 'y' else key, []).extend(value.split())
            else:
                raise SystemExit(f'{name}: what is "{key}"?')
    return m, maps, extra, high


def make(note):
    m, maps, extra, high = read(note)
    name = m['name']
    wide = max(len(r) for r in maps[0])
    maps = {k: [r.ljust(wide + 2, '.') if k == 'ground' else r.ljust(wide) for r in v] for k, v in maps.items()}
    edge = EDGES.get(m.get('edge'), '.' if m.get('sides') == 'yard' else '#')
    plan = maps[0]
    walls = shell(maps[m.get('level', 0)], edge)
    walls = [walls] * high
    if extra.pop('inner', False):
        # Walls between the rooms of a module, and the doors in them.
        def rise(y, x, z, c):
            sign = maps.get(y // 4 * 4, plan)[z][x]  # A storey has the walls of its own map.
            y %= 4
            return c if c != '.' else sign if sign in '#%' else '"' if sign in DOORS and y == 1 else '#' if sign in DOORS and y > 1 else c
        walls = [[''.join(rise(y, x, z, c) for x, c in enumerate(r)) for z, r in enumerate(w)] for y, w in enumerate(walls)]
    m['levels'] = levels = [put(name, maps.get(y, walls[y]), extra.get(y, [])) for y in range(high)]
    for key in ('floor', 'above'):
        if key in maps or key in extra:
            blank = [''.join(' ' if key == 'above' or c == ' ' else '.' for c in r) for r in plan]
            m[key] = put(name, maps.get(key, blank), extra.get(key, []))
    if 'ground' in maps:
        m['ground'] = maps['ground']
    for y, level in enumerate(levels):
        for z, r in enumerate(level):
            for x, c in enumerate(r):
                dx, dz = FRONTS.get(c, (0, 0))
                if c in FRONTS and level[z + dz][x + dx] not in '.ryl':
                    print(f'  {name}: the front of {c} at {x},{y},{z} is {level[z + dz][x + dx]}')
    drawn = levels + [m.get('floor', [])]
    used = {c for l in drawn + [m.get('above', [])] for r in l for c in r}
    m['signs'] = {c: SIGNS[c] for c in sorted(used) if c in SIGNS and SHARED.get(c) != SIGNS[c]}
    m['holds'] = {}
    for c in (c for l in drawn for r in l for c in r):
        role = (m['signs'].get(c) or SHARED.get(c) or '').split(' ')[0]
        if role in COUNT:
            m['holds'][role] = m['holds'].get(role, 0) + 1
    return {k: m[k] for k in ORDER if k in m and m[k] not in ({}, None)}


def main():
    seen = set()
    for file in sorted(glob.glob(HERE + '/notes/*.txt')):
        for note in re.split(r'^@@', open(file, encoding='utf-8').read(), flags=re.M)[1:]:
            m = make(note)
            if m['name'] in seen:
                raise SystemExit('There are two modules ' + m['name'])
            seen.add(m['name'])
            folder = f"{OUT}/modules/{m['category']}"
            os.makedirs(folder, exist_ok=True)
            text, path = dump(m), f"{folder}/{m['name']}.json"
            if not os.path.exists(path) or open(path, encoding='utf-8').read() != text:
                open(path, 'w', encoding='utf-8', newline='\n').write(text)
    print(len(seen), 'modules')


if __name__ == '__main__':
    main()
