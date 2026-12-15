# Converts docs/design/icons/*.svg into src/Icons.Data.cs (path data only; metadata dropped).
# Usage: python tools/svg2cs.py docs/design/icons src/Icons.Data.cs
import re, glob, os, sys, math
src, out = sys.argv[1], sys.argv[2]

def fmt(v):
    s = ('%.3f' % v).rstrip('0').rstrip('.')
    return '0' if s in ('-0', '') else s

def arc_to_beziers(x1, y1, rx, ry, phi, fa, fs, x2, y2):
    # SVG implementation notes F.6
    if rx == 0 or ry == 0: return [('L', x2, y2)]
    cp, sp = math.cos(math.radians(phi)), math.sin(math.radians(phi))
    dx, dy = (x1 - x2) / 2, (y1 - y2) / 2
    x1p, y1p = cp * dx + sp * dy, -sp * dx + cp * dy
    rx, ry = abs(rx), abs(ry)
    lam = x1p**2 / rx**2 + y1p**2 / ry**2
    if lam > 1: rx *= math.sqrt(lam); ry *= math.sqrt(lam)
    num = rx*rx*ry*ry - rx*rx*y1p*y1p - ry*ry*x1p*x1p
    den = rx*rx*y1p*y1p + ry*ry*x1p*x1p
    co = math.sqrt(max(0, num / den)) if den else 0
    if fa == fs: co = -co
    cxp, cyp = co * rx * y1p / ry, -co * ry * x1p / rx
    cx = cp * cxp - sp * cyp + (x1 + x2) / 2
    cy = sp * cxp + cp * cyp + (y1 + y2) / 2
    def ang(ux, uy, vx, vy):
        a = math.atan2(ux * vy - uy * vx, ux * vx + uy * vy); return a
    t1 = ang(1, 0, (x1p - cxp) / rx, (y1p - cyp) / ry)
    dt = ang((x1p - cxp) / rx, (y1p - cyp) / ry, (-x1p - cxp) / rx, (-y1p - cyp) / ry)
    if not fs and dt > 0: dt -= 2 * math.pi
    if fs and dt < 0: dt += 2 * math.pi
    n = max(1, int(math.ceil(abs(dt) / (math.pi / 2) - 1e-9)))
    d = dt / n; k = 4 / 3 * math.tan(d / 4)
    res = []
    def pt(t):
        x, y = rx * math.cos(t), ry * math.sin(t)
        return cp * x - sp * y + cx, sp * x + cp * y + cy
    def der(t):
        x, y = -rx * math.sin(t), ry * math.cos(t)
        return cp * x - sp * y, sp * x + cp * y
    for i in range(n):
        a, b = t1 + i * d, t1 + (i + 1) * d
        p0, p3 = pt(a), pt(b); d0, d3 = der(a), der(b)
        res.append(('C', p0[0] + k * d0[0], p0[1] + k * d0[1], p3[0] - k * d3[0], p3[1] - k * d3[1], p3[0], p3[1]))
    return res

def parse_path(d):
    toks = re.findall(r'[A-Za-z]|-?(?:\d+\.?\d*|\.\d+)(?:e-?\d+)?', d)
    i = 0; cmd = None; x = y = sx = sy = 0; lc = None; out = []
    def num():
        nonlocal i; v = float(toks[i]); i += 1; return v
    def flag():
        nonlocal i
        t = toks[i]
        if len(t) > 1 and t[0] in '01' and not t.startswith('0.'):  # packed flags like "01"
            toks[i] = t[1:]; return int(t[0])
        i += 1; return int(float(t))
    while i < len(toks):
        if re.match('[A-Za-z]', toks[i]): cmd = toks[i]; i += 1
        rel = cmd.islower(); C = cmd.upper()
        ox, oy = (x, y) if rel else (0, 0)
        if C == 'M':
            x, y = num() + ox, num() + oy; sx, sy = x, y; out.append(('M', x, y)); cmd = 'l' if rel else 'L'; lc = None
        elif C == 'L': x, y = num() + ox, num() + oy; out.append(('L', x, y)); lc = None
        elif C == 'H': x = num() + (x if rel else 0); out.append(('L', x, y)); lc = None
        elif C == 'V': y = num() + (y if rel else 0); out.append(('L', x, y)); lc = None
        elif C == 'C':
            a, b, c, d2, e, f = [num() for _ in range(6)]
            c1 = (a + ox, b + oy); c2 = (c + ox, d2 + oy); x, y = e + ox, f + oy
            out.append(('C', c1[0], c1[1], c2[0], c2[1], x, y)); lc = c2
        elif C == 'S':
            c, d2, e, f = [num() for _ in range(4)]
            c1 = (2 * x - lc[0], 2 * y - lc[1]) if lc else (x, y)
            c2 = (c + ox, d2 + oy); x, y = e + ox, f + oy
            out.append(('C', c1[0], c1[1], c2[0], c2[1], x, y)); lc = c2
        elif C == 'A':
            rx, ry, phi = num(), num(), num(); fa = flag(); fs = flag()
            nx, ny = num() + ox, num() + oy
            out += arc_to_beziers(x, y, rx, ry, phi, fa, fs, nx, ny); x, y = nx, ny; lc = None
        elif C == 'Z': out.append(('Z',)); x, y = sx, sy; lc = None
        else: raise Exception('cmd ' + cmd)
    return out

def rrect(x, y, w, h, rx):
    if rx <= 0:
        return [('M', x, y), ('L', x + w, y), ('L', x + w, y + h), ('L', x, y + h), ('Z',)]
    r = min(rx, w / 2, h / 2)
    o = [('M', x + r, y), ('L', x + w - r, y)]
    o += arc_to_beziers(x + w - r, y, r, r, 0, 0, 1, x + w, y + r); o.append(('L', x + w, y + h - r))
    o += arc_to_beziers(x + w, y + h - r, r, r, 0, 0, 1, x + w - r, y + h); o.append(('L', x + r, y + h))
    o += arc_to_beziers(x + r, y + h, r, r, 0, 0, 1, x, y + h - r); o.append(('L', x, y + r))
    o += arc_to_beziers(x, y + r, r, r, 0, 0, 1, x + r, y); o.append(('Z',))
    return o

icons = {}
for f in sorted(glob.glob(os.path.join(src, '*.svg'))):
    s = open(f, encoding='utf8').read()
    s = re.sub(r'<metadata.*?</metadata>', '', s, flags=re.S)
    body = s[s.find('>', s.find('<svg')) + 1:s.rfind('</svg')]
    parts = []
    for tag, attrs in re.findall(r'<(path|rect|circle|ellipse)\b([^>]*)/?>', body):
        a = dict(re.findall(r'([a-z-]+)="([^"]*)"', attrs))
        fill = a.get('fill', 'none'); stroke = a.get('stroke', 'currentColor')
        flags = ''
        if stroke != 'none': flags += 's'
        if fill == 'currentColor': flags += 'f'
        elif fill not in ('none',): flags += 'p'   # example colour in the SVG = current pen colour
        sw = float(a.get('stroke-width', '1.8')); op = float(a.get('opacity', '1'))
        g = lambda k: float(a.get(k, '0'))
        if tag == 'path': ops = parse_path(a['d'])
        elif tag == 'rect': ops = rrect(g('x'), g('y'), g('width'), g('height'), g('rx'))
        elif tag == 'circle': ops = [('E', g('cx'), g('cy'), g('r'), g('r'))]
        else: ops = [('E', g('cx'), g('cy'), g('rx'), g('ry'))]
        d = ' '.join(o[0] + ' ' + ' '.join(fmt(v) for v in o[1:]) if len(o) > 1 else o[0] for o in ops)
        parts.append('%s %s %s|%s' % (flags, fmt(sw), fmt(op), d))
    icons[os.path.basename(f)[:-4]] = parts

lines = ['// Generated from the design icons (docs/design/icons/*.svg, 24×24 grid) by tools/svg2cs.py. Do not edit by hand.',
         'using System.Collections.Generic;', '', 'namespace HyperShot', '{', '    internal static partial class Icons', '    {',
         '        private static readonly Dictionary<string, string[]> Data = new Dictionary<string, string[]>',
         '        {']
for k, v in icons.items():
    lines.append('            { "%s", new string[] { %s } },' % (k, ', '.join('"%s"' % p for p in v)))
lines += ['        };', '    }', '}', '']
open(out, 'w', encoding='utf8', newline='\n').write('\n'.join(lines))
print(len(icons), 'icons')
