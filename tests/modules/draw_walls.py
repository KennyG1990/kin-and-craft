"""Draws the kits of walls that `modules --do ramparts --pictures file.json` wrote. (#540)

python draw_walls.py file.json folder [part of a name ...]     needs Pillow and numpy
Every kit gets one sheet with all of its pieces, from the side of the enemy and from the village, and every ring gets a picture from two corners.
"""
import os, sys
from concurrent.futures import ProcessPoolExecutor
from PIL import Image, ImageDraw
import draw

KINDS = 'straight up1 up2 corner-out corner-in tower corner-tower lookout gate postern stairs brook river end stub narrow-gate'.split()


def flooded(b):
    """A piece for the water shows with water under it."""
    if b['group'] not in ('brook', 'river'):
        return b
    x1, z1 = max(p[0] for p in b['parts']), max(p[2] for p in b['parts'])
    bank = b['group'] == 'brook'
    land = [[x, z, -1 if bank and (x < 2 or x > x1 - 2) else -2, 1, -1] for x in range(-1, x1 + 2) for z in range(-2, z1 + 3)]
    parts, foot = list(b['parts']), {(p[0], p[2]): p for p in b['parts'] if p[1] == 0 and p[3] in ('palisade', 'grate', 'stone', 'wall', 'post', 'cobble', 'logs')}
    for (x, z), p in foot.items():
        for y in range(-2, 0):
            if y > next(l[2] for l in land if l[0] == x and l[1] == z):
                parts.append([x, y, z, p[3], p[4], p[5]])
    return dict(b, parts=parts, land=land, loose=[])


def piece(b):
    b = flooded(b)
    views = [draw.outside(draw.rotated(b, 2)), draw.outside(b)]
    out = Image.new('RGB', (sum(v.width for v in views) + 16, max(v.height for v in views)), (247, 245, 240))
    x = 0
    for v in views:
        out.paste(v, (x, out.height - v.height))
        x += v.width + 16
    return b['group'], out, f"{b['name']} ({b['group']})"


def ring(job):
    b, path = job
    views = [draw.outside(b), draw.outside(draw.rotated(b, 2))]
    out = Image.new('RGB', (max(v.width for v in views), sum(v.height for v in views) + 40), (247, 245, 240))
    y = 30
    for v in views:
        out.paste(v, (0, y))
        y += v.height + 10
    ImageDraw.Draw(out).text((12, 4), b['name'] + ', from the south-east and from the north-west', (40, 36, 30), draw.font(20))
    out.save(path)
    return path


if __name__ == '__main__':
    file, folder, *names = sys.argv[1:]
    draw.start(file)
    os.makedirs(folder, exist_ok=True)
    buildings = [b for b in draw.DATA['buildings'] if not names or any(n in b['name'] or n in b['style'] for n in names)]
    with ProcessPoolExecutor(2, initializer=draw.start, initargs=(file,)) as pool:
        for path in pool.map(ring, [(b, os.path.join(folder, b['name'].replace(' ', '-') + '.png')) for b in buildings if b['group'] == 'walls']):
            print(path)
        for style in sorted({b['style'] for b in buildings if b['group'] != 'walls'}):
            cells = list(pool.map(piece, [b for b in buildings if b['style'] == style and b['group'] != 'walls']))
            cells.sort(key=lambda c: KINDS.index(c[0]))
            draw.sheet([(im, text) for _, im, text in cells], 3, os.path.join(folder, f'pieces-{style}.png'), f'All pieces of {style}: from outside, and from the village')
            print(os.path.join(folder, f'pieces-{style}.png'))
