# 아이콘 만들기: assets/zip/<확장자>.ico (종류마다 다른 색 + 큰 확장자 글자), assets/sgctoys.ico (실행 파일)
# 사용: python tools/make-icons.py [미리보기.png]
import io, os, struct, sys
from PIL import Image, ImageDraw, ImageFont
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets')
SIZES = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]; K = 8
COLORS = {
    'zip': '0067C0', 'zipx': '3F51B5', '7z': '2F3640', 'rar': '8E24AA', 'alz': '2E9E44', 'egg': 'F07800',
    'tar': '795548', 'gz': 'D32F2F', 'tgz': 'B71C1C', 'bz2': '00897B', 'bz': '00897B', 'tbz': '00695C', 'tbz2': '00695C',
    'xz': 'D81B60', 'txz': 'AD1457', 'zst': '0097A7', 'tzst': '006978', 'lzma': '6D4C41', 'tlz': '5D4037', 'lz': '827717', 'z': '607D8B',
    'cab': 'B26A00', 'lzh': '5E9A1E', 'lha': '4B7F12', '001': '455A64', 'iso': '5E35B1', 'cbz': '1E88E5', 'cpio': '9E6B4A', 'rpm': 'C62828', 'deb': 'C2185B', 'xar': '7B6CC4',
}
# 16·20px용 3×5 점 글꼴
PX = dict(zip('0123456789ABCDEGHILMOPRSTXZ', '757 262 717 717 557 747 747 711 757 757 257 656 347 656 747 347 557 727 447 575 757 757 656 347 727 552 717'.split()))
PX = {'0':'75557','1':'26227','2':'71747','7':'71122','A':'25755','B':'65656','C':'34443','D':'65556','E':'74647','G':'34553','H':'55755','I':'72227','L':'44447','M':'57755','O':'75557','P':'65644','R':'65655','S':'34216','T':'72222','X':'55255','Z':'71247'}
rgb = lambda h: tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))
mix = lambda a, b, t: tuple(round(x + (y - x) * t) for x, y in zip(a, b))

def draw(n, label, col):
    S = n * K; im = Image.new('RGBA', (S, S)); d = ImageDraw.Draw(im); u = S / 256.0; small = n <= 20
    px = lambda v: round(v * u / K) * K
    dark, top = mix(col, (0, 0, 0), .32), mix(col, (255, 255, 255), .22); w = (255, 255, 255, 255)
    x0, x1 = (0, 256) if small else (8, 248)
    rr = lambda b, r, c: d.rounded_rectangle([px(b[0]), px(b[1]), px(b[2]) - 1, px(b[3]) - 1], r * u, fill=c)
    rr((x0, 20, 118, 110), 18, dark); rr((x0, 44, x1, 130), 18, dark)
    y0 = 78 if small else 76; mask = Image.new('L', (S, S)); ImageDraw.Draw(mask).rounded_rectangle([px(x0), px(y0), px(x1) - 1, px(236) - 1], 20 * u, fill=255)
    g = Image.new('RGBA', (1, S))
    for y in range(S): g.putpixel((0, y), mix(top, col, min(1, max(0, (y / u - y0) / 130))) + (255,))
    im.paste(g.resize((S, S)), (0, 0), mask)
    if n >= 32:                                     # 앞판 위쪽 가장자리의 지퍼
        x, i = 126, 0
        while x < 214: d.rounded_rectangle([x * u, (49 + 9 * (i % 2)) * u, (x + 8) * u, (58 + 9 * (i % 2)) * u], 1.5 * u, fill=w); x += 9; i += 1
        d.rounded_rectangle([214 * u, 46 * u, 238 * u, 70 * u], 6 * u, fill=w)
    t = label.upper()
    if small:
        wpx = len(t) * 4 - 1; sx = (n - wpx) // 2; top_, bot = round(y0 * n / 256), round(236 * n / 256); sy = top_ + (bot - top_ - 5 + 1) // 2
        for k, ch in enumerate(t):
            for r, v in enumerate(PX[ch]):
                for c in range(3):
                    if int(v) >> (2 - c) & 1: d.rectangle([(sx + k * 4 + c) * K, (sy + r) * K, (sx + k * 4 + c + 1) * K - 1, (sy + r + 1) * K - 1], fill=w)
    else:
        sz = 150
        while True:
            f = ImageFont.truetype('C:/Windows/Fonts/segoeuib.ttf', max(8, round(sz * u))); b = d.textbbox((0, 0), t, font=f)
            if (b[2] - b[0]) / u <= 218 and (b[3] - b[1]) / u <= 104: break
            sz -= 2
        d.text((128 * u - (b[0] + b[2]) / 2, 157 * u - (b[1] + b[3]) / 2), t, font=f, fill=w)
    return im.resize((n, n), Image.BOX if small else Image.LANCZOS)

def app(n):                                         # 트레이와 같은 파란 "S"
    S = n * K; im = Image.new('RGBA', (S, S)); d = ImageDraw.Draw(im); i = S * .04
    d.rounded_rectangle([i, i, S - i, S - i], S / 5, fill=(0, 95, 184, 255)); f = ImageFont.truetype('C:/Windows/Fonts/segoeuib.ttf', round(S * .72)); b = d.textbbox((0, 0), 'S', font=f)
    d.text((S / 2 - (b[0] + b[2]) / 2, S / 2 - (b[1] + b[3]) / 2), 'S', font=f, fill='white'); return im.resize((n, n), Image.LANCZOS)

def save(path, ims):
    data = []
    for im in ims:
        if im.width == 256: b = io.BytesIO(); im.save(b, 'PNG'); data.append(b.getvalue()); continue
        n = im.width; row = im.transpose(Image.FLIP_TOP_BOTTOM).convert('RGBA'); r, g, b, a = row.split()   # 작은 크기는 BMP (오래된 읽기 코드와 csc 호환)
        data.append(struct.pack('<IiiHHIIiiII', 40, n, n * 2, 1, 32, 0, 0, 0, 0, 0, 0) + Image.merge('RGBA', (b, g, r, a)).tobytes() + b'\0' * ((n + 31) // 32 * 4 * n))
    off = 6 + 16 * len(ims); h = struct.pack('<HHH', 0, 1, len(ims))
    for im, b in zip(ims, data): h += struct.pack('<BBBBHHII', im.width % 256, im.width % 256, 0, 0, 1, 32, len(b), off); off += len(b)
    open(path, 'wb').write(h + b''.join(data))

os.makedirs(os.path.join(ROOT, 'zip'), exist_ok=True); all_ = {}
for e, c in COLORS.items(): all_[e] = [draw(n, e, rgb(c)) for n in SIZES]; save(os.path.join(ROOT, 'zip', e + '.ico'), all_[e])
a = [app(n) for n in SIZES]; save(os.path.join(ROOT, 'sgctoys.ico'), a)
if len(sys.argv) > 1:
    pv = Image.new('RGB', (1130, 700), 'white'); ImageDraw.Draw(pv).rectangle([0, 560, 1130, 700], fill=(32, 32, 32))
    for i, e in enumerate(COLORS): im = all_[e][7]; pv.paste(im, (10 + i % 11 * 101, 5 + i // 11 * 100), im)
    im = a[7]; pv.paste(im, (10 + 9 * 101, 205), im)
    for r, y in ((0, 310), (1, 345), (2, 380), (3, 420), (5, 470), (3, 570), (0, 620)):
        for i, e in enumerate(COLORS):
            im = all_[e][r]; x = 10 + i * max(im.width + 4, 22)
            if x < 1080: pv.paste(im, (x, y), im)
    for i, e in enumerate(('zip', '7z', 'zipx')): z = all_[e][0].resize((96, 96), Image.NEAREST); pv.paste(z, (780 + i * 110, 590), z)
    pv.save(sys.argv[1])
