"""Draws the buildings and modules that `modules --pictures file.json` wrote, with the shapes and textures of the installed game.

python draw.py file.json folder [part of a name ...]     needs Pillow and numpy
Every building gets one picture: the outside from two corners, and every storey cut open.
"""
import json, math, os, sys, glob
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from PIL import Image, ImageDraw, ImageFont

GAME = os.environ.get('VINTAGE_STORY') or os.path.join(os.environ['APPDATA'], 'Vintagestory')
A, B, C = 16, 8, 20                       # Pixels to the side, down and up for one block.
VIEW = np.array([.6124, .5, .6124])       # Towards the eye, from the south-east and above.
FACES = {'north': (0, 0, -1), 'south': (0, 0, 1), 'east': (1, 0, 0), 'west': (-1, 0, 0), 'up': (0, 1, 0), 'down': (0, -1, 0)}
WALLS = {'wall', 'window', 'stone', 'glass', 'post', 'chimney', 'door'}
SOLID = {'wall', 'stone', 'floor', 'woodfloor', 'stonefloor', 'flatroof', 'earth', 'turf', 'rock', 'cobble'}
FLOORS = {'floor', 'woodfloor', 'stonefloor', 'deck'}
ROOFS = {'roof', 'ridge', 'valley', 'hip', 'tip'}
STEP = {'north': (0, -1), 'south': (0, 1), 'east': (1, 0), 'west': (-1, 0)}
TURN = {'north': 0, 'west': 90, 'south': 180, 'east': 270}
_textures, _sprites, DATA = {}, {}, None


def texture(t):
    """One texture as an array, with what lies over it."""
    key = json.dumps(t, sort_keys=True)
    if key in _textures:
        return _textures[key]
    def load(name):
        name = name.replace('game:', '')
        for d in ('survival', 'game'):
            base = os.path.join(GAME, 'assets', d, 'textures', name)
            found = sorted(glob.glob(base + '.png')) if '*' not in name else sorted(glob.glob(base + '.png'), key=lambda f: (len(f), f))
            if found:
                im = Image.open(found[0]).convert('RGBA')
                if 'grasscoverage' in name or 'tallgrass' in name:  # Grey in the files, green in the game.
                    a = np.asarray(im).astype(np.float32)
                    a[..., :3] = np.clip(a[..., :3].mean(-1, keepdims=True) / 150 * np.array(GRASS), 0, 255)
                    im = Image.fromarray(a.astype(np.uint8))
                return im
    im = load(t['base']) if t and 'base' in t else None
    if im is None:
        im = Image.new('RGBA', (32, 32), (150, 130, 105, 255))
    for o in (t or {}).get('overlays') or []:
        o = load(o)
        if o:
            im = Image.alpha_composite(im, o.resize(im.size))
    for o in (t or {}).get('blendedOverlays') or []:
        o = load(o['base'])
        if o:
            im = Image.alpha_composite(im, o.resize(im.size))
    if (t or {}).get('rotation'):
        im = im.rotate(t['rotation'])
    _textures[key] = np.asarray(im).astype(np.float32)
    return _textures[key]


def turn(axis, degrees):
    c, s = math.cos(math.radians(degrees)), math.sin(math.radians(degrees))
    m = np.eye(4)
    i, j = {'x': (1, 2), 'y': (2, 0), 'z': (0, 1)}[axis]
    m[i, i] = m[j, j] = c
    m[i, j], m[j, i] = -s, s
    return m


def shift(v):
    m = np.eye(4)
    m[:3, 3] = v
    return m


def quads(shape, turned, x=0, z=0):
    """The faces of a shape: corner, two edges, texture name, the part of the texture and its turn."""
    out = []
    def get(o, name, other=None):
        return next((v for k, v in o.items() if k.lower() == name.lower()), other)
    def walk(e, m):
        a, b = np.array(get(e, 'from'), float), np.array(get(e, 'to'), float)
        o = get(e, 'rotationOrigin') or [0, 0, 0]
        m = m @ shift(o)
        for axis in 'xyz':
            if get(e, 'rotation' + axis):
                m = m @ turn(axis, get(e, 'rotation' + axis))
        m = m @ shift(-np.array(o, float)) @ shift(a)
        x, y, z = b - a
        corners = {'north': ((x, y, 0), (-x, 0, 0), (0, -y, 0)), 'south': ((0, y, z), (x, 0, 0), (0, -y, 0)), 'east': ((x, y, z), (0, 0, -z), (0, -y, 0)),
                   'west': ((0, y, 0), (0, 0, z), (0, -y, 0)), 'up': ((0, y, 0), (x, 0, 0), (0, 0, z)), 'down': ((0, 0, z), (x, 0, 0), (0, 0, -z))}
        for f, face in (get(e, 'faces') or {}).items():
            if face is None or get(face, 'enabled') is False or f not in corners:
                continue
            p, u, v = corners[f]
            normal = (m @ np.array([*FACES[f], 0]))[:3]
            out.append(((m @ np.array([*p, 1]))[:3] / 16, (m @ np.array([*u, 0]))[:3] / 16, (m @ np.array([*v, 0]))[:3] / 16, normal,
                        (get(face, 'texture') or '').lstrip('#'), get(face, 'uv') or [0, 0, 16, 16], get(face, 'rotation') or 0, f))
        for k in get(e, 'children') or []:
            walk(k, m)
    m = shift([8, 8, 8]) @ turn('x', x) @ turn('y', turned) @ turn('z', z) @ shift([-8, -8, -8])
    for e in get(shape, 'elements') or []:
        walk(e, m)
    return out


MILL = 'block/wood/mechanics/windmill-4blade'
CUBE = {'elements': [{'from': [0, 0, 0], 'to': [16, 16, 16], 'faces': {f: {'texture': '#' + f, 'uv': [0, 0, 16, 16]} for f in FACES}}]}


def sprite(code, extra=0):
    """A block as a small picture with depth. Its cell begins at the point (at, up) of that picture."""
    key = (code, extra)
    if key in _sprites:
        return _sprites[key]
    look = DATA['looks'].get(code) or {'textures': {}, 'shape': None}
    names = {k.lower(): v for k, v in (look.get('textures') or {}).items()}
    shape = CUBE; turned = extra; own = {}; wide = high = 16; sizes = {}; lying = 0, 0
    if code.startswith('crate'):
        shape = {'elements': [{'from': [1, 0, 1], 'to': [15, 14, 15], 'faces': {f: {'texture': '#side'} for f in FACES}}]}
        names = {'side': {'base': 'block/wood/crate/aged-sides'}}
    elif look.get('shape'):
        base = look['shape'].get('base')
        lying = look['shape'].get('rotateX') or 0, look['shape'].get('rotateZ') or 0
        if code.startswith('windmillrotor'):
            base = MILL  # The game puts the sails on when somebody brings them.
        if base and DATA['shapes'].get(base):
            shape = DATA['shapes'][base]
            turned += look['shape'].get('rotateY') or 0
            own = {k.lower(): {'base': v} for k, v in (shape.get('textures') or {}).items()}
            wide, high = shape.get('textureWidth') or 16, shape.get('textureHeight') or 16
            sizes = {k.lower(): v for k, v in (shape.get('textureSizes') or {}).items()}
    size = 9 if code.startswith('windmillrotor') else 5
    w, h, at, up = size * A * 2, (2 * size - 4) * C, size * A, (size - 1) * C
    colour, depth = np.zeros((h, w, 3), np.float32), np.full((h, w), -1e9, np.float32)
    for p, u, v, n, name, uv, spin, face in quads(shape, turned, *lying):
        if n @ VIEW <= 1e-4:
            continue
        t = names.get(name.lower()) or names.get('all') or own.get(name.lower())
        if name in FACES or name == 'all':
            t = names.get(face) or names.get('verticals' if face in ('up', 'down') else 'horizontals') or names.get('sides') or names.get('all') or t
        t = t or (next(iter(names.values())) if len(names) == 1 else None)  # Steps and slabs have one texture for all of them.
        im = texture(t)
        flat = lambda q: np.array([(q[0] - q[2]) * A, (q[0] + q[2]) * B - q[1] * C])
        p0, pu, pv = flat(p) + (at, up), flat(u), flat(v)
        det = pu[0] * pv[1] - pu[1] * pv[0]
        if abs(det) < 1e-6:
            continue
        box = np.array([p0, p0 + pu, p0 + pv, p0 + pu + pv])
        x0, y0 = np.maximum(np.floor(box.min(0)).astype(int), 0); x1, y1 = np.minimum(np.ceil(box.max(0)).astype(int) + 1, (w, h))
        if x0 >= x1 or y0 >= y1:
            continue
        gx, gy = np.meshgrid(np.arange(x0, x1) + .5 - p0[0], np.arange(y0, y1) + .5 - p0[1])
        s, r = (gx * pv[1] - gy * pv[0]) / det, (gy * pu[0] - gx * pu[1]) / det
        inside = (s >= -.001) & (s <= 1.001) & (r >= -.001) & (r <= 1.001)
        d = p @ VIEW + s * (u @ VIEW) + r * (v @ VIEW)
        a, b = np.clip(s, 0, .999), np.clip(r, 0, .999)
        for _ in range(int(spin // 90) % 4):
            a, b = b, 1 - a
        across, down = sizes.get(name.lower()) or (wide, high)
        tx = ((uv[0] + (uv[2] - uv[0]) * a) / across * im.shape[1]).astype(int) % im.shape[1]
        ty = ((uv[1] + (uv[3] - uv[1]) * b) / down * im.shape[0]).astype(int) % im.shape[0]
        c = im[ty, tx]
        light = .52 + .3 * max(n[1], 0) + .24 * max(n[2], 0) + .06 * max(n[0], 0) + .12
        rgb = c[..., :3] * light
        if code.startswith('glass'):
            rgb = np.where(c[..., 3:] < 120, np.array([150, 190, 205]) * light, rgb); solid = inside
        else:
            solid = inside & (c[..., 3] > 90)
        better = solid & (d > depth[y0:y1, x0:x1] + 1e-5)
        colour[y0:y1, x0:x1][better] = rgb[better]
        depth[y0:y1, x0:x1][better] = d[better]
    ys, xs = np.nonzero(depth > -1e8)
    if len(ys) == 0:
        _sprites[key] = None
        return None
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    _sprites[key] = colour[y0:y1, x0:x1], depth[y0:y1, x0:x1], x0 - at, y0 - up
    return _sprites[key]


def tint(rgb, seed=0):
    """A flat tile for the ground."""
    key = ('tile', rgb, seed)
    if key not in _sprites:
        c, d = np.zeros((B * 2, A * 2, 3), np.float32), np.full((B * 2, A * 2), -1e9, np.float32)
        gx, gy = np.meshgrid(np.arange(A * 2) + .5 - A, np.arange(B * 2) + .5)
        x, z = (gx / A + gy / B) / 2, (gy / B - gx / A) / 2
        ok = (x >= -.01) & (x <= 1.01) & (z >= -.01) & (z <= 1.01)
        noise = np.random.default_rng(seed).normal(0, 7, (8, 8))
        c[:] = np.array(rgb, np.float32)
        c += noise[np.clip((z * 8).astype(int), 0, 7), np.clip((x * 8).astype(int), 0, 7)][..., None]
        d[ok] = (x * VIEW[0] + z * VIEW[2])[ok]
        _sprites[key] = c, d, -A, 0
    return _sprites[key]


def picture(parts, ground=(), scale=1.0, back=(247, 245, 240)):
    """parts: (x, y, z, sprite). Nearer pixels win."""
    if not parts:
        return Image.new('RGB', (10, 10), back)
    todo = [(x, y, z, s) for x, y, z, s in list(ground) + parts if s is not None]
    ats = [((x - z) * A + s[2], (x + z) * B - y * C + s[3], s) for x, y, z, s in todo]
    x0, y0 = min(a[0] for a in ats), min(a[1] for a in ats)
    w, h = max(a[0] + a[2][1].shape[1] for a in ats) - x0, max(a[1] + a[2][1].shape[0] for a in ats) - y0
    colour, depth = np.zeros((h, w, 3), np.float32), np.full((h, w), -1e9, np.float32)
    colour[:] = back
    for (x, y, z, s), (px, py, _) in zip(todo, ats):
        c, d, _, _ = s
        n, m = d.shape
        px, py = px - x0, py - y0
        d = np.where(d > -1e8, d + x * VIEW[0] + y * VIEW[1] + z * VIEW[2], -1e9)
        better = d > depth[py:py + n, px:px + m] + 1e-4
        colour[py:py + n, px:px + m][better] = c[better]
        depth[py:py + n, px:px + m][better] = d[better]
    # A dark line where something stands in front of something else.
    jump = np.zeros((h, w), bool)
    jump[:, 1:] |= np.abs(depth[:, 1:] - depth[:, :-1]) > .9
    jump[1:] |= np.abs(depth[1:] - depth[:-1]) > .9
    colour[jump] *= .62
    im = Image.fromarray(np.clip(colour, 0, 255).astype(np.uint8))
    return im.resize((max(1, int(w * scale)), max(1, int(h * scale))), Image.LANCZOS) if scale != 1 else im


def joined(c, q):
    """A fence turned: the letters of its ends change."""
    for i, end in enumerate(ENDS):
        if '-' + end + '-' in c and ('fence' in c or c.startswith('wattle')) and 'gate' not in c:
            n = ((i << q) | (i >> (4 - q))) & 15
            return c.replace('-' + end + '-', '-' + ENDS[n] + '-')
    return c


ENDS = ['empty'] + [''.join(d for i, d in enumerate('nesw') if n >> i & 1) for n in range(1, 16)]


def rotated(b, q):
    """The same building seen from another corner."""
    if q == 0:
        return b
    def at(x, z):
        for _ in range(q):
            x, z = -z, x
        return x, z
    order = ['north', 'east', 'south', 'west']
    def code(c):
        if ('fence' in c or c.startswith('wattle')) and 'gate' not in c:
            return joined(c, q)
        for a in order:
            if c.endswith('-' + a) or '-' + a + '-' in c:
                return c.replace('-' + a, '-' + order[(order.index(a) + q) % 4])
        if q % 2:
            for a, o in (('-ns', '-we'), ('-we', '-ns')):
                if a in c and not c.startswith('planks'):
                    return c.replace(a, o)
        return c
    return dict(b, parts=[[*(lambda t: (t[0], p[1], t[1]))(at(p[0], p[2])), p[3], order[(order.index(p[4]) + q) % 4] if p[4] else '', code(p[5])] for p in b['parts']],
                room=[at(*r) for r in b['room']], plan={y: [at(*c) for c in cells] for y, cells in b['plan'].items()}, dug=[[*(lambda t: (t[0], d[1], t[1]))(at(d[0], d[2]))] for d in b['dug']], green=[[*(lambda t: (t[0], d[1], t[1]))(at(d[0], d[2]))] for d in b['green']],
                land=b.get('land') and [[*at(c[0], c[1]), *c[2:]] for c in b['land']], loose=b.get('loose') and [[*(lambda t: (t[0], c[1], t[1]))(at(c[0], c[2]))] for c in b['loose']] or [])


def sprites(p):
    x, y, z, role, side, code = p
    if role in ('door', 'biggate'):
        yield x, y, z, sprite(code, TURN[side] + 180)
    elif role == 'turf':
        yield x, y, z, clod(True, (x * 7 + z * 13 + y) % 5)
    elif role in ('water', 'hedge'):  # Both get their colour only in the game.
        yield x, y, z, pond() if role == 'water' else leaves((x * 7 + z * 13 + y * 5) % 4)
    elif role in ('vines', 'vinetip'):  # Flat against the wall behind them. The two sides away from us do not show.
        if side in ('south', 'east'):
            yield x - (side == 'east'), y, z - (side == 'south'), curtain(side, role == 'vinetip', (x * 7 + z * 13 + y) % 4)
    elif role == 'lily':
        yield x, y, z, pads((x * 7 + z * 13) % 4)
    elif role == 'fruittree':  # A cutting today, and this in some years.
        yield x, y, z, sprite('log-placed-oak-ud')
        yield x, y + 1, z, sprite('log-placed-oak-ud')
        for a, h, c in ((0, 2, 0), (1, 2, 0), (-1, 2, 0), (0, 2, 1), (0, 2, -1), (0, 3, 0)):
            yield x + a, y + h, z + c, leaves((x * 7 + z * 13 + h * 5 + a + 2 * c) % 4)
    elif role == 'bed':
        yield x, y, z, sprite(code)
        dx, dz = STEP[side]
        yield x + dx, y, z + dz, sprite(code.replace('-head-', '-feet-'))
    else:
        yield x, y, z, sprite(code)


def hill(b, keep=lambda x, z: True, low=None):
    """The land around a building: every block of it that shows. Keep leaves out what lies before a cut."""
    taken = {(p[0], p[1], p[2]) for p in b['parts']} | {tuple(d) for d in b['dug']}
    full = {(p[0], p[1], p[2]) for p in b['parts'] if p[3] in SOLID}
    top = {(c[0], c[1]): c for c in b['land']}
    loose = {tuple(c) for c in b['loose']}
    room = {(c[0], int(y) - 1, c[1]) for y, cells in b['plan'].items() for c in cells} - {tuple(c) for c in b['green']}
    low = min(c[2] for c in b['land']) - 1 if low is None else low
    rock = 'rock-andesite' if b['style'] == 'timber-stone' else 'rock-granite'
    def solid(x, y, z):
        return keep(x, z) and ((x, z) in top and y <= top[x, z][2] and (x, y, z) not in taken or (x, y, z) in full)
    out = []
    for (x, z), (_, _, t, soil, water) in top.items():
        if not keep(x, z):
            continue
        for y in range(low, t + 1):
            if (x, y, z) in taken or solid(x + 1, y, z) and solid(x, y, z + 1) and solid(x, y + 1, z):
                continue
            grass = y == t and (x, y + 1, z) not in taken and soil > 0 and (x, y, z) not in room
            out.append((x, y, z, sprite('gravel-granite') if (x, y, z) in loose else sprite(rock) if y <= t - soil else clod(grass, (x * 7 + z * 13 + y) % 5)))
        # Water: its surface, and all of it where the picture cuts through.
        cut = not all(keep(*n) and n in top for n in ((x + 1, z), (x, z + 1)))
        out += [(x, y, z, pond()) for y in range(t + 1 if cut else max(water, t + 1), water + 1) if (x, y, z) not in taken]
    return out


def clod(grass, seed):
    """A block of earth, with grass on it or not. The texture of the game gets its green only in the game."""
    key = ('clod', grass, seed)
    if key not in _sprites:
        c, d, x, y = sprite('rock-granite')
        c = np.empty_like(c)
        tile, _, _, _ = tint(GRASS if grass else (136, 106, 78), seed)
        noise = np.random.default_rng(seed + 9).normal(0, 5, (c.shape[0] // 3 + 1, c.shape[1] // 3 + 1)).repeat(3, 0).repeat(3, 1)[:c.shape[0], :c.shape[1], None]
        ys, xs = np.mgrid[0:c.shape[0], 0:c.shape[1]]
        left = xs + x < 0
        c[:] = np.where(left[..., None], np.array((128, 99, 72)), np.array((104, 80, 58))) + noise
        up = np.abs(ys + y + C - B + .5) / B + np.abs(xs + x + .5) / A <= 1.02
        c[up] = (np.array(GRASS if grass else (136, 106, 78)) + noise)[up]
        _sprites[key] = c, d, x, y
    return _sprites[key]


def pond():
    if 'pond' not in _sprites:
        c, d, x, y = sprite('rock-granite')
        _sprites['pond'] = np.clip(np.array((70, 120, 170), np.float32) * np.clip(c.mean(-1, keepdims=True) / 90, .8, 1.15), 0, 255), d, x, y
    return _sprites['pond']


def leaves(seed):
    if ('leaves', seed) not in _sprites:
        c, d, x, y = sprite('rock-granite')
        spots = np.random.default_rng(seed).choice((.62, .8, 1, 1.18), (c.shape[0] // 2 + 1, c.shape[1] // 2 + 1)).repeat(2, 0).repeat(2, 1)[:c.shape[0], :c.shape[1], None]
        ys, xs = np.mgrid[0:c.shape[0], 0:c.shape[1]]
        up = np.abs(ys + y + C - B + .5) / B + np.abs(xs + x + .5) / A <= 1.02
        _sprites['leaves', seed] = np.where(up[..., None], 1.15, np.where((xs + x < 0)[..., None], .95, .72)) * np.array((78, 112, 46)) * spots, d, x, y
    return _sprites['leaves', seed]


def curtain(side, tip, seed):
    """Vines on a wall."""
    key = ('curtain', side, tip, seed)
    if key not in _sprites:
        c, d, x, y = leaves(seed)
        ys, xs = np.mgrid[0:c.shape[0], 0:c.shape[1]]
        up = np.abs(ys + y + C - B + .5) / B + np.abs(xs + x + .5) / A <= 1.02
        strands = np.random.default_rng(seed).random(c.shape[1] // 3 + 1).repeat(3)[:c.shape[1]]
        low = (ys + y + C - np.abs(xs + x + .5) * B / A) / C  # From 0 at the top of the side to 1 at its foot.
        shown = ~up & ((xs + x < 0) == (side == 'south')) & (strands > .18) & (low < (strands if tip else 2))
        _sprites[key] = c, np.where(shown, d + .4, -1e9).astype(np.float32), x, y
    return _sprites[key]


def pads(seed):
    """Leaves that lie on the water."""
    if ('pads', seed) not in _sprites:
        c, d, x, y = sprite('soil-medium-normal') or sprite('rock-granite')
        ys, xs = np.mgrid[0:c.shape[0], 0:c.shape[1]]; low = ys + y + .5
        spots = [((xs + x + .5 - a * A) / (A * .42)) ** 2 + ((low - B + b * B) / (B * .42)) ** 2 <= 1 for a, b in (((-.3, .2), (.35, -.1)), ((0, .4), (.1, -.4)), ((.3, .3), (-.35, -.2)), ((-.1, 0), (.5, .1)))[seed]]
        _sprites['pads', seed] = np.broadcast_to(np.array((70., 118., 52.), np.float32), c.shape).copy(), np.where(spots[0] | spots[1], d.max(), -1e9).astype(np.float32), x, y
    return _sprites['pads', seed]


GRASS, EARTH, FLOOR = (118, 145, 78), (120, 92, 66), (150, 118, 84)


def ground(b, level, margin=2):
    xs = [p[0] for p in b['parts']]; zs = [p[2] for p in b['parts']]
    room, dug, below = {tuple(r) for r in b['room']}, {tuple(d) for d in b['dug']}, {(p[0], p[2]) for p in b['parts'] if p[1] == -1}
    if level != 0:
        return []
    return [(x, 0, z, tint(FLOOR if (x, z) in room else GRASS, (x * 7 + z * 13) % 5)) for x in range(min(xs) - margin, max(xs) + margin + 1) for z in range(min(zs) - margin, max(zs) + margin + 1)
            if (x, -1, z) not in dug and (x, z) not in below]


def flat(b):
    """The same building on level ground that has a depth."""
    xs = [p[0] for p in b['parts']]; zs = [p[2] for p in b['parts']]
    return dict(b, land=[[x, z, -1, 3, -999] for x in range(min(xs) - 2, max(xs) + 3) for z in range(min(zs) - 2, max(zs) + 3)], loose=[])


def outside(b, scale=1.0):
    roofed = {(p[0], p[2]) for p in b['parts'] if p[1] >= -1}
    if not b.get('land') and sum(d[1] == -1 and (d[0], d[2]) not in roofed for d in b['dug']) > 3:  # A pit under the open sky.
        return picture([s for p in b['parts'] for s in sprites(p)], hill(flat(b), low=min(d[1] for d in b['dug']) - 2), scale)
    solid = {(p[0], p[1], p[2]) for p in b['parts'] if p[3] in ('wall', 'stone', 'floor', 'woodfloor', 'stonefloor', 'flatroof', 'chimney')}
    parts = [s for p in b['parts'] if (p[1] >= -1 or b.get('land')) and not all(q in solid for q in ((p[0] + 1, p[1], p[2]), (p[0], p[1], p[2] + 1), (p[0], p[1] + 1, p[2]))) for s in sprites(p)]
    return picture(parts, hill(b) if b.get('land') else ground(b, 0), scale)


def tall(b):
    """Whether a building goes up or down so much that a cut from the side says more than its plans."""
    return b.get('land') or len({f[0] for f in b['floors']}) > 1 or any(f[1] - f[0] > 4 for f in b['floors']) or len(b['dug']) > 3


def slices(b):
    """Where to cut it, so that most rooms and stairs lie open: across or along."""
    full = {(p[0], p[1], p[2]) for p in b['parts'] if p[3] in ('wall', 'stone', 'window', 'glass', 'rock')}
    marks = {}
    for y, cells in b['plan'].items():
        for x, z in cells:
            for h in range(3):
                if (x, int(y) + h, z) not in full:
                    marks[x, int(y) + h, z] = 1
    for d in b['dug']:
        marks[tuple(d)] = 1
    for p in b['parts']:
        if p[3] in ('stairs', 'ladder', 'door'):
            marks[p[0], p[1], p[2]] = 7
        elif p[3] == 'chimney':
            marks[p[0], p[1], p[2]] = .2
    score = lambda axis, at: sum(v for c, v in marks.items() if c[axis] == at)
    return max(range(min(c[2] for c in marks), max(c[2] for c in marks) + 1), key=lambda z: score(2, z)), max(range(min(c[0] for c in marks), max(c[0] for c in marks) + 1), key=lambda x: score(0, x)), score


def cut(b, axis, at, scale=1.0):
    """The building cut open along a plane, and everything in front of it taken away."""
    keep = (lambda x, z: z <= at) if axis == 2 else (lambda x, z: x <= at)
    parts = [s for p in b['parts'] if keep(p[0], p[2]) for s in sprites(p)]
    low = min([p[1] for p in b['parts']] + [d[1] for d in b['dug']]) - 2
    if b.get('land'):
        return picture(parts, hill(b, keep, low), scale)
    return picture(parts, hill(flat(b), keep, low), scale)


def storey(b, level, top, scale=1.0, ports=()):
    """One storey without its roof. The walls towards the eye are cut low."""
    if b.get('left'):  # Living rock that is a wall here.
        rock = 'rock-andesite' if b['style'] == 'timber-stone' else 'rock-granite'
        b = dict(b, parts=b['parts'] + [[*c, 'stone', '', rock] for c in b['left']])
    plan = {tuple(c) for c in b['plan'].get(str(level)) or b['lofts'].get(str(level)) or b['plan']['0']}
    here = [p for p in b['parts'] if level - 1 <= p[1] < top and p[3] not in ROOFS and (p[0], p[2]) in plan]
    walls = {(p[0], p[1], p[2]) for p in here if p[3] in WALLS}
    open_ = {(p[0], p[2]) for p in here if p[1] == level - 1 and p[3] in FLOORS} | {tuple(r) for r in b['room']} if level > 0 else {(d[0], d[2]) for d in b['dug'] if d[1] == level} if level < 0 else {tuple(r) for r in b['room']}
    column = {(x, z) for x, _, z in walls}
    free = {c for c in open_ if (c[0], level, c[1]) not in walls}
    def cut(x, z):
        return any((x - i, z - k) in free for i in range(3) for k in range(3) if (i or k) and not any((x - i2, z - k2) in column for i2 in range(i + 1) for k2 in range(k + 1) if (i2 or k2) and (i2, k2) != (i, k)))
    parts = []
    for p in here:
        x, y, z, role, side, _ = p
        if y > level and role in WALLS and cut(x, z):
            continue
        if role in ('shelf', 'rack', 'lamp', 'sign'):  # It hangs on a wall that is not drawn.
            dx, dz = STEP[side]
            if (x - dx, z - dz) in column and cut(x - dx, z - dz):
                continue
        if role == 'chandelier' or y == level - 1 and role in WALLS and level > 0 and ((x, z) in column or role != 'stone'):
            continue
        parts += sprites(p)
    for x, y, z, kind, side in ports:  # The place of a port, in front of what stands there.
        if y == level or kind in ('path', 'stairs') and y in (level - 1, level + 3):
            parts += [(x, y, z, marked(kind, side))] + ([(x, y + 1, z, marked(kind, side))] if kind in ('door', 'wide', 'walk') and not cut(x, z) else [])
    under = ground(b, 0, 1) if level == 0 else [(x, level, z, tint(EARTH, (x + z) % 5)) for x, z in free] if level < 0 else []
    return picture(parts, under, scale)


def font(size):
    for f in ('segoeui.ttf', 'arial.ttf'):
        try:
            return ImageFont.truetype(f, size)
        except OSError:
            pass
    return ImageFont.load_default()


def sheet(cells, columns, path, title='', wide=None):
    """Pictures with a line of text below, side by side."""
    if not cells:
        return
    w = wide or max(im.width for im, _ in cells)
    cells = [(im if im.width <= w else im.resize((w, int(im.height * w / im.width)), Image.LANCZOS), t) for im, t in cells]
    rows = [cells[i:i + columns] for i in range(0, len(cells), columns)]
    high = [max(im.height for im, _ in r) + 26 for r in rows]
    top = 40 if title else 8
    out = Image.new('RGB', (columns * (w + 12) + 12, sum(high) + top + 12), (247, 245, 240))
    d = ImageDraw.Draw(out)
    if title:
        d.text((12, 8), title, (40, 36, 30), font(22))
    y = top
    for r, h in zip(rows, high):
        for i, (im, t) in enumerate(r):
            x = 12 + i * (w + 12)
            out.paste(im, (x + (w - im.width) // 2, y + h - 26 - im.height))
            d.text((x + 4, y + h - 24), t, (40, 36, 30), font(15))
        y += h
    out.save(path)


def building(job):
    b, path = job
    views = [(outside(b), 'from the south-east'), (outside(rotated(b, 2)), 'from the north-west')]
    if tall(b):
        z, x, score = slices(b)
        both = sorted([(cut(b, 2, z), 'cut open from the south', score(2, z)), (cut(b, 0, x), 'cut open from the east', score(0, x))], key=lambda v: -v[2])
        views += [(v[0], v[1]) for v in both]
    names = {0: 'ground storey', 4: 'upper storey', 8: 'third storey', -4: 'cellar', -8: 'deep cellar', -1: 'one step down', -2: 'two steps down', 2: 'half a storey up', 1: 'one step up'}
    for level, top in sorted(b['floors'], key=lambda f: -f[0]):
        views.append((storey(b, level, min(top, level + 3)), names.get(level, str(level))))
        if any(p[1] == level + 3 and p[3] in FLOORS for p in b['parts']) and str(level + 4) in b['lofts'] and str(level + 4) not in b['plan']:
            views.append((storey(b, level + 4, top), 'on the mezzanine'))
    sheet(views, len(views) if len(views) < 4 else (len(views) + 1) // 2, path, f"{b['name']}  ({b['style']}: {', '.join(b['modules'])})")
    return path


def marked(kind, side):
    """A port that nothing is joined to: a coloured block with the shape of a wall."""
    key = ('port', kind)
    if key not in _sprites:
        c, d, x, y = sprite(next(k for k in DATA['looks'] if k.startswith('cobblestone-')))
        grey = c.mean(-1, keepdims=True) / 110
        _sprites[key] = np.clip(np.array(COLOURS[kind], np.float32) * np.clip(grey, .6, 1.15), 0, 255), d, x, y
    return _sprites[key]


COLOURS = {'door': (214, 120, 40), 'wide': (214, 120, 40), 'arch': (214, 120, 40), 'portal': (214, 120, 40), 'stairs': (70, 120, 200), 'walk': (70, 150, 150), 'gate': (170, 90, 160), 'path': (200, 190, 90), 'palisade': (190, 80, 70)}


def module(m):
    b = m['building']
    deepest = min([p[1] for p in b['parts']] + [0])
    ports = {(p[0], p[1], p[2]): p for p in m['ports']}
    b['parts'] = [p for p in b['parts'] if not ((q := ports.get((p[0], p[1], p[2])) or ports.get((p[0], p[1] - 1, p[2]))) and q[3] in ('door', 'wide', 'walk', 'gate') and p[3] in WALLS | {'fence'})]
    im = storey(b, 0, min(m['High'], 3), ports=ports.values())
    if m['High'] > 4 and any(p[1] == 3 and p[3] in FLOORS for p in b['parts']):
        up = storey(b, 4, m['High'], ports=ports.values())
        both = Image.new('RGB', (im.width + up.width, max(im.height, up.height)), (247, 245, 240))
        both.paste(im, (0, both.height - im.height)); both.paste(up, (im.width, both.height - up.height))
        im = both
    return m['Category'], im, f"{m['Name']}"


def small(b):
    return b['group'], b['style'], outside(b, .5), b['name']


def start(file):
    global DATA
    DATA = json.load(open(file, encoding='utf-8'))


if __name__ == '__main__':
    file, folder, *names = sys.argv[1:]
    start(file)
    os.makedirs(folder, exist_ok=True)
    todo = [(b, os.path.join(folder, f"{b['name']} {b['style']}.png".replace("'", '').replace(' ', '-').lower())) for b in DATA['buildings'] if not names or any(n.lower() in b['name'].lower() for n in names)]
    with ProcessPoolExecutor(2, initializer=start, initargs=(file,)) as pool:
        if 'only-modules' not in names:
            done = list(pool.map(building, todo, chunksize=4))
            print(len(done), 'buildings')
        if not names:
            for style in sorted({b['style'] for b in DATA['buildings']}):
                cells = sorted(pool.map(small, [b for b in DATA['buildings'] if b['style'] == style and b['group'] != 'random'], chunksize=4), key=lambda c: -c[2].width * c[2].height)
                big = [c for c in cells if c[2].width > 460]
                sheet([(c[2], c[3]) for c in big], 3, os.path.join(folder, f'all-large-{style}.png'), f'Large buildings, {style}')
                sheet([(c[2], c[3]) for c in cells if c not in big], 6, os.path.join(folder, f'all-small-{style}.png'), f'Houses and workshops, {style}')
        if not names or 'only-modules' in names:
            found = {}
            for category, im, text in pool.map(module, DATA['modules'], chunksize=4):
                found.setdefault(category, []).append((im, text))
            for category, cells in found.items():
                sheet(cells, 4, os.path.join(folder, f'modules-{category}.png'), category)
            print(sum(map(len, found.values())), 'modules')
