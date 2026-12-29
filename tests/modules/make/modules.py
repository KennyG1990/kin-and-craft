"""Writes one JSON file per module from the short notes in notes/. See README.md for the notes."""
import glob, json, math, os, re
import walls

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '../../../Villagers/assets/kinandcraft/config/villagermodules')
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
    '□': 'hatch', '▒': 'earth', '▓': 'turf', '≡': 'parapet',
    '⇓': 'bellows south', '⇑': 'bellows north', '⇒': 'bellows east', '⇐': 'bellows west', '▪': 'coal', '◦': 'clay', '▫': 'sand',
    '†': 'stand', '▧': 'hide', '╤': 'logs north',
    '═': 'axle south', '│': 'spindle', '╬': 'gear south', '✳': 'sail south'}
EDGES = {'fence': '.', 'stone': '%', 'glass': 'g', 'wall': '#', 'rock': '█'}
FRONTS = {'c': (1, 0), 'd': (-1, 0), 'e': (0, 1), 'n': (0, -1), '$': (0, 1), '!': (0, 1), '+': (0, 1), '`': (0, -1)}
COUNT = set('bed chest anvil forge firepit oven bloomery mold quern pit table chair barrel crate vessel books shelf rack '
            'hay henbox trough manger soil tilth'.split())
ORDER = ('name category title good styles storey sides spans covered keeps edge connects level over carries underfoot room empty trades holds roof signs '
         'ports ground floor levels above').split()


DOORS = 'D[{}'
DRAWN = 'barn glasshouse spiral tower hearth basement tunnel maze secret outpost antechamber'.split()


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


def cap(words):
    """A roof that a module draws itself: cap hip 2-8,1-5 3, or cap gable north 2-8,1-5 3 #. It begins on that level, and # fills its ends.
    cap steep north 2-8,1-5 3 #: of straw, two blocks up for each one in."""
    # cap glass east 0-14,0-6 3: a gable of panes in steps, closed at its ends. cap pane 0-8,0-4 2: it rises to the north. cap dome 0-10,0-10 3 g: a round one.
    # cap skirt 0-8,0-8 3 2: the lowest two rows of a hip, around a wall that goes on.
    shape = words.pop(0); ridge = words.pop(0) if shape in ('gable', 'steep', 'glass') else ''
    (x0, x1), (z0, z1) = (map(int, t.split('-')) for t in words.pop(0).split(','))
    y = int(words.pop(0)); end = words.pop(0) if words else ''
    out = {}
    if shape == 'dome':
        r = (x1 - x0) / 2; near = lambda x, z: math.hypot(x - x0 - r, z - z0 - r) <= r + .3
        ring = {(x, z): 0 for x in range(x0, x1 + 1) for z in range(z0, z1 + 1) if near(x, z)}; k = 0
        while any(v == k for v in ring.values()):
            inner = [c for c, v in ring.items() if v == k and all(ring.get((c[0] + a, c[1] + b), -1) >= k for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)))]
            ring.update((c, k + 1) for c in inner); k += 1
        top = [round(math.sqrt(r * r - (r - n) ** 2)) if n < r else round(r) for n in range(k + 1)]
        for (x, z), n in ring.items():
            for h in range(top[max(n - 1, 0)], top[n] + 1):
                out.setdefault(y + h, []).append(f'{end or "g"}@{x},{z}')
        return out
    for x in range(x0, x1 + 1):
        for z in range(z0, z1 + 1):
            west, east, north, south = x - x0, x1 - x, z - z0, z1 - z
            if shape in ('glass', 'pane'):
                rise = south if shape == 'pane' else min(west, east) if ridge == 'north' else min(north, south)
                last = west == 0 or east == 0 if shape == 'pane' or ridge == 'east' else north == 0 or south == 0
                for h in range(0 if last else max(rise - 1, 0), rise + 1):
                    out.setdefault(y + h, []).append(f'g@{x},{z}')
                continue
            if shape == 'steep':
                rise = min(west, east) if ridge == 'north' else min(north, south)
                last = north == 0 or south == 0 if ridge == 'north' else west == 0 or east == 0
                for h in range(rise * 2) if end and last else ():
                    out.setdefault(y + h, []).append(f'{end}@{x},{z}')
                for h in (0, 1, 2):
                    out.setdefault(y + rise * 2 + h, []).append(f'ψ@{x},{z}')
                continue
            if shape == 'gable':
                a, b = (west, east) if ridge == 'north' else (north, south)
                rise = min(a, b)
                sign = ('║' if ridge == 'north' else '═') if a == b else ('⇒⇐' if ridge == 'north' else '⇓⇑')[a > b]
                if end and (north == 0 or south == 0 if ridge == 'north' else west == 0 or east == 0):
                    for h in range(rise):
                        out.setdefault(y + h, []).append(f'{end}@{x},{z}')
            else:
                rise = min(west, east, north, south)
                if shape == 'skirt' and rise >= int(end):
                    continue
                low = ''.join(n for n, v in zip('wens', (west, east, north, south)) if v == rise)
                sign = {'w': '⇒', 'e': '⇐', 'n': '⇓', 's': '⇑', 'wn': '◤', 'en': '◥', 'es': '◢', 'ws': '◣', 'we': '║', 'ns': '═'}.get(low)
                if not sign:  # The end of a ridge, or the top.
                    sign = '◆' if low == 'wens' or len(low) == 3 else '?'
            out.setdefault(y + rise, []).append(f'{sign}@{x},{z}')
    return out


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
        start = re.fullmatch(r'map(-?\d+|floor|above|ground)?(?:-(\d+))?', line.strip())
        if start:
            now = start[1] or '0'
            now = int(now) if now.lstrip('-').isdigit() else now
            rows = []
            for y in range(now, int(start[2]) + 1) if start[2] else [now]:  # map2-5 is the same on these levels.
                maps[y] = rows
        elif not line.strip():
            now = None
        elif now is not None:
            rows.append(line.rstrip().replace('°', ' '))  # A row where nothing of the building stands on the ground.
        else:
            key, _, value = line.partition(' ')
            if key in ('good', 'underfoot', 'room', 'sides', 'edge', 'connects'):
                m[key] = value
            elif key in ('carries', 'spans', 'covered'):
                m[key] = True
            elif key == 'inner':
                extra['inner'] = True
            elif key in ('over', 'level', 'empty'):
                m[key] = int(value)
            elif key in ('trades', 'keeps'):
                m[key] = value.split()
            elif key == 'roof':
                m[key] = roof(value)
            elif key == 'cap':
                for y, items in cap(value.split()).items():
                    extra.setdefault(y, []).extend(items); high = max(high, y + 1)
                m['covered'] = True
            elif key == 'ports':
                m[key] = dict((t.strip() for t in p.split('=')) for p in value.split(';'))
            elif key == 'high':
                high = int(value)
            elif re.fullmatch(r'y\d+-\d+', key):
                first, last = map(int, key[1:].split('-'))
                for y in range(first, last + 1):
                    extra.setdefault(y, []).extend(value.split())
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
    # Bridges, ways, pens and fields, every yard of a farm, and what is new since #569 and has no roof from the library: only what is drawn.
    bare = 'spans' in m or m['category'] in ('way', 'pen', 'field') or m['category'] in DRAWN and (m.get('sides') == 'yard' or 'covered' in m)
    walls = [re.sub('[^ ]', '.', r) for r in plan] if bare else shell(maps[m.get('level', 0)], edge)
    walls = [walls] * high
    lost = [y for y in [*maps, *extra] if isinstance(y, int) and y >= high]
    if lost:
        what = f'{name}: level {max(lost)} is drawn, but high is {high}, so it is left out.'
        if name != 'bedroom-wing':  # Known, and changing it would change houses.
            raise SystemExit(what)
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
    seen, usual = set(), dict(SIGNS)
    for file in sorted(glob.glob(HERE + '/notes/*.txt')):
        head, *notes = re.split(r'^@@', open(file, encoding='utf-8').read(), flags=re.M)
        # A file can begin with signs of its own: sign λ logs north. They hold for this file only, because another one may use the same sign for something else.
        SIGNS.clear(); SIGNS.update(usual); SIGNS.update((l.split(' ', 2)[1:] for l in head.split('\n') if l.startswith('sign ')))
        for note in notes:
            m = make(note)
            if m['name'] in seen:
                raise SystemExit('There are two modules ' + m['name'])
            seen.add(m['name'])
            folder = f"{OUT}/modules/{m['category']}"
            os.makedirs(folder, exist_ok=True)
            text, path = dump(m), f"{folder}/{m['name']}.json"
            if not os.path.exists(path) or open(path, encoding='utf-8').read() != text:
                open(path, 'w', encoding='utf-8', newline='\n').write(text)
    SIGNS.clear(); SIGNS.update(usual)
    seen.update(walls.main(OUT, dump))  # The kits of walls have notes of their own, in walls/.
    files = [os.path.basename(f)[:-5] for f in glob.glob(OUT + '/modules/*/*.json')]
    if twice := sorted({n for n in files if files.count(n) > 1}):
        raise SystemExit('There are two modules ' + ', '.join(twice))
    print(len(seen), 'modules')


if __name__ == '__main__':
    main()
