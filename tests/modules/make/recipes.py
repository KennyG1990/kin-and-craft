"""Writes patterns.json, the pattern book of the mod, from the lists in recipes/. See README.md."""
import glob, json, os

HERE = os.path.dirname(os.path.abspath(__file__))
FIRST = 'home workshop storage farm community outdoors defence empty balcony mountain hillside gully levels'.split()
ORDER = 'name group people private trade style parts out land foot around hand'.split()


def main():
    groups = [os.path.basename(f)[:-4] for f in glob.glob(HERE + '/recipes/*.txt')]
    found = []
    for file in sorted(groups, key=lambda g: (FIRST.index(g) if g in FIRST else len(FIRST), g)):
        group = file.split('-')[0]  # workshop-rock.txt holds more recipes of the group workshop.
        for block in open(f'{HERE}/recipes/{file}.txt', encoding='utf-8').read().split('\n\n'):
            if not block.strip():
                continue
            name, parts, *more = (l.strip() for l in block.strip().split('\n'))
            r = dict(name=name, group=group, parts=[p.strip() for p in parts.split(',')], out=[])
            for line in more:
                key, _, value = line.partition(' ')
                if key == 'out':
                    r['out'] = value.split()
                elif key == 'around':
                    r['around'] = [p.strip() for p in value.split(',')]
                elif key == 'for':
                    for word in value.split():
                        k, _, v = word.partition('=')
                        r[k] = int(v) if k == 'people' else True if k in ('private', 'hand') else v.replace('-', ' ') if k == 'land' else v
                else:
                    raise SystemExit(f'{name}: what is "{key}"?')
            found.append({k: r[k] for k in ORDER if k in r})
    text = '[\n' + ',\n'.join('  ' + json.dumps(r) for r in found) + '\n]\n'
    open(HERE + '/../../../Villagers/assets/kinandcraft/config/villagermodules/patterns.json', 'w', encoding='utf-8', newline='\n').write(text)
    print(len(found), 'recipes')


if __name__ == '__main__':
    main()
