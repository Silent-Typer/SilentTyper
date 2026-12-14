"""Renders 20 candidate SilentTyper icons plus a numbered contact sheet.

Run:  python packaging/icon_options.py
Output: docs/icon-options/option-01.png ... option-20.png and contact-sheet.png
"""
from pathlib import Path
import math
from PIL import Image, ImageDraw, ImageFilter, ImageChops, ImageFont

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "docs" / "icon-options"
N = 2048  # supersampled canvas
RENDER_SIZE = 512  # final size returned by each design


def rgb(h):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def P(x):  # normalized -> pixels
    return x * N


def grad(c1, c2, angle=45):
    base = Image.linear_gradient("L").resize((N * 2, N * 2)).rotate(angle, resample=Image.BICUBIC)
    o = N // 2
    mask = base.crop((o, o, o + N, o + N))
    return Image.composite(Image.new("RGBA", (N, N), rgb(c2) + (255,)), Image.new("RGBA", (N, N), rgb(c1) + (255,)), mask)


def radial(c_in, c_out, cx=0.5, cy=0.5, r=0.7):
    m = Image.radial_gradient("L").resize((int(P(r) * 2), int(P(r) * 2)))
    full = Image.new("L", (N, N), 255)
    full.paste(m, (int(P(cx) - P(r)), int(P(cy) - P(r))))
    return Image.composite(Image.new("RGBA", (N, N), rgb(c_out) + (255,)), Image.new("RGBA", (N, N), rgb(c_in) + (255,)), full)


class Icon:
    def __init__(self, bg, glow=None):
        self.tile = Image.new("L", (N, N), 0)
        ImageDraw.Draw(self.tile).rounded_rectangle((P(.06), P(.06), P(.94), P(.94)), radius=P(.225), fill=255)
        self.img = bg if isinstance(bg, Image.Image) else Image.new("RGBA", (N, N), rgb(bg) + (255,))
        if glow:
            g = Image.new("L", (N, N), 0)
            ImageDraw.Draw(g).ellipse((P(.05), P(.0), P(.75), P(.7)), fill=110)
            g = g.filter(ImageFilter.GaussianBlur(P(.12)))
            self.img = Image.composite(Image.new("RGBA", (N, N), rgb(glow) + (255,)), self.img, g)

    def _mask(self, fn):
        m = Image.new("L", (N, N), 0)
        fn(ImageDraw.Draw(m))
        return m

    def add(self, fn, fill, alpha=255, blend=None):
        m = self._mask(fn)
        if alpha < 255:
            m = m.point(lambda v: v * alpha // 255)
        layer = fill if isinstance(fill, Image.Image) else Image.new("RGBA", (N, N), rgb(fill) + (255,))
        if blend == "screen":
            layer = ImageChops.screen(self.img.convert("RGB"), layer.convert("RGB")).convert("RGBA")
        elif blend == "multiply":
            layer = ImageChops.multiply(self.img.convert("RGB"), layer.convert("RGB")).convert("RGBA")
        self.img = Image.composite(layer, self.img, m)

    def shadow(self, fn, strength=110, blur=.03, dy=.015):
        m = self._mask(fn).point(lambda v: v * strength // 255).filter(ImageFilter.GaussianBlur(P(blur)))
        m = ImageChops.offset(m, 0, int(P(dy)))
        self.img = Image.composite(Image.new("RGBA", (N, N), (0, 0, 0, 255)), self.img, m)

    def cursor(self, x, y0, y1, color="#FFFFFF", w=.036, alpha=240):
        self.add(lambda d: d.rounded_rectangle((P(x), P(y0), P(x + w), P(y1)), radius=P(w / 2), fill=255), color, alpha)

    def done(self):
        out = self.img.copy()
        out.putalpha(self.tile)
        return out.resize((RENDER_SIZE, RENDER_SIZE), Image.LANCZOS)


def ell(cx, cy, r):
    return lambda d: d.ellipse((P(cx - r), P(cy - r), P(cx + r), P(cy + r)), fill=255)


def ring(cx, cy, r, w):
    return lambda d: d.ellipse((P(cx - r), P(cy - r), P(cx + r), P(cy + r)), outline=255, width=int(P(w)))


def poly(pts):
    return lambda d: d.polygon([(P(x), P(y)) for x, y in pts], fill=255)


def rrect(x0, y0, x1, y1, r):
    return lambda d: d.rounded_rectangle((P(x0), P(y0), P(x1), P(y1)), radius=P(r), fill=255)


def ngon(cx, cy, r, n, rot=-90):
    return [(cx + r * math.cos(math.radians(rot + i * 360 / n)), cy + r * math.sin(math.radians(rot + i * 360 / n))) for i in range(n)]


# ---------------------------------------------------------------- designs
def o1():  # Current: layered trio, night
    i = Icon(grad("#0F1229", "#2A1B54", -45), glow="#6D5BD0")
    i.add(ell(.36, .43, .195), grad("#2DD4BF", "#2563EB", 35), blend="screen")
    i.add(poly([(.525, .37), (.71, .55), (.525, .735), (.34, .55)]), grad("#7C3AED", "#DB2777", -30), blend="screen")
    i.add(poly(ngon(.445, .59, .1, 3)), grad("#FBBF24", "#F97316", 70), 240)
    i.cursor(.77, .32, .68)
    return i.done()


def o2():  # Bauhaus trio on cream
    i = Icon("#F3EBDD")
    i.add(ell(.37, .42, .19), "#1F3A5F")
    i.add(poly([(.53, .36), (.71, .54), (.53, .72), (.35, .54)]), "#D9583B", 235, blend="multiply")
    i.add(poly(ngon(.44, .6, .1, 3)), "#E9B44C")
    i.cursor(.77, .32, .68, "#1F3A5F")
    return i.done()


def o3():  # Offset rings, sunset on black
    i = Icon("#0B0B0F")
    i.add(ring(.42, .5, .25, .05), grad("#FF7A59", "#FFB86B", 90))
    i.add(ring(.5, .5, .25, .05), grad("#E64980", "#FF7A59", 90), blend="screen")
    i.add(ring(.58, .5, .25, .05), grad("#7950F2", "#E64980", 90), blend="screen")
    return i.done()


def o4():  # Isometric keycap cube
    i = Icon(grad("#1E1B4B", "#312E81", -45))
    c, s = (.5, .5), .22
    top = [(c[0], c[1] - s), (c[0] + s * .87, c[1] - s / 2), (c[0], c[1]), (c[0] - s * .87, c[1] - s / 2)]
    left = [(c[0] - s * .87, c[1] - s / 2), (c[0], c[1]), (c[0], c[1] + s), (c[0] - s * .87, c[1] + s / 2)]
    right = [(c[0], c[1]), (c[0] + s * .87, c[1] - s / 2), (c[0] + s * .87, c[1] + s / 2), (c[0], c[1] + s)]
    i.shadow(poly(top + right[1:] + left[2:]), 140, .04, .04)
    i.add(poly(top), grad("#C4B5FD", "#A78BFA", 0))
    i.add(poly(left), grad("#7C3AED", "#5B21B6", 90))
    i.add(poly(right), grad("#22D3EE", "#0891B2", 90))
    return i.done()


def o5():  # Single mint keycap with engraved cursor
    i = Icon(grad("#1C1F24", "#2B3038", -45))
    i.shadow(rrect(.22, .24, .78, .8, .11), 160, .04, .035)
    i.add(rrect(.22, .24, .78, .8, .11), grad("#6EE7B7", "#10B981", -60))
    i.add(rrect(.28, .27, .72, .69, .08), grad("#A7F3D0", "#6EE7B7", -60))
    i.cursor(.482, .37, .6, "#064E3B", .036, 230)
    return i.done()


def o6():  # Hexagon cube illusion, pastel
    i = Icon("#FAF7F2")
    c, r = (.5, .5), .27
    h = ngon(*c, r, 6, -90)
    i.add(poly([c, h[5], h[0], h[1]]), "#F9C6C9")
    i.add(poly([c, h[1], h[2], h[3]]), "#B5D8F7")
    i.add(poly([c, h[3], h[4], h[5]]), "#C9E7C3")
    return i.done()


def o7():  # Tangram pinwheel, earth tones
    i = Icon("#2E2A26")
    cx, cy, s = .5, .5, .26
    cols = ["#E07A5F", "#F2CC8F", "#81B29A", "#F4F1DE"]
    corners = [(cx - s, cy - s), (cx + s, cy - s), (cx + s, cy + s), (cx - s, cy + s)]
    for k in range(4):
        a, b = corners[k], corners[(k + 1) % 4]
        i.add(poly([a, b, (cx, cy)]), cols[k])
    return i.done()


def o8():  # Cascading glass keys
    i = Icon(grad("#0B1E3F", "#123A6B", -45), glow="#3B82F6")
    for k, (x, y, a) in enumerate([(.2, .2, 120), (.3, .3, 170), (.4, .4, 235)]):
        i.shadow(rrect(x, y, x + .4, y + .4, .09), 90, .03, .02)
        i.add(rrect(x, y, x + .4, y + .4, .09), grad("#E0F2FE", "#7DD3FC", -45), a)
    i.cursor(.585, .5, .7, "#0B1E3F", .03)
    return i.done()


def o9():  # Minimal: white disc, orange cursor
    i = Icon("#111111")
    i.add(ell(.5, .5, .27), "#F5F5F4")
    i.cursor(.482, .36, .64, "#F97316", .036, 255)
    return i.done()


def o10():  # Bauhaus quarter circles grid
    i = Icon("#F1E9DA")
    cols = ["#264653", "#E76F51", "#E9C46A", "#2A9D8F"]
    cells = [(.18, .18), (.5, .18), (.18, .5), (.5, .5)]
    starts = [0, 90, 270, 180]
    for (x, y), c, st in zip(cells, cols, starts):
        cx = x + (.32 if st in (90, 180) else 0) if False else x
        bx = (x - .32, y - .32, x + .32, y + .32)
        ox = {0: (x, y), 90: (x + .32, y), 180: (x + .32, y + .32), 270: (x, y + .32)}[st]
        i.add(lambda d, ox=ox, st=st: d.pieslice((P(ox[0] - .32), P(ox[1] - .32), P(ox[0] + .32), P(ox[1] + .32)), st, st + 90, fill=255), c)
    return i.done()


def o11():  # Retro sunset disc with stripes
    i = Icon(grad("#1A1033", "#2D1B4E", 90))
    m_disc = ell(.5, .52, .27)
    i.add(m_disc, grad("#FFD166", "#EF476F", 90))
    for k, y in enumerate([.56, .62, .675, .725]):
        hgt = .012 + k * .006
        i.add(lambda d, y=y, hgt=hgt: d.rectangle((P(.2), P(y), P(.8), P(y + hgt)), fill=255), grad("#1A1033", "#2D1B4E", 90))
    return i.done()


def o12():  # CMY prism triangles on black
    i = Icon("#0A0A0A")
    i.add(poly(ngon(.44, .54, .24, 3)), "#00B4D8", blend="screen")
    i.add(poly(ngon(.56, .54, .24, 3)), "#F72585", blend="screen")
    i.add(poly(ngon(.5, .46, .24, 3, 90)), "#FFD60A", 200, blend="screen")
    return i.done()


def o13():  # Dot wave matrix
    i = Icon(grad("#1D4ED8", "#7C3AED", -45))
    for r in range(4):
        for c in range(4):
            size = .03 + .025 * (0.5 + 0.5 * math.sin((c + r) * 0.9))
            i.add(ell(.29 + c * .14, .29 + r * .14, size), "#FFFFFF", 235)
    return i.done()


def o14():  # Split circle, offset halves, navy + gold
    i = Icon("#14213D")
    i.add(lambda d: d.pieslice((P(.22), P(.19), P(.78), P(.75)), 90, 270, fill=255), "#FCA311")
    i.add(lambda d: d.pieslice((P(.24), P(.25), P(.8), P(.81)), 270, 450, fill=255), "#E5E5E5")
    return i.done()


def o15():  # Venn circles CMY on navy
    i = Icon("#0F172A")
    i.add(ell(.42, .43, .2), "#06B6D4", blend="screen")
    i.add(ell(.58, .43, .2), "#D946EF", blend="screen")
    i.add(ell(.5, .58, .2), "#FACC15", blend="screen")
    return i.done()


def o16():  # Bauhaus half-circle + square + cursor
    i = Icon("#EFE6D2")
    i.add(lambda d: d.pieslice((P(.18), P(.2), P(.62), P(.64)), 180, 360, fill=255), "#1D3557")
    i.add(rrect(.4, .42, .66, .68, 0), "#E63946", 235, blend="multiply")
    i.cursor(.74, .28, .72, "#1D3557", .04)
    return i.done()


def o17():  # Glassy orb pierced by cursor
    i = Icon("#07070A")
    i.add(ell(.5, .5, .28), radial("#A5B4FC", "#312E81", .42, .4, .4))
    i.add(ell(.43, .4, .09), "#FFFFFF", 70)
    i.cursor(.6, .3, .7, "#FFFFFF", .034)
    return i.done()


def o18():  # Terminal caret + underscore, lime
    i = Icon(grad("#052E16", "#14532D", -45))
    w = .06
    i.add(poly([(.24, .3), (.24 + w, .3), (.5, .5), (.24 + w, .7), (.24, .7), (.5 - w, .5)]), "#A3E635")
    i.add(rrect(.54, .64, .78, .7, .03), "#A3E635")
    return i.done()


def o19():  # Nested rotated diamonds
    i = Icon(grad("#2E1065", "#4C1D95", -45))
    for r, c in [(.3, "#7C3AED"), (.22, "#A78BFA"), (.14, "#DDD6FE"), (.06, "#FFFFFF")]:
        i.add(poly(ngon(.5, .5, r, 4, -90)), c)
    return i.done()


def o20():  # Typing lines with cursor
    i = Icon(grad("#0F766E", "#134E4A", -45))
    rows = [(.22, .3, .74), (.22, .44, .64), (.22, .58, .5)]
    for x, y, x1 in rows:
        i.add(rrect(x, y, x1, y + .07, .035), "#CCFBF1", 235)
    i.cursor(.55, .56, .67, "#FDE68A", .036)
    return i.done()


DESIGNS = [o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12, o13, o14, o15, o16, o17, o18, o19, o20]


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    cell, pad, label = 300, 36, 46
    sheet = Image.new("RGB", (5 * cell + 6 * pad, 4 * (cell + label) + 5 * pad), (236, 234, 230))
    draw = ImageDraw.Draw(sheet)
    try:
        font = ImageFont.truetype("arialbd.ttf", 30)
    except OSError:
        font = ImageFont.load_default()
    for k, fn in enumerate(DESIGNS, start=1):
        icon = fn()
        icon.save(OUT / f"option-{k:02d}.png")
        row, col = divmod(k - 1, 5)
        x = pad + col * (cell + pad)
        y = pad + row * (cell + label + pad)
        sheet.paste(icon.resize((cell, cell), Image.LANCZOS), (x, y), icon.resize((cell, cell), Image.LANCZOS))
        small = icon.resize((32, 32), Image.LANCZOS)
        sheet.paste(small, (x + cell - 32, y + cell + 8), small)
        draw.text((x, y + cell + 8), f"{k}", fill=(40, 40, 40), font=font)
    sheet.save(OUT / "contact-sheet.png")
    print("Wrote", OUT / "contact-sheet.png")


if __name__ == "__main__":
    main()
