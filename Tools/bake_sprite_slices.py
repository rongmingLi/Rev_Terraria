#!/usr/bin/env python3
"""Describe existing runtime slices for Unity's SpriteSliceImporter.

No source PNG, sprite importer, scene, or Catalog is changed. Unity imports each
.spriteslices file into a shared SpriteSliceSet and Sprite sub-assets.
Use --check to detect stale recipes without writing anything.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re
import struct
import uuid

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / 'Assets/Resources/SpriteSlices'
NAMESPACE = uuid.UUID('93718112-a0aa-4f53-a20d-afc9c63b39cb')


def f32(value):
    return struct.unpack('<f', struct.pack('<f', value))[0]


class Recipes:
    def __init__(self):
        self.sources = {}

    def source(self, path):
        path = Path(path)
        if not path.is_file():
            raise ValueError(f'Missing texture: {path}')
        if path not in self.sources:
            header = path.read_bytes()[:24]
            if header[:8] != b'\x89PNG\r\n\x1a\n':
                raise ValueError(f'Texture is not a materialized PNG: {path}')
            width, height = struct.unpack('>II', header[16:24])
            guid = re.search(r'^guid: ([0-9a-f]{32})$', Path(str(path) + '.meta').read_text(), re.M)[1]
            self.sources[path] = {'version': 1, 'textureGuid': guid, 'width': width, 'height': height, 'slices': {}}
        return self.sources[path]

    def add(self, path, rect, pivot=(0.5, 0.5), ppu=16, border=(0, 0, 0, 0), mesh=1):
        source = self.source(path)
        x, y, width, height = rect
        if width <= 0 or height <= 0 or x < 0 or y < 0 or x + width > source['width'] or y + height > source['height']:
            raise ValueError(f'Slice out of bounds: {path}: {rect}')
        definition = {
            **dict(zip(('x', 'y', 'width', 'height'), rect)),
            **dict(zip(('pivotX', 'pivotY'), map(f32, pivot))),
            'pixelsPerUnit': ppu,
            **dict(zip(('borderLeft', 'borderBottom', 'borderRight', 'borderTop'), border)),
            'meshType': mesh,
        }
        key = json.dumps(definition, sort_keys=True, separators=(',', ':'))
        definition['name'] = 'slice_' + hashlib.sha256(key.encode()).hexdigest()[:24]
        source['slices'][key] = definition

    def whole(self, path):
        source = self.source(path)
        self.add(path, (0, 0, source['width'], source['height']))

    def cell(self, path, col, row):
        source = self.source(path)
        height = min(56, source['height'] - row * 56)
        if col * 40 + 40 > source['width'] or height <= 0:
            return
        self.add(path, (col * 40, source['height'] - row * 56 - height, 40, height),
                 (0.5, max(0, min(1, f32((height - 54) / height)))))

    def vertical(self, path):
        for row in range((self.source(path)['height'] + 55) // 56):
            self.cell(path, 0, row)

    def npc(self, path, frames):
        source = self.source(path)
        height = source['height'] // frames
        for row in range(frames):
            self.add(path, (0, source['height'] - (row + 1) * height, source['width'], height), (0.5, 0))


def build_recipes():
    recipes = Recipes()
    sprites = ROOT / 'Assets/Sprites'
    for part in (0, 1, 2, 10, 12):
        recipes.vertical(sprites / f'Player/Player_0_{part}.png')
    recipes.vertical(sprites / 'Player/Player_Hair_1.png')
    recipes.vertical(sprites / 'Player/Player_0_15.png')
    for part in (3, 4, 5, 6, 7, 8, 9, 13):
        for col in range(9):
            for row in range(4):
                recipes.cell(sprites / f'Player/Player_0_{part}.png', col, row)
    for path in sorted((sprites / 'Player').glob('Player_0x*.png')):
        for col in range(9):
            for row in range(4):
                recipes.cell(path, col, row)
    for pattern in ('Armor_Head_*.png', 'Armor_Legs_*.png'):
        for path in sorted((sprites / 'Player').glob(pattern)):
            if re.fullmatch(r'Armor_(Head|Legs)_\d+', path.stem):
                recipes.vertical(path)
    path = sprites / 'Player/Mount_Minecart.png'
    source = recipes.source(path)
    for row in range(max(1, source['height'] // 34)):
        y = source['height'] - (row + 1) * 34
        if y >= 0:
            recipes.add(path, (0, y, min(50, source['width']), 34), (0.5, f32(3 / 34)))

    # Mount_Slime (4 frames stacked vertically)
    slime_mount = sprites / 'Player/Mount_Slime.png'
    if slime_mount.exists():
        s_src = recipes.source(slime_mount)
        fh = max(1, s_src['height'] // 4)
        for row in range(4):
            y = s_src['height'] - (row + 1) * fh
            if y >= 0:
                recipes.add(slime_mount, (0, y, s_src['width'], fh), (0.5, f32(3 / fh)))

    # Back Wings sheets (4 frames stacked vertically)
    for wpath in sorted((sprites / 'Player').glob('Wings_*.png')):
        if re.fullmatch(r'Wings_\d+', wpath.stem):
            w_src = recipes.source(wpath)
            slot = int(wpath.stem.split('_')[1])
            count = 7 if slot == 43 else 8 if slot == 48 else 4
            fh = max(1, w_src['height'] // count)
            for row in range(count):
                y = w_src['height'] - (row + 1) * fh
                if y >= 0:
                    recipes.add(wpath, (0, y, w_src['width'], fh), (0.5, 0.5))

    # Vanilla Stoned petrified statue sprite (Extra_37, bottom-anchored)
    extra37 = sprites / 'Standalone/Extra_37.png'
    if extra37.exists():
        e_src = recipes.source(extra37)
        recipes.add(extra37, (0, 0, e_src['width'], e_src['height']), (0.5, 0.0))

    manager = (ROOT / 'Assets/Scripts/Combat/EnemyManager.cs').read_text()
    ids = {name: int(value) for name, value in re.findall(r'public const \w+ (\w+) = (-?\d+);',
           (ROOT / 'Assets/Scripts/GeneratedIDs/NPCID.cs').read_text())}
    known = {ids[name]: int(count) for name, count in re.findall(r'\{ NPCID\.(\w+), (\d+) \}', manager)}
    database = json.loads((ROOT / 'Assets/Data/NPCs.json').read_text())
    requested = set()
    for npc in database['npcs'] + database['netVariants']:
        npc_id = npc.get('baseNpcId', 0) or npc['id']
        frames = npc.get('frameCount', 0) or 1
        if frames <= 1:
            frames = known.get(npc_id, frames)
        path = sprites / f'NPC/NPC_{npc_id}.png'
        if path.exists():
            recipes.npc(path, max(1, frames))
            requested.add(npc_id)
    for path in sorted((sprites / 'NPC').glob('NPC_*.png')):
        if re.fullmatch(r'NPC_\d+', path.stem):
            npc_id = int(path.stem[4:])
            if npc_id not in requested:
                recipes.npc(path, known.get(npc_id, 1))
    for key, count in re.findall(r'LoadVerticalFrames\("(NPC_\d+)", "[^"]+", (\d+)\)', manager):
        recipes.npc(sprites / f'NPC/{key}.png', int(count))

    for directory, pattern in (('Projectile', 'Projectile_*.png'), ('Buff', 'Buff_*.png')):
        for path in sorted((sprites / directory).glob(pattern)):
            if re.fullmatch(r'(Projectile|Buff)_\d+', path.stem):
                recipes.whole(path)
    recipes.whole(sprites / 'Projectile/Chain.png')
    for script in sorted((ROOT / 'Assets/Scripts/UI').glob('*.cs')):
        for path in re.findall(r'LoadSpriteAsset\(_catalog, "[^"]+", "([^"]+)"\)', script.read_text()):
            recipes.whole(ROOT / path)
    for name in ('Inventory_Back', 'Inventory_Back9', 'Chat_Back'):
        path = sprites / f'UI/{name}.png'
        source = recipes.source(path)
        recipes.add(path, (0, 0, source['width'], source['height']), ppu=100, border=(8, 8, 8, 8), mesh=0)
    path = sprites / 'UI/Extra_54.png'
    height = recipes.source(path)['height']
    for index in (0, 6, 12, 11):
        recipes.add(path, ((index % 3) * 34, max(0, min(height - 32, height - (index // 3) * 34 - 32)), 32, 32))
    path = sprites / 'Standalone/TileCracks.png'
    height = recipes.source(path)['height']
    for col in range(6):
        for row in range(4):
            recipes.add(path, (col * 18, height - row * 18 - 16, 16, 16))
    return recipes.sources


def generated_files():
    sources = build_recipes()
    files, names, total = {}, {}, 0
    importer_meta = (ROOT / 'Assets/Editor/SpriteSliceImporter.cs.meta').read_text()
    importer_guid = re.search(r'^guid: (\w+)$', importer_meta, re.M)[1]
    for path, source in sorted(sources.items()):
        if not source["slices"]:
            continue
        if path.stem in names and names[path.stem] != path:
            raise ValueError(f'Texture name collision: {path} and {names[path.stem]}')
        names[path.stem] = path
        slices = [value for _, value in sorted(source['slices'].items())]
        total += len(slices)
        data = {key: value for key, value in source.items() if key != 'slices'}
        # One compact definition per line keeps generated recipes easy to inspect.
        header = json.dumps(data, indent=2)[:-2]
        text = header + ',\n  "slices": [\n' + ',\n'.join('    ' + json.dumps(d, separators=(',', ':')) for d in slices) + '\n  ]\n}\n'
        destination = OUTPUT / (path.stem + '.spriteslices')
        files[destination] = text
        meta_path = Path(str(destination) + '.meta')
        if not meta_path.exists():
            guid = uuid.uuid5(NAMESPACE, source['textureGuid']).hex
            files[meta_path] = f'''fileFormatVersion: 2
guid: {guid}
ScriptedImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 2
  userData:
  assetBundleName:
  assetBundleVariant:
  script: {{fileID: 11500000, guid: {importer_guid}, type: 3}}
'''
        elif f'guid: {importer_guid}, type: 3' not in meta_path.read_text():
            raise ValueError(f'Incorrect importer script in {meta_path}')
    return files, len(names), total


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true', help='Check generated recipes without writing')
    args = parser.parse_args()
    files, sources, total = generated_files()
    stale = [path for path, text in files.items() if not path.exists() or path.read_text() != text]
    extra = set(OUTPUT.glob('*.spriteslices')) - set(files)
    if extra:
        raise SystemExit(f'Obsolete recipes require review before removal: {sorted(extra)}')
    if args.check and stale:
        raise SystemExit(f'{len(stale)} missing or stale files; run Tools/bake_sprite_slices.py')
    for path in stale:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(files[path])
    print(f'{"PASS" if args.check else "Generated"}: {sources} texture sets, {total} slice definitions; {len(stale)} files updated')


if __name__ == '__main__':
    main()
