# -*- coding: utf-8 -*-
"""生成「工厂模式图解」四张 PNG（离线、无第三方绘图库，仅 Pillow）。"""
import math
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

OUT = Path(__file__).resolve().parent
S = 3  # supersampling

FD = Path(r"C:\Windows\Fonts")
FONT_CACHE = {}


def font(size, bold=False):
    key = (size, bold)
    if key not in FONT_CACHE:
        name = "msyhbd.ttc" if bold else "msyh.ttc"
        FONT_CACHE[key] = ImageFont.truetype(str(FD / name), int(size * S))
    return FONT_CACHE[key]


BG = (250, 250, 247)
WHITE = (255, 255, 255)
INK = (30, 41, 59)
MUT = (98, 114, 135)
LINE = (203, 213, 225)

BLUE = (37, 99, 235)
BLUE_BG = (239, 246, 255)
BLUE_LN = (147, 197, 253)

ORANGE = (194, 65, 12)
ORANGE_BG = (255, 247, 237)
ORANGE_LN = (253, 186, 116)

GREEN = (4, 120, 87)
GREEN_BG = (236, 253, 245)
GREEN_LN = (110, 231, 183)

RED = (185, 28, 28)
RED_BG = (254, 242, 242)
RED_LN = (252, 165, 165)

PURPLE = (109, 40, 217)
PURPLE_BG = (245, 243, 255)
PURPLE_LN = (196, 181, 253)


def sc(v):
    return v * S


class Sk:
    def __init__(self, w, h, bg=BG):
        self.w, self.h = w, h
        self.im = Image.new("RGB", (w * S, h * S), bg)
        self.d = ImageDraw.Draw(self.im)

    # ---------- primitives ----------
    def line(self, pts, color=INK, width=2, dash=False, gap=7):
        p = [(sc(x), sc(y)) for x, y in pts]
        if dash:
            for a, b in zip(p, p[1:]):
                x1, y1 = a
                x2, y2 = b
                L = math.hypot(x2 - x1, y2 - y1)
                if L == 0:
                    continue
                ux, uy = (x2 - x1) / L, (y2 - y1) / L
                t = 0.0
                while t < L:
                    e = min(t + sc(9), L)
                    self.d.line(
                        [(x1 + ux * t, y1 + uy * t), (x1 + ux * e, y1 + uy * e)],
                        fill=color,
                        width=max(1, int(width * S)),
                    )
                    t = e + sc(gap)
        else:
            self.d.line(p, fill=color, width=max(1, int(width * S)), joint="curve")

    def head(self, tip, frm, color=INK, size=11, hollow=False):
        tx, ty = sc(tip[0]), sc(tip[1])
        fx, fy = sc(frm[0]), sc(frm[1])
        dx, dy = tx - fx, ty - fy
        L = math.hypot(dx, dy) or 1
        ux, uy = dx / L, dy / L
        px, py = -uy, ux
        s = sc(size)
        base = (tx - ux * s, ty - uy * s)
        pts = [
            (tx, ty),
            (base[0] + px * s * 0.55, base[1] + py * s * 0.55),
            (base[0] - px * s * 0.55, base[1] - py * s * 0.55),
        ]
        self.d.polygon(pts, fill=WHITE if hollow else color, outline=color,
                       width=max(1, int(1.5 * S)) if hollow else 1)
        if hollow:
            self.d.line([(tx, ty), pts[1]], fill=color, width=max(1, int(1.5 * S)))
            self.d.line([(tx, ty), pts[2]], fill=color, width=max(1, int(1.5 * S)))

    def arrow(self, pts, color=INK, width=2, dash=False, hollow=False, size=11, gap=7):
        pts = list(pts)
        if len(pts) < 2:
            return
        self.line(pts[:-1], color=color, width=width, dash=dash)
        # last segment stops a bit before tip
        tip, frm = pts[-1], pts[-2]
        ang = math.atan2(tip[1] - frm[1], tip[0] - frm[0])
        stop = (tip[0] - math.cos(ang) * size, tip[1] - math.sin(ang) * size)
        self.line([frm, stop], color=color, width=width, dash=dash, gap=gap)
        self.head(tip, frm, color=color, size=size, hollow=hollow)

    def text(self, x, y, s, size=16, bold=False, color=INK, anchor="mm", align="center", spacing=0.4):
        self.d.multiline_text(
            (sc(x), sc(y)), s, font=font(size, bold), fill=color,
            anchor=anchor, align=align, spacing=int(sc(size * spacing)),
        )

    def label(self, x, y, s, size=13, color=MUT, bold=False, bg=BG, pad=5):
        f = font(size, bold)
        box = self.d.multiline_textbbox((0, 0), s, font=f, align="center", spacing=int(sc(size * 0.3)))
        w = (box[2] - box[0]) / S + pad * 2
        h = (box[3] - box[1]) / S + pad * 1.2
        self.d.rounded_rectangle(
            [sc(x - w / 2), sc(y - h / 2), sc(x + w / 2), sc(y + h / 2)],
            radius=sc(4), fill=bg,
        )
        self.text(x, y, s, size=size, bold=bold, color=color)

    # ---------- composite ----------
    def box(self, x, y, w, h, name, stereo=None, members=(), fill=WHITE, line=LINE,
            name_size=19, name_color=INK, radius=10, shadow=True):
        if shadow:
            self.d.rounded_rectangle(
                [sc(x), sc(y + 3), sc(x + w), sc(y + h + 3)],
                radius=sc(radius), fill=(238, 238, 233),
            )
        self.d.rounded_rectangle(
            [sc(x), sc(y), sc(x + w), sc(y + h)],
            radius=sc(radius), fill=fill, outline=line, width=max(1, int(1.4 * S)),
        )
        cx = x + w / 2
        heights = []
        if stereo:
            heights.append(18)
        heights.append(name_size * 1.45)
        for _ in members:
            heights.append(14 * 1.55)
        total = sum(heights)
        top = y + h / 2 - total / 2 + 2
        if stereo:
            self.text(cx, top + 9, stereo, size=13, color=MUT)
            top += 18
        self.text(cx, top + name_size * 0.72, name, size=name_size, bold=True, color=name_color, anchor="mm")
        top += name_size * 1.45
        for m in members:
            self.text(x + 14, top + 10, m, size=14, color=MUT, anchor="lm", align="left")
            top += 14 * 1.55

    def badge(self, x, y, text, fg, bg, size=13, padx=8, pady=4):
        f = font(size, True)
        b = self.d.textbbox((0, 0), text, font=f)
        w = (b[2] - b[0]) / S + padx * 2
        h = (b[3] - b[1]) / S + pady * 2
        self.d.rounded_rectangle([sc(x), sc(y), sc(x + w), sc(y + h)], radius=sc(5), fill=bg)
        self.text(x + w / 2, y + h / 2, text, size=size, bold=True, color=fg)
        return w, h

    def header(self, title, subtitle, idx):
        self.text(56, 46, title, size=27, bold=True, color=INK, anchor="lm")
        self.line([(56, 68), (self.w - 56, 68)], color=(226, 232, 240), width=1)
        self.text(56, 88, subtitle, size=14, color=MUT, anchor="lm")
        self.text(self.w - 56, 46, f"RoomKit · 工厂模式图解 {idx}/4", size=12, color=(148, 163, 184), anchor="rm")

    def footer(self):
        self.line([(56, self.h - 34), (self.w - 56, self.h - 34)], color=(226, 232, 240), width=1)
        self.text(56, self.h - 18, "代码位置：Assets/RoomKit", size=11, color=(148, 163, 184), anchor="lm")

    def save(self, name):
        out = OUT / name
        self.im.resize((self.w, self.h), Image.LANCZOS).save(out, optimize=True)
        print("saved", out, f"{self.w}x{self.h}")


# ============================================================ 图 1
def fig1():
    sk = Sk(1400, 700)
    sk.header("工厂模式改变的是「依赖的方向」",
              "调用方从「知道怎么造」变成「知道找谁要」——于是具体类可以被替换，而调用方不用改。", 1)

    # 左：没有工厂
    sk.d.rounded_rectangle([sc(44), sc(128), sc(672), sc(648)], radius=sc(14), fill=WHITE, outline=LINE, width=max(1, int(1.4 * S)))
    sk.text(68, 156, "如果不抽接口", size=20, bold=True, color=RED, anchor="lm")
    sk.text(68, 182, "UIManager 必须自己知道 Resources 路径、预制体、组件校验", size=13, color=MUT, anchor="lm")

    sk.box(186, 226, 344, 72, "UIManager", fill=WHITE)
    sk.box(150, 376, 416, 104, "Resources.LoadAsync + Instantiate\n+ GetComponent<UIView>",
           fill=ORANGE_BG, line=ORANGE_LN, name_size=16, name_color=ORANGE)
    sk.box(186, 536, 344, 64, "Resources / 预制体（磁盘上的真实资源）", fill=WHITE, name_size=15)
    sk.arrow([(358, 298), (358, 376)], color=ORANGE, width=2)
    sk.label(358, 337, "直接调用 Unity API", bg=WHITE)
    sk.arrow([(358, 480), (358, 536)], color=MUT, width=1.6, dash=True)
    sk.label(358, 508, "写死路径 / 资源键", bg=WHITE)
    sk.text(358, 620, "换 Addressables、写 EditMode 测试 → 都得改这个类", size=13, color=RED)

    # 右：有工厂
    sk.d.rounded_rectangle([sc(728), sc(128), sc(1356), sc(648)], radius=sc(14), fill=WHITE, outline=LINE, width=max(1, int(1.4 * S)))
    sk.text(752, 156, "抽出工厂接口之后", size=20, bold=True, color=GREEN, anchor="lm")
    sk.text(752, 182, "UIManager 只认识接口；谁来实现、从哪加载，与它无关", size=13, color=MUT, anchor="lm")

    sk.box(872, 226, 340, 72, "UIManager", fill=WHITE)
    sk.box(852, 372, 380, 84, "IUIViewFactory", stereo="«interface»", fill=GREEN_BG,
           line=GREEN_LN, name_color=GREEN, members=("+ CreateAsync(address, onCreated)",))
    sk.box(768, 522, 236, 88, "ResourcesUIViewFactory", fill=WHITE, name_size=13,
           members=("从 ResLoader 加载预制体", "再 Instantiate 出实例"))
    sk.box(1084, 522, 236, 88, "DelegateUIViewFactory", fill=WHITE, name_size=13,
           members=("查字典，用委托现搭", "不依赖任何资源"))
    sk.arrow([(1042, 298), (1042, 372)], color=INK, width=2)
    sk.label(1042, 335, "字段类型是接口", bg=WHITE)
    sk.arrow([(886, 522), (920, 456)], color=GREEN, width=1.6, dash=True, hollow=True)
    sk.arrow([(1202, 522), (1168, 456)], color=GREEN, width=1.6, dash=True, hollow=True)
    sk.label(912, 492, "implements", size=12, bg=WHITE)
    sk.label(1176, 492, "implements", size=12, bg=WHITE)
    sk.text(1042, 620, "换实现 = 换注册点，UIManager 一行不改", size=13, color=GREEN)

    sk.footer()
    sk.save("01-dependency-direction.png")


# ============================================================ 图 2
def fig2():
    sk = Sk(1500, 840)
    sk.header("三种形态，区别只在「谁来决定造哪个」",
              "简单工厂把判断写在方法里；工厂方法把判断外包给子类；抽象工厂把「一族产品」的创建一起外包。", 2)

    px = [40, 520, 1000]
    for x in px:
        sk.d.rounded_rectangle([sc(x), sc(120), sc(x + 460), sc(760)], radius=sc(14), fill=WHITE, outline=LINE, width=max(1, int(1.3 * S)))

    # --- 简单工厂
    x = px[0]
    sk.text(x + 24, 150, "① 简单工厂", size=21, bold=True, color=INK, anchor="lm")
    sk.text(x + 24, 176, "一个方法 / 一张表里做分支", size=13, color=MUT, anchor="lm")
    sk.box(x + 28, 250, 150, 60, "Client", fill=WHITE, name_size=16)
    sk.box(x + 226, 220, 196, 124, "ViewFactory", fill=BLUE_BG, line=BLUE_LN, name_color=BLUE,
           members=("+ Create(string type)", "（内部 switch 选类）"))
    sk.box(x + 28, 468, 150, 58, "PanelView", fill=WHITE, name_size=15)
    sk.box(x + 226, 468, 150, 58, "PopupView", fill=WHITE, name_size=15)
    sk.arrow([(x + 178, 280), (x + 226, 280)], color=INK, width=2)
    sk.arrow([(x + 292, 344), (x + 118, 468)], color=MUT, width=1.6, dash=True)
    sk.arrow([(x + 322, 344), (x + 300, 468)], color=MUT, width=1.6, dash=True)
    sk.label(x + 236, 402, "new / return", size=12, bg=WHITE)
    sk.text(x + 230, 566, "工厂返回 UIView，调用方只认接口", size=12, color=MUT, anchor="lm")
    sk.text(x + 230, 640, "加一种视图 → 改工厂分支", size=13, color=RED, anchor="lm")
    sk.text(x + 230, 666, "违反开闭，但胜在最短", size=13, color=MUT, anchor="lm")
    sk.badge(x + 230, 704, "产品少、分支稳定时够用", MUT, (241, 245, 249))

    # --- 工厂方法
    x = px[1]
    sk.text(x + 24, 150, "② 工厂方法", size=21, bold=True, color=INK, anchor="lm")
    sk.text(x + 24, 176, "每个实现类负责一种创建方式", size=13, color=MUT, anchor="lm")
    sk.box(x + 28, 250, 140, 60, "Client", fill=WHITE, name_size=16)
    sk.box(x + 206, 196, 226, 136, "IUIViewFactory", stereo="«interface»", fill=GREEN_BG, line=GREEN_LN,
           name_color=GREEN, members=("+ CreateAsync(address,", "      onCreated)"))
    sk.box(x + 28, 404, 190, 66, "ResourcesUIViewFactory", fill=WHITE, name_size=11)
    sk.box(x + 244, 404, 190, 66, "DelegateUIViewFactory", fill=WHITE, name_size=11)
    sk.box(x + 143, 552, 174, 54, "UIView（产物）", fill=WHITE, name_size=15)
    sk.arrow([(x + 168, 280), (x + 206, 280)], color=INK, width=2)
    sk.label(x + 187, 262, "持有", size=11, bg=WHITE)
    sk.arrow([(x + 140, 404), (x + 252, 332)], color=GREEN, width=1.6, dash=True, hollow=True)
    sk.arrow([(x + 330, 404), (x + 320, 332)], color=GREEN, width=1.6, dash=True, hollow=True)
    sk.label(x + 178, 378, "implements", size=11, bg=WHITE)
    sk.arrow([(x + 240, 470), (x + 240, 552)], color=MUT, width=1.6, dash=True)
    sk.label(x + 240, 512, "creates", size=12, bg=WHITE)
    sk.text(x + 230, 640, "新增创建方式 = 新增实现类", size=13, color=GREEN, anchor="lm")
    sk.text(x + 230, 666, "调用方零改动", size=13, color=MUT, anchor="lm")
    sk.badge(x + 230, 704, "本项目采用的就是这一档", GREEN, GREEN_BG)

    # --- 抽象工厂
    x = px[2]
    sk.text(x + 24, 150, "③ 抽象工厂", size=21, bold=True, color=INK, anchor="lm")
    sk.text(x + 24, 176, "一族产品的创建一起外包", size=13, color=MUT, anchor="lm")
    sk.box(x + 24, 250, 128, 60, "Client", fill=WHITE, name_size=16)
    sk.box(x + 166, 196, 256, 140, "IGameFactory", stereo="«interface»", fill=PURPLE_BG, line=PURPLE_LN,
           name_color=PURPLE, name_size=20,
           members=("+ CreateUI() : UIView", "+ CreateAssets()", "      : IAssetProvider"))
    sk.box(x + 30, 398, 170, 90, "正式实现", fill=WHITE, name_size=15,
           members=("UI : Resources", "Res : Addressables"))
    sk.box(x + 240, 398, 170, 90, "测试实现", fill=WHITE, name_size=15,
           members=("UI : Delegate", "Res : Fake"))
    sk.box(x + 30, 566, 170, 54, "UIView", fill=WHITE, name_size=15)
    sk.box(x + 240, 566, 170, 54, "IAssetProvider", fill=WHITE, name_size=13)
    sk.arrow([(x + 152, 280), (x + 166, 280)], color=INK, width=2)
    sk.arrow([(x + 115, 398), (x + 224, 336)], color=PURPLE, width=1.6, dash=True, hollow=True)
    sk.arrow([(x + 325, 398), (x + 348, 336)], color=PURPLE, width=1.6, dash=True, hollow=True)
    sk.label(x + 170, 372, "implements", size=11, bg=WHITE)
    sk.arrow([(x + 115, 488), (x + 115, 566)], color=MUT, width=1.6, dash=True)
    sk.arrow([(x + 325, 488), (x + 325, 566)], color=MUT, width=1.6, dash=True)
    sk.label(x + 115, 528, "creates", size=12, bg=WHITE)
    sk.label(x + 325, 528, "creates", size=12, bg=WHITE)
    sk.text(x + 230, 640, "整套实现一起换", size=13, color=GREEN, anchor="lm")
    sk.text(x + 230, 666, "资源后端切 Addressables 时最值钱", size=12, color=MUT)
    sk.badge(x + 230, 704, "接口变多，产品单一时是负担", MUT, (241, 245, 249))

    sk.footer()
    sk.save("02-three-forms.png")


# ============================================================ 图 3
def fig3():
    sk = Sk(1500, 920)
    sk.header("本项目落地：UIManager 与「怎么造 UI」解耦",
              "接口 IUIViewFactory 是分界线：左边是管理与生命周期，右边是资源与创建。", 3)

    sk.box(64, 120, 380, 104, "Game.Init(provider, uiFactory)",
           stereo="组合根 · 唯一装配点",
           fill=ORANGE_BG, line=ORANGE_LN, name_color=ORANGE, name_size=18,
           members=("外部传入 → RegisterValue", "未传 → 默认 ResourcesUIViewFactory"))
    sk.box(64, 316, 326, 116, "UIManager", fill=WHITE,
           members=("- _factory : IUIViewFactory", "+ Open(address, layer)", "+ 管缓存 / 栈 / 返回键"))
    sk.box(470, 300, 400, 124, "IUIViewFactory", stereo="«interface»", fill=GREEN_BG,
           line=GREEN_LN, name_color=GREEN, name_size=22,
           members=("+ CreateAsync(address,", "      Action<UIView> onCreated)"))
    sk.box(970, 300, 380, 124, "UIView : MonoBehaviour", fill=WHITE,
           members=("+ OnCreate / OnOpen", "+ OnRefresh / OnClose"))

    sk.box(470, 500, 400, 120, "ResourcesUIViewFactory", fill=WHITE, name_size=18,
           members=("LoadAsync<GameObject> → Instantiate", "→ GetComponent<UIView> 校验"))
    sk.box(470, 664, 400, 120, "DelegateUIViewFactory", fill=WHITE, name_size=18,
           members=("Dictionary<address, Func<UIView>>", "+ Register(address, builder)"))
    sk.box(64, 500, 326, 100, "ResLoader", fill=WHITE, members=("引用计数 / keep 常驻",))
    sk.box(64, 664, 326, 100, "DemoBootstrap", fill=WHITE,
           members=("factory.Register(", "  PanelAddress, BuildPanel)"))

    # Game.Init -> interface (registers)
    sk.arrow([(250, 224), (560, 300)], color=ORANGE, width=1.8, dash=True)
    sk.label(410, 246, "注册 IUIViewFactory", size=13, color=ORANGE, bg=BG)

    # UIManager -> interface
    sk.arrow([(390, 368), (470, 368)], color=INK, width=2)
    sk.label(430, 350, "持有", size=12, bg=WHITE)

    # interface -> UIView
    sk.arrow([(870, 362), (970, 362)], color=MUT, width=1.8, dash=True)
    sk.label(920, 344, "«create» 产物", size=12, bg=WHITE)

    # resources implements
    sk.arrow([(670, 500), (670, 424)], color=GREEN, width=1.8, dash=True, hollow=True)
    sk.label(700, 462, "implements", size=12, bg=WHITE)

    # delegate implements (route right, avoid crossing the left side)
    sk.arrow([(870, 704), (930, 704), (930, 440), (830, 440), (830, 424)],
             color=GREEN, width=1.8, dash=True, hollow=True)

    # resloader uses
    sk.arrow([(470, 550), (390, 550)], color=MUT, width=1.6, dash=True)
    sk.label(430, 532, "«use»", size=12, bg=WHITE)

    # demo registers
    sk.arrow([(390, 714), (470, 714)], color=MUT, width=1.6, dash=True)
    sk.label(430, 696, "Register", size=12, bg=WHITE)

    # legend / takeaway strip
    sk.d.rounded_rectangle([sc(1000), sc(118), sc(1440), sc(232)], radius=sc(10),
                           fill=(248, 250, 252), outline=LINE, width=max(1, int(1.2 * S)))
    sk.text(1022, 138, "图例", size=12, bold=True, color=MUT, anchor="lm")
    sk.arrow([(1022, 166), (1074, 166)], color=INK, width=1.6, size=9)
    sk.text(1090, 166, "实线：持有 / 调用", size=11, color=MUT, anchor="lm")
    sk.arrow([(1022, 192), (1074, 192)], color=GREEN, width=1.6, dash=True, size=9)
    sk.text(1090, 192, "虚线：注册 / 创建 / 实现", size=11, color=MUT, anchor="lm")
    sk.arrow([(1022, 218), (1074, 218)], color=GREEN, width=1.6, dash=True, hollow=True, size=9)
    sk.text(1090, 218, "空心三角：UML 实现（implements）", size=11, color=MUT, anchor="lm")

    sk.d.rounded_rectangle([sc(64), sc(812), sc(1436), sc(868)], radius=sc(8), fill=(240, 249, 255))
    sk.text(86, 840, "编译器守住的边界：UIManager 的字段类型是接口 → 它写不出 Resources.Load / Instantiate，想绕开工厂都绕不过去。",
            size=14, color=(30, 64, 175), anchor="lm")

    sk.footer()
    sk.save("03-project-class-diagram.png")


# ============================================================ 图 4
def fig4():
    W = 1500
    sk = Sk(W, 940)
    sk.header("一次 Open 的调用时序：工厂是唯一的创建入口",
              "异步加载被包在工厂里，UIManager 只关心「拿到 view 之后怎么管」。", 4)

    xs = {"Bootstrap": 120, "UIManager": 420, "Factory": 760, "ResLoader": 1060, "Provider": 1350}
    heads = {
        "Bootstrap": ("DemoBootstrap", 200),
        "UIManager": ("UIManager", 200),
        "Factory": ("ResourcesUIViewFactory", 250),
        "ResLoader": ("ResLoader", 180),
        "Provider": ("IAssetProvider", 200),
    }
    for k, (name, w) in heads.items():
        x = xs[k]
        sk.d.rounded_rectangle([sc(x - w / 2), sc(128), sc(x + w / 2), sc(192)],
                               radius=sc(9), fill=BLUE_BG, outline=BLUE_LN, width=max(1, int(1.3 * S)))
        sk.text(x, 160, name, size=15, bold=True, color=(30, 58, 138))
        sk.line([(x, 192), (x, 782)], color=(148, 163, 184), width=1.4, dash=True, gap=6)

    def msg(a, b, y, text, dashed=False, color=INK, label_off=-18, size=14):
        x1, x2 = xs[a], xs[b]
        sk.arrow([(x1, y), (x2, y)], color=color, width=1.9, dash=dashed)
        sk.label((x1 + x2) / 2, y + label_off, text, size=size, bg=BG)

    def selfmsg(a, y, text, size=13):
        x = xs[a]
        pts = [(x, y), (x + 40, y), (x + 40, y + 26), (x, y + 26)]
        sk.line(pts, color=INK, width=1.7)
        sk.head((x, y + 26), (x + 40, y + 26), size=9)
        sk.text(x + 50, y + 13, text, size=size, color=INK, anchor="lm", align="left")

    msg("Bootstrap", "UIManager", 250, "Open(\"DemoPanel\", args, Popup)")
    selfmsg("UIManager", 292, "查 _cache / _opening，未命中")
    msg("UIManager", "Factory", 362, "CreateAsync(address, onCreated)", color=BLUE)
    msg("Factory", "ResLoader", 414, "LoadAsync<GameObject>(key)")
    msg("ResLoader", "Provider", 466, "LoadAsync<T>(key, callback)")
    msg("Provider", "ResLoader", 516, "prefab（异步回调）", dashed=True, color=MUT, label_off=-16)
    msg("ResLoader", "Factory", 562, "prefab（转发回调）", dashed=True, color=MUT, label_off=-16)
    selfmsg("Factory", 604, "Instantiate + 校验 UIView", size=12)
    msg("Factory", "UIManager", 672, "onCreated(view)  /  失败传 null", dashed=True, color=GREEN, label_off=-16)
    selfmsg("UIManager", 710, "SetParent / OnCreate / 入缓存")
    selfmsg("UIManager", 756, "PushToLayer → view.OnOpen(args)")

    sk.d.rounded_rectangle([sc(56), sc(796), sc(1444), sc(884)], radius=sc(10), fill=(240, 253, 244),
                           outline=GREEN_LN, width=max(1, int(1.2 * S)))
    sk.text(76, 818, "工厂接口的三条契约（本项目就是这么写的）", size=14, bold=True, color=GREEN, anchor="lm")
    sk.text(76, 846, "① 一次调用恰好一次回调（成功或失败）", size=12.5, color=(22, 101, 52), anchor="lm")
    sk.text(536, 846, "② 失败回 null，不抛异常 → UIManager 直接 return", size=12.5, color=(22, 101, 52), anchor="lm")
    sk.text(1010, 846, "③ 只负责造：缓存 / 销毁 / 层级归 UIManager", size=12.5, color=(22, 101, 52), anchor="lm")
    sk.text(76, 870, "另一种实现 DelegateUIViewFactory 跳过 4–7：查字典 builder() → 回调，UIManager 完全无感。",
            size=12, color=(22, 101, 52), anchor="lm")

    sk.footer()
    sk.save("04-sequence.png")


if __name__ == "__main__":
    fig1()
    fig2()
    fig3()
    fig4()
