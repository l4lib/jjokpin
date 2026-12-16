#!/usr/bin/env python3
"""app.ico 생성 (Pillow 필요): docs/logo.svg 의 노란 쪽지와 초록 압정."""
import io
import os
import struct
from PIL import Image, ImageDraw

S = 1024
LINE = "#596675"

img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
# logo.svg 의 좌표(x 28~144, y 7~144)를 정사각형에 맞춘다
k = S / 140.0
def p(*xy):
    return [((x - 17) * k, (y - 6) * k) for x, y in xy]

note = p((30, 14), (37, 8), (137, 8), (144, 17), (144, 126), (126, 144), (37, 144), (30, 135))
d.polygon(note, fill="#fff2b6")
d.line(note + note[:2], fill=LINE, width=int(6 * k), joint="curve")
fold = p((126, 126), (144, 126), (126, 144))
d.polygon(fold, fill="#edd989")
d.line(fold + fold[:1], fill=LINE, width=int(4 * k), joint="curve")
for y, end in ((64, 112), (86, 112), (108, 96)):
    d.line(p((54, y), (end, y)), fill="#a18e58", width=int(7 * k))
d.line(p((108, 30), (90, 52)), fill=LINE, width=int(8 * k))
pin = p((115, 8), (141, 30), (126, 48), (101, 25))
d.polygon(pin, fill="#82a993")
d.line(pin + pin[:2], fill=LINE, width=int(5 * k), joint="curve")

here = os.path.dirname(os.path.abspath(__file__))
sizes = (16, 20, 24, 32, 40, 48, 64, 128, 256)


# 256 만 PNG, 나머지는 BMP 로 넣는다
def encode(n):
    small = img.resize((n, n), Image.LANCZOS)
    if n == 256:
        buf = io.BytesIO()
        small.save(buf, format="PNG")
        return buf.getvalue()
    head = struct.pack("<IiiHHIIiiII", 40, n, n * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    pixels = small.transpose(Image.FLIP_TOP_BOTTOM).tobytes("raw", "BGRA")
    return head + pixels + bytes(((n + 31) // 32) * 4 * n)


images = [encode(n) for n in sizes]
offset = 6 + 16 * len(sizes)
out = struct.pack("<HHH", 0, 1, len(sizes))
for n, data in zip(sizes, images):
    out += struct.pack("<BBBBHHII", n % 256, n % 256, 0, 0, 1, 32, len(data), offset)
    offset += len(data)
with open(os.path.join(here, "..", "src", "JjokPin", "app.ico"), "wb") as f:
    f.write(out + b"".join(images))
