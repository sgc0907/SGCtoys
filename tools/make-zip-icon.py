# ZipDeck 압축 파일 아이콘(assets/zipdeck.ico) 만들기. 크기마다 따로 그려서 작게 봐도 또렷하게
import io, struct, sys
from PIL import Image, ImageDraw
SIZES = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
K = 8

def draw(n):
    S = n * K; im = Image.new('RGBA', (S, S)); d = ImageDraw.Draw(im); u = S / 256.0
    px = lambda v: round(v * u / K) * K            # 작은 크기에서도 가장자리가 픽셀에 맞게
    R = lambda b, r, c: d.rounded_rectangle([px(b[0]), px(b[1]), px(b[2]) - 1, px(b[3]) - 1], r * u, fill=c)
    # 폴더 뒤판(탭) + 앞판
    R((12, 36, 124, 120), 20, (0, 78, 152, 255))
    R((12, 58, 244, 130), 20, (0, 78, 152, 255))
    mask = Image.new('L', (S, S)); ImageDraw.Draw(mask).rounded_rectangle([px(12), px(74), px(244) - 1, px(224) - 1], 22 * u, fill=255)
    top, bot = (72, 168, 240), (0, 103, 192)
    g = Image.new('RGBA', (1, S))
    for y in range(S):
        t = min(1, max(0, (y / u - 74) / 150)); g.putpixel((0, y), tuple(round(a + (b - a) * t) for a, b in zip(top, bot)) + (255,))
    im.paste(g.resize((S, S)), (0, 0), mask)
    # 지퍼
    w, x0 = (255, 255, 255, 255), 150
    if n <= 24:
        p = K; cx = round(x0 * u / K) * K         # 2픽셀 너비, 한 픽셀씩 엇갈린 이빨
        y = px(74); i = 0
        while y < px(150):
            d.rectangle([cx + (i % 2) * p, y, cx + (i % 2) * p + p - 1, y + p - 1], fill=w); y += p; i += 1
        d.rectangle([cx - (p if n >= 20 else 0), px(150), cx + 2 * p + (p if n >= 20 else 0) - 1, px(150) + max(3, round(n * .2)) * p - 1], fill=w)
    else:
        y, i = 80, 0
        while y < 146:
            x = x0 + (0 if i % 2 else 17)
            d.rounded_rectangle([x * u, y * u, (x + 17) * u, (y + 9) * u], 2 * u, fill=w); y += 11; i += 1
        d.rounded_rectangle([(x0 - 4) * u, 148 * u, (x0 + 38) * u, 204 * u], 11 * u, fill=w)
        d.rounded_rectangle([(x0 + 9) * u, 172 * u, (x0 + 25) * u, 194 * u], 6 * u, fill=(0, 103, 192, 255))
    return im.resize((n, n), Image.LANCZOS if n > 24 else Image.BOX)

out = sys.argv[1]; ims = [draw(n) for n in SIZES]; data = []
for im in ims:
    b = io.BytesIO(); im.save(b, 'PNG'); data.append(b.getvalue())
off = 6 + 16 * len(ims); head = struct.pack('<HHH', 0, 1, len(ims))
for n, b in zip(SIZES, data):
    head += struct.pack('<BBBBHHII', n % 256, n % 256, 0, 0, 1, 32, len(b), off); off += len(b)
open(out, 'wb').write(head + b''.join(data))
if len(sys.argv) > 2:                             # 미리보기
    pv = Image.new('RGB', (1150, 560), 'white'); ImageDraw.Draw(pv).rectangle([0, 280, 1150, 560], fill=(32, 32, 32))
    for r in (0, 280):
        x = 10
        for n, im in zip(SIZES, ims):
            if n <= 128: pv.paste(im, (x, r + 10), im); x += n + 14
        x = 10
        for i in (0, 2, 3): z = ims[i].resize((SIZES[i] * (6 if i < 3 else 4),) * 2, Image.NEAREST); pv.paste(z, (x, r + 145), z) ; x += z.width + 20
        big = ims[-1]; pv.paste(big, (870, r + 10), big)
    pv.save(sys.argv[2])
