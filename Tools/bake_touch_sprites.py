#!/usr/bin/env python3
"""Bake the original VirtualTouchControlsUI 64px masks using only the stdlib.

Run from any directory: python3 Tools/bake_touch_sprites.py
The PNGs are assets; keep their checked-in Unity .meta files when regenerating.
"""
import math
from pathlib import Path
import struct
import zlib


def f32(value):
    return struct.unpack('<f', struct.pack('<f', value))[0]


def masks():
    size = 64
    half = f32((size - 1) * 0.5)
    circle, ring = bytearray(), bytearray()
    for y in range(size):
        for x in range(size):
            dx, dy = f32((x - half) / half), f32((y - half) / half)
            distance = f32(math.sqrt(f32(f32(dx * dx) + f32(dy * dy))))
            edge = f32(1 - distance)
            circle_alpha = max(0.0, min(1.0, f32(edge * 14)))
            inner = f32(0.65) if distance <= f32(0.96) else 0.0
            rim = 1.0 if f32(0.86) <= distance <= f32(0.99) else inner
            ring_alpha = f32(rim * max(0.0, min(1.0, f32(edge * 16))))
            circle.extend((255, 255, 255, int(f32(circle_alpha * 255))))
            ring.extend((255, 255, 255, int(f32(ring_alpha * 255))))
    return circle, ring


def png(pixels):
    def chunk(kind, data):
        return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))

    rows = b''.join(b'\0' + pixels[y * 256:(y + 1) * 256] for y in range(64))
    return (b'\x89PNG\r\n\x1a\n'
            + chunk(b'IHDR', struct.pack('>IIBBBBB', 64, 64, 8, 6, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(rows, 9)) + chunk(b'IEND', b''))


def main():
    destination = Path(__file__).resolve().parents[1] / 'Assets/Resources/TouchControls'
    destination.mkdir(parents=True, exist_ok=True)
    for name, pixels in zip(('Circle', 'Ring'), masks()):
        path = destination / (name + '.png')
        path.write_bytes(png(pixels))
        print(path)


if __name__ == '__main__':
    main()
