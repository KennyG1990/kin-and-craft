"""One village from above and at an angle: village.py houses.json picture.png [plan.png].

The file comes from the check: modules --do variety --village 3:houses.json. The houses stand around a square, the first ones closest
to it, and turn their door to it."""
import math, sys
import numpy as np
from PIL import Image, ImageDraw
import draw

GAP = 4  # Free ground between two houses.


def door(b):
    """The way out of the front door, or the longer side of the house."""
    room = {tuple(r) for r in b['room']}
    for p in b['parts']:
        if p[3] in ('door', 'biggate') and p[1] == 0:
            for dx, dz in draw.STEP.values():
                if (p[0] + dx, p[2] + dz) not in room and (p[0] - dx, p[2] - dz) in room:
                    return dx, dz
    return 0, 1


def spots():
    """Places around the middle, the closest first."""
    return sorted(((x, z) for x in range(-90, 91, 2) for z in range(-90, 91, 2)), key=lambda c: (c[0] ** 2 + c[1] ** 2, c))


def settle(houses, green=8):
    """Puts every house on the closest free ground, with its door to the middle."""
    taken = {(x, z) for x in range(-green, green + 1) for z in range(-green, green + 1)}
    out = []
    for b in houses:
        turns = {}
        for q in range(4):
            r = draw.rotated(b, q)
            cells = {(p[0], p[2]) for p in r['parts']}
            xs, zs = [c[0] for c in cells], [c[1] for c in cells]
            turns[q] = r, door(r), min(xs), max(xs), min(zs), max(zs)
        for x, z in spots():
            far = math.hypot(x, z) or 1
            q = max(turns, key=lambda q: -(turns[q][1][0] * x + turns[q][1][1] * z) / far)
            r, _, x0, x1, z0, z1 = turns[q]
            dx, dz = x - (x0 + x1) // 2, z - (z0 + z1) // 2
            place = {(i, k) for i in range(x0 + dx, x1 + dx + 1) for k in range(z0 + dz, z1 + dz + 1)}
            if place & taken:
                continue
            taken |= {(i, k) for i in range(x0 + dx - GAP, x1 + dx + GAP + 1) for k in range(z0 + dz - GAP, z1 + dz + GAP + 1)}
            out.append(dict(r, parts=[[p[0] + dx, p[1], p[2] + dz, *p[3:]] for p in r['parts']], room=[[c[0] + dx, c[1] + dz] for c in r['room']]))
            break
    return out


def ways(village, room):
    """Trodden paths from every door to the square."""
    cells = set()
    for b in village:
        for p in b['parts']:
            if p[3] in ('door', 'biggate') and p[1] == 0:
                for dx, dz in draw.STEP.values():
                    if (p[0] + dx, p[2] + dz) not in room and (p[0] - dx, p[2] - dz) in room:
                        x, z = p[0] + dx, p[2] + dz
                        for _ in range(200):
                            cells.add((x, z))
                            if max(abs(x), abs(z)) <= 5:
                                break
                            steps = [(x + (-1 if x > 0 else 1), z), (x, z + (-1 if z > 0 else 1))]
                            steps = [s for s in (steps if abs(x) > abs(z) else steps[::-1]) if s not in room] or [(x + dx, z + dz)]
                            x, z = steps[0]
                        break
    return cells | {(x, z) for x in range(-4, 5) for z in range(-4, 5) if x * x + z * z < 22}


def angle(village, scale):
    parts = [p for b in village for p in b['parts']]
    room = {tuple(r) for b in village for r in b['room']}
    under = {(p[0], p[2]) for p in parts if p[1] == -1}
    path = ways(village, room)
    xs, zs = [p[0] for p in parts], [p[2] for p in parts]
    ground = [(x, 0, z, draw.tint((168, 150, 112) if (x, z) in path else draw.GRASS, (x * 7 + z * 13) % 5)) for x in range(min(xs) - 5, max(xs) + 6) for z in range(min(zs) - 5, max(zs) + 6) if (x, z) not in under]
    solid = {(p[0], p[1], p[2]) for p in parts if p[3] in ('wall', 'stone', 'floor', 'woodfloor', 'stonefloor', 'flatroof', 'chimney')}
    seen = [s for p in parts if p[1] >= -1 and not all(q in solid for q in ((p[0] + 1, p[1], p[2]), (p[0], p[1], p[2] + 1), (p[0], p[1] + 1, p[2]))) for s in draw.sprites(p)]
    return draw.picture(seen, ground, scale)


def above(village, size=6):
    """The village from straight above, lit from the north-west."""
    top = {}
    for b in village:
        for p in b['parts']:
            if p[1] >= 0 and p[3] not in ('lamp', 'shelf', 'rack') and (p[0], p[2]) not in top or p[1] > top.get((p[0], p[2]), (0,))[0]:
                top[p[0], p[2]] = p[1], p[5]
    room = {tuple(r) for b in village for r in b['room']}
    path = ways(village, room)
    xs, zs = [c[0] for c in top], [c[1] for c in top]
    x0, z0 = min(xs) - 5, min(zs) - 5
    im = np.zeros((max(zs) + 6 - z0, max(xs) + 6 - x0, 3))
    for z in range(im.shape[0]):
        for x in range(im.shape[1]):
            c = x + x0, z + z0
            if c in top:
                s = draw.sprite(top[c][1])
                base = np.array((120, 120, 120.)) if s is None else np.median(s[0][s[1] > -1e8], 0)
                high = top[c][0]
                slope = high - np.mean([top.get((c[0] - 1, c[1]), (0,))[0], top.get((c[0], c[1] - 1), (0,))[0]])
                im[z, x] = base * np.clip(1.05 + .16 * slope, .62, 1.5)
            else:
                shade = any((c[0] - i, c[1] - i) in top and top[c[0] - i, c[1] - i][0] >= i * 2 for i in (1, 2, 3))
                im[z, x] = np.array((168, 150, 112) if c in path else draw.GRASS) * (.72 if shade else 1)
    return Image.fromarray(np.clip(im, 0, 255).astype(np.uint8)).resize((im.shape[1] * size, im.shape[0] * size), Image.NEAREST)


if __name__ == '__main__':
    draw.start(sys.argv[1])
    village = settle(draw.DATA['buildings'])
    print(len(village), 'buildings stand')
    im = angle(village, .5)
    im.save(sys.argv[2])
    print(im.size)
    if len(sys.argv) > 3:
        above(village).save(sys.argv[3])
