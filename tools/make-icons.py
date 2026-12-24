# 아이콘 만들기: assets/zip/<확장자>.ico (종류마다 다른 색 + 큰 확장자 글자), assets/sgctoys.ico (실행 파일)
# 사용: python tools/make-icons.py [미리보기.png]  (--app이면 sgctoys.ico만)
import io, os, struct, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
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

def hexc(h): return np.array([int(h[i:i+2],16) for i in (0,2,4)],float)
def sq(X,Y,r,n=5): # 둥근 사각형 (초타원)
    return (np.abs(X)**n+np.abs(Y)**n)**(1/n)-r
def ring(X,Y,cy,r,w,h,a): # 위 고리: 오른쪽 아래가 트인 둥근 띠까지의 거리
    x=X-128; xs=x-np.clip(x,-h,h); y=Y-cy; d=np.abs(np.hypot(xs,y)-r); th=np.degrees(np.arctan2(y,xs)); gap=(x>h)&(th>a)&(th<90)
    ex,ey=h+r*np.cos(np.radians(a)),r*np.sin(np.radians(a)); e=np.minimum(np.hypot(x-ex,y-ey),np.hypot(x-h,y-r)); return np.where(gap,e,d)-w/2
def blur(a,r): return np.asarray(Image.fromarray((np.clip(a,0,1)*255).astype('uint8')).filter(ImageFilter.GaussianBlur(r)),float)/255
def app(n):                                         # 파란 유리판 위에 한 줄로 접힌 띠 모양 S. 24px까지는 획을 굵게 하고 빛은 뺀다
    k=4 if n>=96 else 8; S=n*k; u=S/256; y,x=np.mgrid[0:S,0:S]; X=(x+.5)/u; Y=(y+.5)/u; small=n<=24
    R=126 if small else 120; d=sq(X-128,Y-128,R); mask=np.clip(.5-d*u,0,1)
    t=np.clip((X*.45+Y*.9-20)/300,0,1)[...,None]
    a,b,c=map(hexc,('46D0FF','0A74FF','4A2BD8'))
    col=np.where(t<.5,a+(b-a)*t*2,b+(c-b)*(t*2-1))
    g=np.exp(-(((X-70)/110)**2+((Y-34)/80)**2))[...,None]*.30; col=col+(255-col)*g
    if not small: # 유리 테두리: 위쪽이 밝고 아래는 가늘게
        e=np.clip(1+d/2.4,0,1)*(d<0); hi=np.clip((128-Y)/128,0,1)*.75+np.clip((Y-180)/76,0,1)*.28; col=col+(255-col)*(e*hi)[...,None]
        gl=np.clip(1+d/16,0,1)**3*(d<0)*.10; col=col+(255-col)*gl[...,None]
    r,w,h,a=(41,42,9,-8) if small else (39,33,9,-16); cy=128
    U=np.clip(.5-ring(X,Y,cy-r,r,w,h,a)*u,0,1); L=np.clip(.5-ring(256-X,256-Y,cy-r,r,w,h,a)*u,0,1); A=np.maximum(U,L)
    if not small: sh=blur(np.roll(A,round(7*u),0),9*u); col=col*(1-(sh*.34)[...,None])+hexc('08206E')*(sh*.34)[...,None]
    top,bot=hexc('FFFFFF'),hexc('CFE4FF'); v=np.clip((Y-60)/140,0,1)[...,None]; ink=top+(bot-top)*v
    if not small: # 아래 고리가 위 고리 밑으로 들어가는 접힌 자리
        f=blur(U,7*u)*L*np.clip((X-112)/40,0,1)*np.clip(ring(X,Y,cy-r,r,w,h,a)/3+1,0,1)*.55; ink=ink*(1-f[...,None])+hexc('3B63E8')*f[...,None]
        ed=(A-np.roll(A,round(2.2*u),0)).clip(0,1); ink=ink+(255-ink)*(ed*.9)[...,None]
    col=col*(1-A[...,None])+ink*A[...,None]
    out=np.dstack([np.clip(col,0,255),mask*255]).astype('uint8'); pm=out.astype(float); pm[...,:3]*=pm[...,3:]/255
    q=pm.reshape(n,k,n,k,4).mean((1,3)); al=np.maximum(q[...,3:],1e-6); q[...,:3]=q[...,:3]*255/al; return Image.fromarray(np.clip(q+.5,0,255).astype('uint8'),'RGBA')

def save(path, ims):
    data = []
    for im in ims:
        if im.width == 256: b = io.BytesIO(); im.save(b, 'PNG'); data.append(b.getvalue()); continue
        n = im.width; row = im.transpose(Image.FLIP_TOP_BOTTOM).convert('RGBA'); r, g, b, a = row.split()   # 작은 크기는 BMP (오래된 읽기 코드와 csc 호환)
        data.append(struct.pack('<IiiHHIIiiII', 40, n, n * 2, 1, 32, 0, 0, 0, 0, 0, 0) + Image.merge('RGBA', (b, g, r, a)).tobytes() + b'\0' * ((n + 31) // 32 * 4 * n))
    off = 6 + 16 * len(ims); h = struct.pack('<HHH', 0, 1, len(ims))
    for im, b in zip(ims, data): h += struct.pack('<BBBBHHII', im.width % 256, im.width % 256, 0, 0, 1, 32, len(b), off); off += len(b)
    open(path, 'wb').write(h + b''.join(data))

if '--app' in sys.argv: save(os.path.join(ROOT, 'sgctoys.ico'), [app(n) for n in SIZES]); sys.exit()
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
