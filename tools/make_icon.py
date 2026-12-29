#!/usr/bin/env python3
"""tools/icon.svg 를 크기마다 바로 그려 src/JjokPin/app.ico 를 만든다.

Pillow 와 크롬(Chromium)이 필요하다. 크롬을 못 찾으면 CHROME=<실행 파일> 로 알려 준다.
크롬이 바로 꺼지면 CHROME="<실행 파일> --no-sandbox" 로 돌린다(그리는 것은 icon.svg 뿐이다).
docs/logo.svg 와 docs/banner.svg 의 그림은 icon.svg 를 옮겨 적은 것이라, 그림을 바꾸면 같이 고친다.
"""
import base64
import io
import os
import shlex
import shutil
import struct
import subprocess
import sys
import tempfile
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
# 트레이는 16~40, 작업 표시줄은 32~64 를 화면 배율(100~250%)에 따라 쓴다. 28 과 56 은 175%, 36 은 225%
SIZES = (16, 20, 24, 28, 32, 36, 40, 48, 56, 64, 256)
NAMES = ("chromium", "chromium-browser", "google-chrome", "chrome")

chrome = shlex.split(os.environ.get("CHROME", "")) or list(filter(None, map(shutil.which, NAMES)))[:1]
if not chrome:
    sys.exit("크롬을 찾지 못했습니다. CHROME=<실행 파일> 로 알려 주세요.")
with open(os.path.join(HERE, "icon.svg"), "rb") as f:
    svg = base64.b64encode(f.read()).decode()


# 창은 늘 512 로 두고 왼쪽 위 n×n 만 자른다(창 크기에 위쪽 틀까지 넣는 크롬은 그리는 자리가 더 작음)
def draw(n):
    with tempfile.TemporaryDirectory() as tmp:
        page, shot = os.path.join(tmp, "p.html"), os.path.join(tmp, "p.png")
        with open(page, "w") as f:
            f.write('<body style="margin:0;background:transparent"><img style="display:block" width=%d height=%d '
                    'src="data:image/svg+xml;base64,%s">' % (n, n, svg))
        subprocess.run([*chrome, "--headless", "--hide-scrollbars", "--force-device-scale-factor=1",
                        "--default-background-color=00000000", "--window-size=512,512",
                        "--user-data-dir=" + os.path.join(tmp, "u"), "--screenshot=" + shot, "file://" + page],
                       check=True, stderr=subprocess.DEVNULL)
        return Image.open(shot).convert("RGBA").crop((0, 0, n, n))


# 256 만 PNG, 나머지는 BMP 로 넣는다
def encode(n):
    image = draw(n)
    if n == 256:
        buf = io.BytesIO()
        image.save(buf, format="PNG")
        return buf.getvalue()
    head = struct.pack("<IiiHHIIiiII", 40, n, n * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    pixels = image.transpose(Image.FLIP_TOP_BOTTOM).tobytes("raw", "BGRA")
    return head + pixels + bytes(((n + 31) // 32) * 4 * n)


images = [encode(n) for n in SIZES]
offset = 6 + 16 * len(SIZES)
out = struct.pack("<HHH", 0, 1, len(SIZES))
for n, data in zip(SIZES, images):
    out += struct.pack("<BBBBHHII", n % 256, n % 256, 0, 0, 1, 32, len(data), offset)
    offset += len(data)
with open(os.path.join(HERE, "..", "src", "JjokPin", "app.ico"), "wb") as f:
    f.write(out + b"".join(images))
