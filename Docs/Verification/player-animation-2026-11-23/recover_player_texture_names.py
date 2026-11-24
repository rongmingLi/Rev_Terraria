"""Read-only recovery of exported Player_0xHASH PNG names, using original atlas CRC32 keys."""
import json
from pathlib import Path
import struct
import sys
import zlib

project = Path(sys.argv[1])
metadata = Path(sys.argv[2]).read_bytes()
string_entries, string_bytes, string_data, _ = struct.unpack_from('<4I', metadata, 8)
by_hash = {}
for path in (project / 'Assets/Sprites/Player').glob('Player_0x*.png'):
    by_hash[int(path.stem.split('0x', 1)[1], 16)] = path
recovered = []
for i in range(string_bytes // 8):
    size, offset = struct.unpack_from('<II', metadata, string_entries + i * 8)
    value = metadata[string_data + offset:string_data + offset + size].decode('utf-8', errors='replace')
    if not value.startswith('Images/') or not value.endswith('_'):
        continue
    prefix = value[len('Images/'):]
    for slot in range(500):
        relative = f'{prefix}{slot}.png'
        key = zlib.crc32(relative.lower().encode('ascii')) & 0xffffffff
        if key in by_hash:
            recovered.append({'resource': 'Images/' + relative[:-4], 'slot': slot,
                              'hash': f'0x{key:08X}', 'path': str(by_hash[key])})
print(json.dumps(recovered, ensure_ascii=False, indent=2))
