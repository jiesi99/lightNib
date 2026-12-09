# 用法：python make_small_icon_2026_1208.py 大ICON_2026_1208.png 小icon_2026_1208.png 452.5 612.5 577.5 717.5 40 575 560
# 依「小ICON_裁切示意.png」：沿筆夾上端 A-B 直線切掉羽毛（塗成底色），再裁出筆尖（x0 y0 邊長），四角圓角透明
from PIL import Image, ImageDraw
import sys
src, out = sys.argv[1], sys.argv[2]
ax, ay, bx, by = map(float, sys.argv[3:7])
x0, y0, sz = map(int, sys.argv[7:10])
big = Image.open(src).convert('RGB')
W, H = big.size
S = 4
# 直線 A-B 往兩端延長，線的右上方（羽毛那一側）全部塗成底色
dx, dy = bx - ax, by - ay
k = 10
p1 = (ax - dx * k, ay - dy * k); p2 = (bx + dx * k, by + dy * k)
nx, ny = dy, -dx   # 指向右上方的法線
far = 50
poly = [p1, p2, (p2[0] + nx * far, p2[1] + ny * far), (p1[0] + nx * far, p1[1] + ny * far)]
m = Image.new('L', (W * S, H * S), 0)
ImageDraw.Draw(m).polygon([(x * S, y * S) for x, y in poly], fill=255)
m = m.resize((W, H), Image.LANCZOS)
bg = Image.new('RGB', (W, H), (1, 120, 229))
cut = Image.composite(bg, big, m)
sq = cut.crop((x0, y0, x0 + sz, y0 + sz))
R = int(sz * 0.2)
mk = Image.new('L', (sz * S, sz * S), 0)
ImageDraw.Draw(mk).rounded_rectangle((0, 0, sz * S - 1, sz * S - 1), R * S, fill=255)
mk = mk.resize((sz, sz), Image.LANCZOS)
sq = sq.convert('RGBA'); sq.putalpha(mk)
sq.save(out)
