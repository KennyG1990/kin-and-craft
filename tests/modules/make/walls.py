"""Draws the pieces of the wall kits from the short notes in walls/. See walls/README.md for the notes.

Every piece is a module like all others: modules/walls/<name>.json. Every kit also gets kits/<name>.json, which says what each piece is for.
"""
import glob, json, os, re

HERE = os.path.dirname(os.path.abspath(__file__))
WAYS = ['north', 'east', 'south', 'west']
# What every kit may draw without a word. A kit adds its own with "sign". The side is the one of a wall whose outside is in the north.
SIGNS = {
    'P': 'palisade', '%': 'stone', '#': 'wall', 'I': 'post', '=': 'floor', '_': 'deck', 'f': 'fence', '≡': 'parapet', 'O': 'cobble', '▒': 'earth',
    'T': 'logs east', 't': 'logs north', '>': 'stairs east', '<': 'stairs west', '^': 'stairs north', 'V': 'stairs south',
    '{': 'door south', '}': 'door north', '+': 'grate', '~': 'ledge', 'n': 'corbel north', 's': 'corbel south', 'e': 'corbel east', 'w': 'corbel west',
    '→': 'sconce east', '←': 'sconce west', '↓': 'sconce south', '↑': 'sconce north', 'o': 'window', '-': 'coping', "'": 'boards', ':': 'stonefloor'}
STANDS = {'palisade', 'stone', 'wall', 'post', 'cobble', 'earth', 'logs', 'boards', 'grate'}
KINDS = 'straight up1 up2 corner-out corner-in tower corner-tower lookout gate postern stairs brook river end stub narrow-gate'.split()
SPARE = [c for c in 'ABCDEFGHJKLMNQRSUWXYZabcdghijklmpqruvxyz&*/?;@$!ÀÁÂÃÄÅÆÇÈÉÊËÌÍÎÏÐÑÒÓÔÕÖØÙÚÛÜÝÞßàáâãäåæçèéêëìíîïðñòóôõöøùúûüýþÿĀāĂăĄąĆćĈĉĊċČčĎďĐđĒēĔĕĖėĘęĚě'
         if c not in SIGNS]


def turned(side, quarters):
    return WAYS[(WAYS.index(side) + quarters) % 4] if side else ''


def span(text):
    a, _, b = text.partition('-')
    return range(int(a), int(b or a) + 1)


def corner(a, b):
    """The edge between two slopes is named after the one of them that comes first clockwise."""
    return a if turned(a, 1) == b else b


class Kit:
    def __init__(self, head):
        self.name, self.title, self.style = (t.strip() for t in head.split('|'))
        self.good = self.needs = ''
        self.walk, self.lane, self.foot = 3, 1, 'stone'
        self.line, self.columns, self.narrow = 0, {}, {}  # Which letter of a slice is the line, and how the wall looks where it is one block wide.
        self.signs, self.slices, self.pieces = dict(SIGNS), {}, []


class Piece:
    def __init__(self, kit, head):
        self.kit = kit
        self.name, self.title, self.kind = (t.strip() for t in head.split('|'))
        if self.kind not in KINDS:
            raise SystemExit(f'{self.name} is for "{self.kind}", and no kit needs that')
        self.good, self.cells, self.plan, self.ports, self.needs, self.at, self.row = '', {}, set(), {}, {}, 0, None

    def set(self, x, y, z, sign, quarters=0):
        """One sign. A dot leaves the cell as it is, and a comma empties it. Both belong to the piece."""
        if sign == ' ':
            return
        self.plan.add((x, z))
        if sign == '.':
            return
        if sign == ',':
            self.cells.pop((x, y, z), None)
            return
        if sign not in self.kit.signs:
            raise SystemExit(f'{self.name}: what is "{sign}"?')
        role, _, side = self.kit.signs[sign].partition(' ')
        self.cells[x, y, z] = (role, turned(side, quarters))

    def part(self, x, y, z, role, side=''):
        self.plan.add((x, z))
        self.cells[x, y, z] = (role, side)

    def run(self, words):
        """Slices one beside the other: [east|south|north x,z] a b c+1. Where the second leg of a corner goes, the slices turn with it."""
        way, x, z = 'east', 0, self.at
        if words[0] in WAYS:
            way = words[0]
            x, z = (int(n) for n in words[1].split(','))
            words = words[2:]
        quarters = {'east': 0, 'south': 1, 'north': 3}[way]
        for i, word in enumerate(words):
            name, _, up = word.partition('+')
            rows, up = self.kit.slices[name], int(up or 0)
            high = len(rows)
            for y in range(high + up):
                row = rows[high - 1 - max(0, y - up)]
                for r, sign in enumerate(row):
                    if y < up and self.kit.signs.get(sign, '. ').split(' ')[0].split('.')[0] not in STANDS:
                        sign = '.' if sign != ' ' else ' '
                    at = {'east': (x + i, z + r), 'south': (x - r, z + i), 'north': (x + r, z - i)}[way]
                    self.set(at[0], y, at[1], sign, quarters)

    def round(self, xs, zs, cut):
        """The cells of a rectangle without its corners. Cut 0 is the whole rectangle."""
        return {(x, z) for x in xs for z in zs if min(x - xs[0], xs[-1] - x) + min(z - zs[0], zs[-1] - z) >= cut}

    def ring(self, ys, xs, zs, sign, cut=0, inside='', odd=-1):
        """The edge of such a shape, and what fills it. Odd 1 or 0 leaves out every second cell, for merlons."""
        cells = self.round(xs, zs, cut)
        for x, z in cells:
            edge = any((x + a, z + b) not in cells for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)))
            for y in ys:
                if edge and (odd < 0 or (x + z) % 2 == odd):
                    self.set(x, y, z, sign)
                elif not edge and inside:
                    self.set(x, y, z, inside)

    def hip(self, y, xs, zs, levels=99, cut=0, base=0):
        """A roof that slopes to every side. Cut takes so much off its corners, which makes a cone. Levels: only so many rows, from row base on."""
        cells = self.round(xs, zs, cut)
        low = {(x, z): min(x - xs[0], xs[-1] - x, z - zs[0], zs[-1] - z, *([min(x - xs[0], xs[-1] - x) + min(z - zs[0], zs[-1] - z) - cut] if cut else [])) for x, z in cells}
        for (x, z), k in low.items():
            if not base <= k < base + levels:
                continue
            # The sides where it goes on higher up.
            down = [w for w, (a, b) in zip(WAYS, ((0, -1), (1, 0), (0, 1), (-1, 0))) if low.get((x + a, z + b), -1) < k]
            up = [turned(w, 2) for w in down]
            if len(up) == 1:
                self.part(x, y + k - base, z, 'roof', up[0])
            elif len(up) == 2 and turned(up[0], 2) != up[1]:
                self.part(x, y + k - base, z, 'hip', corner(*up))
            elif len(up) in (2, 3):  # Along the top, or at one end of it.
                self.part(x, y + k - base, z, 'ridge', 'north' if 'east' in up and 'west' in up else 'east')
            elif len(up) == 4:
                self.part(x, y + k - base, z, 'tip')
            else:
                raise SystemExit(f'{self.name}: no block of a roof fits at {x},{z}, row {k}')

    def gable(self, y, xs, zs, ridge, wall=''):
        """A roof with two slopes. Wall is the sign that closes its ends, one cell further in."""
        across, along = (zs, xs) if ridge == 'east' else (xs, zs)
        u0, u1 = across[0], across[-1]
        for u in across:
            for v in along:
                low = min(u - u0, u1 - u)
                x, z = (v, u) if ridge == 'east' else (u, v)
                first = u - u0 < u1 - u
                if (u1 - u0) % 2 == 0 and (u - u0) * 2 == u1 - u0:
                    self.part(x, y + low, z, 'ridge', ridge)
                else:
                    self.part(x, y + low, z, 'roof', ('south' if first else 'north') if ridge == 'east' else ('east' if first else 'west'))
                if wall and v in (along[1], along[-2]):
                    for k in range(low):
                        self.set(x, y + k, z, wall)

    def json(self):
        kit = self.kit
        x0, z0 = min(x for x, _ in self.plan), min(z for _, z in self.plan)
        if (x0, z0) != (0, 0):
            raise SystemExit(f'{self.name} begins at {x0},{z0} and not at 0,0')
        wide, deep = max(x for x, _ in self.plan) + 1, max(z for _, z in self.plan) + 1
        high = max(y for _, y, _ in self.cells) + 1
        halves, ports = set(), {}
        for (x, y, z), (role, _) in self.cells.items():
            if role == 'door':
                halves.add((x, y + 1, z))
        for mark, (side, y, xs, zs) in self.ports.items():
            for x in xs:
                for z in zs:
                    ports[x, y, z] = mark
        clash = [c for c in list(halves) + list(ports) if c in self.cells]
        if clash:
            raise SystemExit(f'{self.name} has {self.cells[clash[0]]} at {clash[0]}, in a door or port')
        named, spare = {}, iter(SPARE)
        for sign, what in kit.signs.items():
            named.setdefault(what, sign)
        used = {}

        def letter(role, side):
            what = f'{role} {side}'.strip()
            if what not in named or named[what] in used and used[named[what]] != what:
                named[what] = next(c for c in spare if c not in kit.signs)
            used[named[what]] = what
            return named[what]
        order = sorted({v for v in self.cells.values()})
        letters = {v: letter(*v) for v in order}

        def level(y):
            return [''.join(' ' if (x, z) not in self.plan else str(ports[x, y, z]) if (x, y, z) in ports else '"' if (x, y, z) in halves else
                            letters[self.cells[x, y, z]] if (x, y, z) in self.cells else '.' for x in range(wide)) for z in range(deep)]
        m = dict(name=self.name, category='walls', title=self.title, good=self.good or kit.good, styles=[kit.style], storey='ground', sides='yard', holds={r: n for r in ('firepit', 'chest', 'bed') if (n := sum(v[0] == r for v in self.cells.values()))},
                 signs={s: w for s, w in sorted(used.items())}, ports={k: f'walk {v[0]}' for k, v in self.ports.items()})
        if self.needs:
            m['ground'] = [''.join(self.needs.get((x, z), '.') for x in range(-1, wide + 1)) for z in range(-1, deep + 1)]
        if any(y == -1 for _, y, _ in self.cells):
            m['floor'] = level(-1)
        m['levels'] = [level(y) for y in range(high)]
        return m


def read(text):
    kit, piece, now = None, None, None
    for line in text.split('\n') + ['']:
        if now is not None:
            if line.strip():
                now.append(line.rstrip())
                continue
            finish(kit, piece, what, now)
            now = None
            continue
        if not line.strip() or line.startswith('--'):
            continue
        key, _, value = line.strip().partition(' ')
        words = value.split()
        if key == 'kit':
            kit = Kit(value)
        elif key.startswith('@@'):
            piece = Piece(kit, line[2:])
            kit.pieces.append(piece)
        elif key == 'good':
            setattr(piece or kit, 'good', value)
        elif piece is None and key == 'needs':
            kit.needs = value
        elif key in ('walk', 'lane', 'line'):
            setattr(kit, key, int(value))
        elif key == 'column':  # column a % *# F | m: from the ground up, a star at the block that repeats, and what stands on top.
            up, _, crown = value[1:].partition('|')
            kit.columns[value[0]] = dict(up=up.split(), **(dict(crown=crown.split()) if crown.split() else {}))
        elif key == 'narrow':
            kit.narrow = dict(w.split('=') for w in words)
        elif key == 'row':  # The line of a piece without ports, when it is not where the slices have it.
            piece.row = int(value)
        elif key == 'foot':
            kit.foot = value
        elif key == 'sign':
            for one in value.split(';'):
                sign, what = one.strip()[0], one.strip()[1:].strip()
                kit.signs[sign] = what
        elif key == 'slice':
            what, now = ('slice', value), []
        elif key == 'at':
            piece.at = int(value)
        elif key == 'run':
            piece.run(words)
        elif key == 'map':
            what, now = ('map', words), []
        elif re.fullmatch(r'y-?\d+(-\d+)?', key):
            ys = [-1] if key == 'y-1' else span(key[1:])
            for word in words:
                xs, zs = (span(t) for t in word[2:].split(','))
                for y in ys:
                    for x in xs:
                        for z in zs:
                            piece.set(x, y, z, word[0])
        elif key == 'level':  # Where the ground has to be level: the way through a gate.
            for word in words:
                xs, zs = word.split(',')
                xs, zs = (range(int(t.rsplit(':', 1)[0]), int(t.rsplit(':', 1)[-1]) + 1) for t in (xs, zs))
                for x in xs:
                    for z in zs:
                        piece.needs[x, z] = 'l'
        elif key == 'hip':
            more = dict((w.partition('=')[0], int(w.partition('=')[2])) for w in words[2:])
            xs, zs = (span(t) for t in words[1].split(','))
            piece.hip(int(words[0][1:]), xs, zs, **more)
        elif key == 'ring':
            more = dict((w.partition('=')[0], w.partition('=')[2]) for w in words[3:])
            xs, zs = (span(t) for t in words[1].split(','))
            piece.ring(span(words[0][1:]), xs, zs, words[2], int(more.get('cut', 0)), more.get('inside', ''), int(more.get('odd', -1)))
        elif key == 'gable':
            xs, zs = (span(t) for t in words[1].split(','))
            piece.gable(int(words[0][1:]), xs, zs, words[2], *words[3:])
        elif key == 'ports':
            for one in value.split(';'):
                mark, side, y, at = one.split()
                xs, zs = (span(t) for t in at.split(','))
                piece.ports[mark] = (side, int(y[1:]), xs, zs)
        else:
            raise SystemExit(f'{(piece or kit).name}: what is "{key}"?')
    return kit


def finish(kit, piece, what, rows):
    if what[0] == 'slice':
        kit.slices[what[1]] = rows
        return
    ys, x0, z0 = [], 0, 0
    for word in what[1]:
        if word[0] == 'y':
            ys += [-1] if word == 'y-1' else span(word[1:])
        else:
            x0, z0 = (int(n) for n in word.split(','))
    for y in ys:
        for z, row in enumerate(rows):
            for x, sign in enumerate(row):
                piece.set(x0 + x, y, z0 + z, sign)


BY_HAND = '-draw-gate.json'  # The draw gate of a kit stands before the other gates in the list.


def main(out, dump):
    """Writes the pieces and the kits. Gives back the names of the pieces."""
    names = []

    def write(path, text):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        if not os.path.exists(path) or open(path, encoding='utf-8').read() != text:
            open(path, 'w', encoding='utf-8', newline='\n').write(text)
    kept = set()
    for file in sorted(glob.glob(HERE + '/walls/*.txt')):
        kit = read(open(file, encoding='utf-8').read())
        for p in kit.pieces:
            path = f'{out}/modules/walls/{p.name}.json'
            kept.add(os.path.normpath(path))
            write(path, dump(p.json()))
            names.append(p.name)
        pieces = {k: [p.name for p in kit.pieces if p.kind == k] for k in KINDS}
        by_hand = sorted({n.split('-')[0] + BY_HAND[:-5] for n in pieces['gate']})
        pieces['gate'] = [n for n in by_hand if os.path.exists(f'{out}/modules/walls/{n}.json')] + pieces['gate']
        lines = [f'  "{k}": {json.dumps(v, ensure_ascii=False)}' for k, v in dict(name=kit.name, title=kit.title, good=kit.good, needs=kit.needs, style=kit.style, walk=kit.walk, lane=kit.lane, foot=kit.foot).items()]
        columns = {k: {part: [('*' if w[0] == '*' and len(w) > 1 else '') + kit.signs[w[-1]] for w in blocks] for part, blocks in c.items()} for k, c in kit.columns.items()}
        rows = {p.name: p.at + kit.line if p.row is None else p.row for p in kit.pieces if p.kind in ('stub', 'narrow-gate')}
        if rows:
            lines.append('  "rows": ' + json.dumps(rows))
        if kit.narrow:
            lines.append('  "narrow": {\n    "columns": {\n' + ',\n'.join(f'      "{k}": {json.dumps(v)}' for k, v in columns.items()) + '\n    },\n    ' + ', '.join(f'"{k}": "{v}"' for k, v in kit.narrow.items()) + '\n  }')
        lines.append('  "pieces": {\n' + ',\n'.join(f'    "{k}": {json.dumps(v)}' for k, v in pieces.items() if v) + '\n  }')
        path = f'{out}/kits/{kit.name}.json'
        kept.add(os.path.normpath(path))
        write(path, '{\n' + ',\n'.join(lines) + '\n}\n')
    # A piece that nobody draws any more goes. The draw gates have no note, because somebody wrote them by hand (#635).
    for old in glob.glob(out + '/modules/walls/*.json') + glob.glob(out + '/kits/*.json'):
        if os.path.normpath(old) not in kept and not old.endswith(BY_HAND):
            os.remove(old)
    return names
