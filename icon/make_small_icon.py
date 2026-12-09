from PIL import Image, ImageDraw, ImageFilter
import sys
big=Image.open(sys.argv[1]).convert('RGB')
BG=(6,33,115)
W,H=big.size
# 遮掉羽毛：筆管上緣直線以上、左緣直線以左的區域全部塗成底色（4 倍超取樣讓邊緣平滑）
S=4
m=Image.new('L',(W*S,H*S),0); d=ImageDraw.Draw(m)
def p(x,y): return (x*S,y*S)
# 上緣 (803,614)->(680,718)，左緣 (680,718)->(737,760)，往外延伸成大多邊形
poly=[p(803+ (803-680)*3, 614-(718-614)*3), p(680-(803-680)*3, 718+(718-614)*3)]
# 左緣方向延伸
poly=[p(803+123*4,614-104*4), p(680,718), p(680-57*0+(-123*4),718+104*4)]
poly=[p(803+123*4,614-104*4), p(681,717), p(737-57*0,760) , p(737-57*6+ -300, 760+42*6+300), p(-500,-500)]
d.polygon(poly,fill=255)
m=m.resize((W,H),Image.LANCZOS)
out=Image.composite(Image.new('RGB',(W,H),BG),big,m)
out.save('big_masked.png')
# 裁成正方形，圓角透明
x0,y0,sz=640,585,540
sq=out.crop((x0,y0,x0+sz,y0+sz))
R=int(sz*0.2)
mk=Image.new('L',(sz*S,sz*S),0); ImageDraw.Draw(mk).rounded_rectangle((0,0,sz*S-1,sz*S-1),R*S,fill=255)
mk=mk.resize((sz,sz),Image.LANCZOS)
sq=sq.convert('RGBA'); sq.putalpha(mk)
sq.save('小icon_修正.png')
