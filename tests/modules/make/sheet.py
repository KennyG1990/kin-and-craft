"""Several pictures next to each other: sheet.py out.png columns width name name ... in the folder $PICS."""
import os, sys
from PIL import Image

folder = os.environ.get('PICS', '.')
out, columns, width, *names = sys.argv[1:]
columns, width = int(columns), int(width)
pictures = []
for name in names:
    p = Image.open(f'{folder}/{name}.png')
    pictures.append(p.resize((width, p.height * width // p.width), Image.LANCZOS) if p.width > width else p)
rows = [pictures[i:i + columns] for i in range(0, len(pictures), columns)]
sheet = Image.new('RGB', (columns * width, sum(max(p.height for p in r) for r in rows)), 'white')
y = 0
for row in rows:
    for i, p in enumerate(row):
        sheet.paste(p, (i * width, y))
    y += max(p.height for p in row)
sheet.save(f'{folder}/{out}')
print(sheet.size)
