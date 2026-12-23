"""Dessine les illustrations gravées du launcher.

    python illustrations/dessiner.py            -> src/SeamlessLauncher/Art/<jeu>.xaml
    python illustrations/dessiner.py apercu.html   ajoute une page pour les regarder dans un navigateur
"""
import math, pathlib, random, sys

W, H, CX, CY = 3680, 432, 1840, 214      # très large : les côtés sont coupés selon la fenêtre
# trait, trait clair, remplissage sombre, plein métal, halo du fond, fond intermédiaire, fond sombre
METAUX = {
    'er':  ('#DCB65E', '#F6E0A2', '#2B2413', '#6F5826', '#6B5829', '#3B3119', '#1F1A10'),
    'ds3': ('#DE8453', '#FBD0A4', '#2A1611', '#6B3322', '#6E3422', '#3E1F17', '#1E1210'),
    'dsr': ('#A9C4C8', '#E4F1EE', '#14262B', '#3C5B62', '#355962', '#1F383F', '#111D21'),
    'ds2': ('#A6C9A4', '#E3F3D9', '#16281F', '#41624B', '#3F6650', '#233E31', '#121F19'),
    'ac6': ('#BCC4C9', '#F2F4F4', '#1C2125', '#4B545B', '#545F67', '#31383D', '#181B1E'),
}
BRAISE, ROUGE = '#F2A155', '#EC5B40'


class Dessin:
    def __init__(s, jeu):
        s.go, s.gl, s.nuit, s.metal, s.halo, s.mi, s.fond = METAUX[jeu]
        s.r = random.Random(23)
        s.t = []                          # (tracé, remplissage, trait, épaisseur, opacité)

    def plein(s, d, c, o=1): s.t.append((d, c, None, 0, o))
    def ligne(s, d, w=1, c=None, o=1): s.t.append((d, None, c or s.go, w, o))
    def forme(s, d, c, w=1.4, trait=None, o=1): s.t.append((d, c, trait or s.go, w, o))


def P(pts, ferme=True): return 'M' + ' L'.join(f'{CX+x:.1f} {CY+y:.1f}' for x, y in pts) + ('Z' if ferme else '')
def pol(r, a): return r * math.cos(a), r * math.sin(a)
def rond(x, y, r): return f'M{CX+x-r:.1f} {CY+y:.1f} a{r:.1f} {r:.1f} 0 1 0 {2*r:.1f} 0 a{r:.1f} {r:.1f} 0 1 0 {-2*r:.1f} 0Z'
def courbe(a, b, c): return f'M{CX+a[0]:.1f} {CY+a[1]:.1f}Q{CX+b[0]:.1f} {CY+b[1]:.1f} {CX+c[0]:.1f} {CY+c[1]:.1f}'
def cubique(a, b, c, d): return f'M{CX+a[0]:.1f} {CY+a[1]:.1f}C{CX+b[0]:.1f} {CY+b[1]:.1f} {CX+c[0]:.1f} {CY+c[1]:.1f} {CX+d[0]:.1f} {CY+d[1]:.1f}'
def tourne(pts, x, y, a, e=1): return [(x + e*(u*math.cos(a) - v*math.sin(a)), y + e*(u*math.sin(a) + v*math.cos(a))) for u, v in pts]
def feuille(x, y, a, l, gros=.32):
    p = tourne([(0, 0), (l/2, l*gros), (l, 0), (l/2, -l*gros)], x, y, a)
    q = [f'{CX+u:.1f} {CY+v:.1f}' for u, v in p]
    return f'M{q[0]}Q{q[1]} {q[2]}Q{q[3]} {q[0]}Z'


# ---------- décor commun ----------

def colline(y, amp):
    r = random.Random(4); p = [r.random()*6 for _ in range(3)]
    return lambda x: y - amp*(.6*math.sin((x+640)/210+p[0]) + .3*math.sin((x+640)/90+p[1]) + .1*math.sin((x+640)/31+p[2]))
SOL = colline(178, 26)

def decor(d, horizon):
    d.ligne(''.join(P([pol(372, a), pol(1500 if k % 2 else 540, a)], False) for k in range(144) for a in [2*math.pi*k/144]), .6, o=.16)
    for k in range(9):
        h = colline(178+k*7, 26-k*1.6); pts = [(x, h(x)) for x in range(-1840, 1841, 10)]
        if k == 0: d.plein(P(pts + [(1840, 240), (-1840, 240)]), d.nuit, .85)
        d.ligne(P(pts, False), .9, o=.55-k*.045)
    horizon(d)
    # anneau gravé
    d.plein(rond(0, 0, 196), d.nuit, .3)
    for r, w, o in [(190, 2.6, 1), (197, .8, .9), (230, .8, .9), (236, 1.8, 1), (262, .6, .6)]: d.ligne(rond(0, 0, r), w, o=o)
    entre = ''; perles = ''
    for k in range(36):
        a = 2*math.pi*k/36; b = a + 2*math.pi/18
        entre += courbe(pol(199, a), pol(256, (a+b)/2), pol(199, b)); perles += rond(*pol(222, (a+b)/2), 1.5)
    d.ligne(entre, 1.1, o=.85); d.plein(perles, d.gl)
    d.ligne(''.join(P([pol(240, a), pol(250 if k % 5 else 258, a)], False) for k in range(180) for a in [2*math.pi*k/180]), .8, o=.75)
    demi = [(5*math.sin(t*math.pi/6)*-1, -5*math.cos(t*math.pi/6)) for t in range(7)]
    signes = [[[(-4, 5), (-4, -5), (4, 0), (-4, 5)]], [[(0, -6), (0, 6)], [(-4, -2), (4, -2)]], [[(-4, 5), (0, -5), (4, 5)]],
              [[(-4, -4), (4, -4), (-4, 4), (4, 4)]], [demi, [(0, -5), (0, 5)]], [[(-4, -5), (4, 5)], [(4, -5), (-4, 5)]],
              [[(-4, 0), (-3, -3), (0, -4), (3, -3), (4, 0), (4, 5)]], [[(-3, -5), (-3, 5)], [(3, -5), (3, 5)], [(-3, 0), (3, 0)]]]
    g = ''
    for k in range(48):
        a = 2*math.pi*(k+.5)/48
        for brin in signes[k*5 % 8]: g += P(tourne(brin, *pol(274, a), a+math.pi/2, .8), False)
    d.ligne(g, 1.1, o=.8)
    d.ligne(rond(0, 0, 286), .7, o=.8); d.ligne(rond(0, 0, 290), 1.6, o=.95)


def fleches(d, liste, creneau=False):
    for s in (-1, 1):
        for x, w, t, p in liste:
            x0 = s*x - w/2; b = SOL(x0+w/2) + 4
            d.forme(P([(x0, b), (x0, b-t), (x0+w/2, b-t-p), (x0+w, b-t), (x0+w, b)]), d.nuit, 1, o=.9)
            d.ligne(P([(x0+w*.62, b-t), (x0+w*.62, b-2)], False) + P([(x0+w*.8, b-t), (x0+w*.8, b-2)], False), .6, o=.6)

def h_er(d): fleches(d, [(339, 10, 34, 18), (322, 18, 22, 0), (304, 12, 52, 28), (285, 20, 26, 0), (267, 9, 36, 16)][::-1])
def h_ds3(d): fleches(d, [(272, 8, 30, 34), (288, 16, 44, 0), (304, 9, 58, 44), (320, 14, 34, 0), (334, 8, 40, 36), (352, 12, 20, 0)])
def h_dsr(d):
    fleches(d, [(276, 14, 26, 14), (300, 22, 40, 26), (326, 14, 26, 14)])
    for s in (-1, 1):
        for x, t in ((276, 20), (300, 32), (326, 20)):
            b = SOL(s*x)+2; d.ligne(P([(s*x-3, b), (s*x-3, b-t+8), (s*x, b-t), (s*x+3, b-t+8), (s*x+3, b)], False), .9, d.gl, .7)
def h_ds2(d):
    for s in (-1, 1):
        for i, t in enumerate((40, 58, 30, 48)):
            x = s*(272+i*22); b = SOL(x)+4
            d.forme(P([(x-5, b), (x-5, b-t), (x+5, b-t+(4 if i % 2 else 0)), (x+5, b)]), d.nuit, 1, o=.9)
            d.ligne(P([(x-8, b-t), (x+8, b-t)], False)+P([(x, b-t+5), (x, b-2)], False)+P([(x+2.6, b-t+5), (x+2.6, b-2)], False), .8, o=.7)
def h_ac6(d):
    for s in (-1, 1):
        for x, w, t in ((274, 10, 48), (298, 14, 84), (326, 10, 60), (348, 18, 30)):
            x *= s; b = SOL(x)+4; g = P([(x-w/2, b), (x-w/2, b-t), (x+w/2, b-t), (x+w/2, b)], False); n = max(2, t//12)
            for i in range(n): g += P([(x-w/2, b-t*i/n), (x+w/2, b-t*(i+1)/n), (x-w/2, b-t*(i+1)/n)], False)
            d.ligne(g, .9, o=.75); d.ligne(P([(x, b-t), (x, b-t-14)], False), .9, o=.75); d.plein(rond(x, b-t-15, 1.6), ROUGE)


# ---------- un motif par jeu ----------

def arbre(d):
    R = d.r; seg = {}; bouts = []; by = 184
    def branche(x, y, a, l, n):
        if n == 0: bouts.append((x, y, a)); return
        x2, y2 = x+l*math.cos(a), y+l*math.sin(a); c = a+R.uniform(-.3, .3)
        seg.setdefault(n, []).append(courbe((x, y), (x+l*.5*math.cos(c), y+l*.5*math.sin(c)), (x2, y2)))
        for s in ((-1, 1) if n < 6 else (-1, 0, 1)): branche(x2, y2, a+s*R.uniform(.26, .5)+R.uniform(-.06, .06), l*R.uniform(.72, .86), n-1)
    for o, a in [(-7, -2.42), (-4, -2.0), (0, -1.57), (4, -1.14), (7, -.72)]: branche(o, by-100, a, 47, 6)
    d.plein(cubique((-34, by+8), (-13, by-24), (-12, by-60), (-13, by-110)) + f'H{CX+13}' + cubique((13, by-110), (12, by-60), (13, by-24), (34, by+8)).replace('M', 'L', 1) + 'Z', d.metal)
    fibres = ''
    for i in range(9):
        o = i-4; fibres += cubique((o*8, by+6), (o*3.4, by-22), (o*2.6, by-44), (o*2.7+3*math.sin(i*1.9), by-62)) + f'S{CX+o*2.2:.1f} {CY+by-90} {CX+o*2.9:.1f} {CY+by-106}'
    d.ligne(fibres, 1.7, '#E2BD68')
    for n in sorted(seg, reverse=True): d.ligne(''.join(seg[n]), {6: 5, 5: 3.4, 4: 2.3, 3: 1.6, 2: 1.1, 1: .8}[n], {6: '#C9A04A', 5: '#D3AB52'}.get(n, d.go if n > 2 else d.gl), 1 if n > 2 else .85)
    tas = ['', '', '']
    for x, y, a in bouts:
        for _ in range(2): tas[R.randrange(3)] += feuille(x+R.uniform(-5, 5), y+R.uniform(-5, 5), a+R.uniform(-1.1, 1.1), R.uniform(5, 9))
    for f, c in zip(tas, ('#B88F3C', '#E6C36C', '#FBE9B4')): d.plein(f, c, .9)
    d.plein(''.join(feuille(R.uniform(-330, 330), R.uniform(-60, 196), R.uniform(0, 6), 10) for _ in range(26)), d.gl, .7)
    r = ''
    for i in range(11):
        o = i-5; L = abs(o); r += cubique((o*4, by+4), (o*9, by+14), (o*20, by+8+(5-L)*2), (o*30+R.uniform(-6, 6), by+18+(5-L)*3))
        if L > 1: r += courbe((o*18, by+12+(5-L)*1.6), (o*21, by+15+(5-L)*1.6), (o*22, by+24+(5-L)*1.6))
    d.ligne(r, 2.2, '#E9CB82')


def tertre(d, haut, large, base=200):
    f = lambda x: base - haut*math.exp(-(x/large)**2)
    xs = range(-190, 191, 6)
    d.plein(P([(x, f(x)) for x in xs] + [(240, 220), (-240, 220)]), d.nuit)
    for k in range(7): d.ligne(P([(x, f(x)+k*(8-abs(x)/40)) for x in xs if abs(x) < 190-k*8], False), 1.2 if k == 0 else .8, o=1 if k == 0 else .6-k*.06)
    return f

def epee(d, x, y, a, l, e=1, cape=False):
    """Épée plantée au point (x, y), pommeau en haut."""
    T = lambda pts: tourne(pts, x, y, a, e)
    d.forme(P(T([(-3, 0), (-3.6, -l*.7), (3.6, -l*.7), (3, 0)])), d.metal, 1.1, d.gl)
    d.ligne(P(T([(0, -2), (0, -l*.66)]), False), .8, d.gl, .8)
    d.forme(P(T([(-13, -l*.7-2), (-13, -l*.7+2), (0, -l*.7+3), (13, -l*.7+2), (13, -l*.7-2), (0, -l*.7-3)])), d.nuit, 1.1, d.gl)
    d.ligne(P(T([(0, -l*.7-3), (0, -l*.7-19)]), False), 3, d.go); d.forme(rond(*T([(0, -l*.7-22)])[0], 2.8*e), d.nuit, 1.2, d.gl)
    if cape:
        p = T([(-10, -l*.7+2), (-18, -l*.7+16), (-14, -l*.7+34), (-24, -l*.7+48), (-6, -l*.7+38), (-4, -l*.7+14)])
        d.forme(P(p), d.metal, .9)

def braises(d, n, x, y, dx, haut):
    for c, o in ((BRAISE, .9), (d.gl, .7)):
        g = ''
        for _ in range(n):
            k = d.r.random(); g += rond(x+d.r.uniform(-dx, dx)*(.4+k), y-k*haut, d.r.choice((.9, 1.3, 1.9)))
        d.plein(g, c, o)

def eclipse(d):
    R = d.r; ey, er = -58, 58
    for passe, c, w, o in ((0, d.metal, 2.2, .9), (1, d.go, 1.3, .9), (2, d.gl, .8, .8)):
        g = ''
        for k in range(110):
            a = 2*math.pi*(k+R.random())/110; l = R.uniform(12, 62-passe*14)*(1.15 if math.sin(a) < 0 else .85); t = R.uniform(.05, .3)
            p, q, z = pol(er+3, a), pol(er+l*.55, a+t*.2), pol(er+l, a+t)
            g += courbe((p[0], ey+p[1]), (q[0], ey+q[1]), (z[0], ey+z[1]))
        d.ligne(g, w, c, o)
    coule = lambda x, l, w: f'M{CX+x-w} {CY+ey+er-6} C{CX+x-w+2} {CY+ey+er+l*.5} {CX+x-w} {CY+ey+er+l*.8} {CX+x} {CY+ey+er+l} C{CX+x+w} {CY+ey+er+l*.8} {CX+x+w-2} {CY+ey+er+l*.5} {CX+x+w} {CY+ey+er-6}Z'
    for x, l, w in ((-26, 22, 4), (-10, 44, 5), (8, 64, 6), (24, 30, 4)): d.forme(coule(x, l, w), d.nuit, 1.3, d.gl)
    d.forme(rond(0, ey, er), '#120A08', 3.2, d.gl)
    for r, o in ((er-6, .5), (er-13, .3), (er-21, .18)): d.ligne(rond(0, ey, r), .8, o=o)
    f = tertre(d, 74, 96)
    rang = sorted([(-150, 44, 1), (-128, 60, 0), (-108, 48, 1), (-88, 74, 0), (-66, 56, 0), (-44, 78, 1), (-22, 58, 0), (20, 60, 0), (42, 76, 0), (62, 54, 1), (86, 78, 0), (108, 50, 0), (128, 62, 1), (150, 42, 0)], key=lambda t: -abs(t[0]))
    for x, l, c in rang: epee(d, x, f(x)+6, math.radians(x*.17+R.uniform(-11, 11)), l, .86, bool(c))
    epee(d, 0, f(0)+8, 0, 108, 1.05, True)
    braises(d, 26, 0, 150, 150, 260)


def feu(d):
    R = d.r
    # arches gothiques derrière le feu
    for w, haut, o, e in ((150, -40, .9, 1.6), (142, -40, .5, .8), (74, -6, .75, 1.2), (68, -6, .4, .7)):
        pointe = haut-w*.92
        d.ligne(f'M{CX-w} {CY+178} V{CY+haut} Q{CX-w} {CY+pointe+w*.42:.1f} {CX} {CY+pointe:.1f} Q{CX+w} {CY+pointe+w*.42:.1f} {CX+w} {CY+haut} V{CY+178}', e, o=o)
    for s in (-1, 1):
        for x in (92, 108, 124): d.ligne(P([(s*x, 176), (s*x, -44-(124-x)*.9)], False), .7, o=.5)
        d.ligne(rond(s*106, -66, 14), 1, o=.7); d.ligne(rond(s*106, -66, 9), .7, o=.5)
        d.ligne(P([(s*88, -30), (s*126, -30)], False)+P([(s*86, 96), (s*150, 96)], False), 1, o=.7)
    d.ligne(rond(0, -108, 22), 1.2, o=.8)
    for k in range(8): d.ligne(rond(pol(12, k*math.pi/4)[0], -108+pol(12, k*math.pi/4)[1], 5), .8, o=.7)
    d.plein('R0 90 150', None)
    f = tertre(d, 40, 92)
    # flammes : langues superposées, du fond vers l'avant
    def langue(x, h, w, pli, c, trait, n):
        b = f(x)+10; pt = lambda t, k: (x + pli*math.sin(t*3.4+x)*t*1.3 + k*w*(1-t)**.72*(.55+.9*math.sin(math.pi*min(1, t*1.25+.18))), b-h*t)
        g = [pt(i/22, -1) for i in range(23)] + [pt(i/22, 1) for i in range(22, -1, -1)]
        d.forme(P(g), c, 1.3, trait)
        d.ligne(''.join(P([pt(i/22, k) for i in range(2, 19)], False) for k in [(-.62+1.24*j/(n-1)) for j in range(n)]), .8, trait, .65)
    for x, h, w, p in ((-46, 118, 17, 15), (44, 132, 18, -15), (-20, 168, 20, 12), (24, 176, 20, -13)): langue(x, h, w, p, '#7A3B1E', '#E2823F', 4)
    for x, h, w, p in ((-60, 66, 13, 9), (60, 74, 13, -9), (-34, 98, 15, 11), (36, 104, 15, -10), (0, 128, 19, 9)): langue(x, h, w, p, '#C9682C', BRAISE, 4)
    for x, h, w, p in ((-18, 58, 11, 6), (18, 64, 11, -6), (0, 80, 13, 6)): langue(x, h, w, p, '#F0AE5C', '#FFE6B0', 3)
    # épée torsadée
    haut, bas = -62, 156
    brin = lambda s: [(s*5.5*math.sin((y-haut)/9.5), y) for y in range(haut, bas+1, 3)]
    for s in (-1, 1): d.ligne(P(brin(s), False), 5.4, d.nuit)
    for s in (-1, 1): d.ligne(P(brin(s), False), 2.8, d.go if s < 0 else d.gl)
    d.forme(P([(-34, -68), (-30, -62), (0, -58), (30, -62), (34, -68), (30, -72), (0, -68), (-30, -72)]), d.metal, 1.4, d.gl)
    d.forme(P([(-4, -70), (-3.4, -108), (3.4, -108), (4, -70)]), d.nuit, 1.3, d.gl)
    d.ligne(''.join(P([(-4, y), (4, y-4)], False) for y in range(-72, -104, -6)), 1, d.go)
    d.forme(rond(0, -115, 7), d.metal, 1.4, d.gl); d.plein(rond(0, -115, 2.4), d.gl)
    # ossements et cendre
    for x, a, l in ((-74, .3, 30), (-44, -.25, 34), (-14, .12, 30), (20, -.18, 34), (52, .28, 32), (82, -.3, 28), (-96, -.1, 20), (102, .15, 20)):
        y = f(x)+12; p = tourne([(-l/2, 0), (l/2, 0)], x, y, a); d.ligne(P(p, False), 4.6, d.nuit); d.ligne(P(p, False), 2.6, d.gl)
        for u, v in p: d.plein(rond(u, v-1.8, 2.3)+rond(u, v+1.8, 2.3), d.gl)
    for x, y in ((-60, 184), (66, 186)):
        d.forme(rond(x, y, 9), d.metal, 1.3, d.gl); d.forme(P([(x-5, y+6), (x-4, y+13), (x+4, y+13), (x+5, y+6)]), d.metal, 1.1, d.gl); d.plein(rond(x-3.4, y+1, 2.4)+rond(x+3.4, y+1, 2.4), d.nuit)
    braises(d, 24, 0, 40, 60, 210)


def rivage(d):
    R = d.r; sx, sy, hz = 34, -34, 52
    corde = lambda y: math.sqrt(max(0, 188**2-y*y))
    for k in range(72):
        a = 2*math.pi*k/72; r1, r2 = 88, (150 if k % 2 else 118); p, q = pol(r1, a), pol(r2, a)
        if math.hypot(sx+q[0], sy+q[1]) < 186 and sy+q[1] < hz: d.ligne(P([(sx+p[0], sy+p[1]), (sx+q[0], sy+q[1])], False), .9, o=.6)
    d.forme(rond(sx, sy, 76), d.metal, 2.4, d.gl)
    for r, o in ((69, .8), (60, .55), (50, .4), (39, .3)): d.ligne(rond(sx, sy, r), .9, d.gl, o)
    for x, y, l in ((-60, -92, 90), (90, -78, 70), (-20, -20, 74), (112, -10, 50), (20, -60, 56)):
        d.ligne(P([(x-l/2, y), (x+l/2, y)], False)+P([(x-l/3, y+5), (x+l/2.4, y+5)], False), 1.2, d.gl, .75)
    # mer : traits serrés à l'horizon, reflet sous le soleil
    xs = [i*6-190 for i in range(65)]
    d.plein(P([(-corde(hz), hz)]+[(x, corde(x)) for x in xs if corde(x) > hz and abs(x) < 180]+[(corde(hz), hz)]), d.nuit)
    y, pas = hz, 3
    while y < 186:
        c = corde(y); d.ligne(P([(x, y+math.sin(x/9+y)*min(2.4, (y-hz)/26)) for x in range(int(-c), int(c)+1, 4)], False), .9, o=.6)
        larg = 16+(y-hz)*.42
        for _ in range(3):
            x = sx+R.uniform(-larg, larg); l = R.uniform(6, 22); d.ligne(P([(x-l/2, y+pas*.45), (x+l/2, y+pas*.45)], False), 1.7, d.gl, .95)
        y += pas; pas *= 1.09
    d.forme(P([(150, hz), (142, 30), (118, 22), (104, 30), (98, hz), (110, hz), (116, 38), (128, 36), (134, hz)]), d.nuit, 1.2)
    # falaise au premier plan
    bord = [(-183, 44), (-172, 46), (-150, 40), (-120, 36), (-84, 38), (-52, 34), (-30, 40), (-22, 58), (-32, 76), (-24, 98), (-40, 122), (-34, 148), (-52, 170), (-48, 182)] + [pol(188, math.radians(a)) for a in range(106, 167, 4)]
    d.forme(P(bord), d.nuit, 1.8, d.gl)
    for k in range(1, 9): d.ligne(P([(x+k*(-6 if x > -60 else 9 if x < -110 else 0)+R.uniform(-2, 2), yy+k*13+R.uniform(-3, 3)) for x, yy in bord[1:8]], False), .9, o=.62-k*.05)
    d.ligne(''.join(P([(x, 48+R.uniform(0, 70)), (x-3+R.uniform(-3, 3), 80+R.uniform(20, 100))], False) for x in range(-128, -44, 8)), .8, o=.4)
    # obélisque
    d.forme(P([(-78, 36), (-72, -96), (-63, -116), (-54, -96), (-48, 36)]), d.metal, 1.6, d.gl)
    d.plein(P([(-63, 36), (-63, -116), (-54, -96), (-48, 36)]), d.nuit, .55); d.ligne(P([(-63, 36), (-63, -116)], False)+P([(-72, -96), (-54, -96)], False), 1, d.gl)
    d.ligne(''.join(P([(-70+i*.3, -82+i*11), (-66, -82+i*11), (-68, -77+i*11)], False) for i in range(10)), 1, d.gl, .8)
    d.forme(P([(-88, 40), (-86, 32), (-40, 32), (-38, 40)]), d.metal, 1.4, d.gl)
    # arbre nu et petite maison
    def nu(x, y, a, l, n):
        if n == 0: return
        x2, y2 = x+l*math.cos(a), y+l*math.sin(a); d.ligne(P([(x, y), (x2, y2)], False), n*.75, d.gl)
        for s in (-1, 1): nu(x2, y2, a+s*R.uniform(.25, .6)+.08, l*R.uniform(.66, .8), n-1)
    nu(-138, 42, -1.45, 26, 5)
    d.forme(P([(-114, 38), (-114, 20), (-104, 8), (-94, 20), (-94, 38)]), d.metal, 1.2); d.plein(P([(-107, 30), (-107, 22), (-101, 22), (-101, 30)]), BRAISE)
    for x, y, s in ((-14, -116, 7), (4, -128, 5), (22, -120, 6), (100, -112, 6), (118, -104, 4)):
        d.ligne(courbe((x-s*1.7, y-s*.5), (x-s*.6, y-s), (x, y))+courbe((x, y), (x+s*.6, y-s), (x+s*1.7, y-s*.5)), 1.5, d.gl)


def armure(d):
    # planète quadrillée et viseur
    d.ligne(rond(0, -34, 132), 1.4, o=.8)
    for k in (.3, .62, .86): d.ligne(f'M{CX} {CY-166} A{132*k:.1f} 132 0 0 0 {CX} {CY+98} A{132*k:.1f} 132 0 0 0 {CX} {CY-166}', .7, o=.45)
    for y in range(-140, 90, 26):
        c = math.sqrt(max(0, 132**2-(y+34)**2)); d.ligne(P([(-c, y), (c, y)], False), .7, o=.45)
    for s in (-1, 1): d.ligne(P([(s*186, -34), (s*150, -34)], False)+P([(s*160, -60), (s*160, -8)], False), 1.2, d.gl, .8)
    def paire(pts, plus=(), w=1.6, c=None):
        for s in (-1, 1):
            d.forme(P([(s*x, y) for x, y in pts]), c or (d.metal if s < 0 else d.nuit), w, d.gl)
            for l in plus: d.ligne(P([(s*x, y) for x, y in l], False), .9, o=.85)
    def centre(pts, plus=(), w=1.6):
        d.forme(P(pts+[(-x, y) for x, y in pts[::-1]]), d.metal, w, d.gl); d.plein(P(pts+[(0, pts[-1][1]), (0, pts[0][1])]), d.nuit, .6)
        for l in plus:
            for s in (-1, 1): d.ligne(P([(s*x, y) for x, y in l], False), .9, o=.85)
    paire([(66, -52), (70, -122), (130, -128), (134, -58)], [[(70, -112), (131, -118)], [(68, -64), (133, -68)]])
    for s in (-1, 1):
        for i in range(3):
            for j in range(2): d.forme(rond(s*(82+i*18), -100+j*20, 6.6), d.nuit, 1.1, d.gl); d.plein(rond(s*(82+i*18), -100+j*20, 2.4), ROUGE)
    paire([(26, 118), (66, 112), (88, 150), (92, 216), (24, 216)], [[(40, 124), (54, 214)], [(66, 116), (74, 214)], [(30, 160), (88, 158)]])
    centre([(0, 78), (30, 76), (38, 112), (26, 134), (12, 216), (0, 216)], [[(8, 90), (30, 88)], [(8, 100), (33, 98)], [(8, 110), (35, 108)]])
    paire([(98, 30), (138, 22), (148, 78), (134, 116), (106, 114), (96, 70)], [[(102, 56), (144, 48)], [(110, 114), (114, 60)]])
    paire([(98, 120), (140, 118), (156, 160), (152, 216), (96, 216), (90, 160)], [[(94, 146), (150, 142)], [(112, 122), (110, 214)], [(134, 120), (138, 214)]])
    centre([(0, -30), (34, -36), (66, -14), (62, 38), (34, 78), (0, 86)], [[(66, -12), (40, 6), (36, 74)], [(44, 4), (60, 0)], [(43, 12), (60, 8)], [(42, 20), (59, 16)], [(41, 28), (58, 24)]])
    centre([(0, -16), (20, -20), (32, 6), (20, 36), (0, 42)], [[(0, 4), (28, 0)], [(0, 14), (26, 12)]])
    d.plein(P([(-9, -8), (9, -8), (6, -2), (-6, -2)]), ROUGE)
    paire([(58, -46), (112, -62), (150, -32), (146, 24), (108, 38), (72, 10)], [[(64, -34), (112, -48), (142, -24)], [(112, -48), (108, 34)], [(120, -30), (142, -18), (140, 14), (118, 22), (120, -30)], [(76, -24), (102, -32), (100, 4), (82, 2), (76, -24)]])
    for s in (-1, 1): d.plein(P([(s*124, -8), (s*138, -4), (s*138, 2), (s*124, -2)]), ROUGE)
    centre([(0, -48), (15, -50), (22, -32), (0, -24)])
    paire([(18, -110), (30, -122), (64, -186), (38, -102), (32, -92)], [[(28, -108), (58, -172)]], 1.3)
    centre([(0, -124), (16, -120), (30, -98), (33, -72), (20, -50), (0, -46)], [[(0, -108), (22, -102)], [(30, -92), (22, -88), (20, -52)], [(8, -58), (14, -60)], [(8, -53), (12, -54)]])
    d.forme(P([(-27, -86), (0, -80), (27, -86), (23, -72), (0, -67), (-23, -72)]), '#0E1113', 1.3, d.gl)
    d.plein(P([(-20, -80), (-4, -76), (-4, -73), (-18, -76)])+P([(20, -80), (4, -76), (4, -73), (18, -76)]), ROUGE)
    d.forme(P([(-4, -124), (0, -140), (4, -124), (3, -104), (-3, -104)]), d.metal, 1.1, d.gl)
    braises(d, 14, 0, 160, 170, 300)


JEUX = {'er': (h_er, arbre), 'ds3': (h_ds3, eclipse), 'dsr': (h_dsr, feu), 'ds2': (h_ds2, rivage), 'ac6': (h_ac6, armure)}

def dessine(jeu):
    d = Dessin(jeu); horizon, motif = JEUX[jeu]; decor(d, horizon); motif(d); return d

def xaml(d):
    o = ['<!-- Fichier produit par illustrations/dessiner.py -->',
         '<DrawingGroup xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">',
         f'<GeometryDrawing Geometry="M0 0H{W}V{H}H0Z"><GeometryDrawing.Brush><RadialGradientBrush MappingMode="Absolute" Center="{CX},{CY-20}" GradientOrigin="{CX},{CY-20}" RadiusX="1050" RadiusY="560"><GradientStop Color="{d.halo}" Offset="0" /><GradientStop Color="{d.mi}" Offset="0.42" /><GradientStop Color="{d.fond}" Offset="1" /></RadialGradientBrush></GeometryDrawing.Brush></GeometryDrawing>',
         f'<DrawingGroup><DrawingGroup.ClipGeometry><RectangleGeometry Rect="0,0,{W},{H}" /></DrawingGroup.ClipGeometry>',
         halo(d, 0, -20, 250, d.gl, .42)]
    for t, plein, trait, w, op in d.t:
        if t[0] == 'R': o.append(halo(d, *map(int, t[1:].split()), BRAISE, .6)); continue
        g = f'<GeometryDrawing Geometry="F1 {t}"' + (f' Brush="{teinte(plein, op)}"' if plein else '')
        o.append(g + (f'><GeometryDrawing.Pen><Pen Brush="{teinte(trait, op)}" Thickness="{w}" StartLineCap="Round" EndLineCap="Round" LineJoin="Round" /></GeometryDrawing.Pen></GeometryDrawing>' if trait else ' />'))
    return '\n'.join(o + ['</DrawingGroup>', '</DrawingGroup>']) + '\n'
def teinte(c, o): return c if o >= 1 else f'#{round(o*255):02X}{c[1:]}'
def halo(d, x, y, r, c, o): return f'<GeometryDrawing Geometry="{rond(x, y, r)}"><GeometryDrawing.Brush><RadialGradientBrush><GradientStop Color="{teinte(c, o)}" Offset="0" /><GradientStop Color="#00{c[1:]}" Offset="1" /></RadialGradientBrush></GeometryDrawing.Brush></GeometryDrawing>'

def svg(d):
    o = f'<svg viewBox="{CX-640} 0 1280 {H}" width="1280" height="{H}" style="background:radial-gradient(ellipse 820px 440px at 50% 45%,{d.halo},{d.mi} 42%,{d.fond})"><defs><radialGradient id="b"><stop stop-color="{BRAISE}" stop-opacity=".6"/><stop offset="1" stop-color="{BRAISE}" stop-opacity="0"/></radialGradient></defs>'
    for t, plein, trait, w, op in d.t:
        if t[0] == 'R': x, y, r = map(int, t[1:].split()); o += f'<circle cx="{CX+x}" cy="{CY+y}" r="{r}" fill="url(#b)"/>'; continue
        o += f'<path d="{t}" fill="{plein or "none"}" stroke="{trait or "none"}" stroke-width="{w}" opacity="{op}" stroke-linecap="round" stroke-linejoin="round"/>'
    return o + '</svg>'

if __name__ == '__main__':
    sortie = pathlib.Path(__file__).parent.parent / 'src' / 'SeamlessLauncher' / 'Art'
    sortie.mkdir(exist_ok=True)
    dessins = {j: dessine(j) for j in JEUX}
    for j, d in dessins.items(): (sortie / f'{j}.xaml').write_text(xaml(d), encoding='utf-8', newline='\n')
    if len(sys.argv) > 1: pathlib.Path(sys.argv[1]).write_text('<body style="margin:0">' + ''.join(map(svg, dessins.values())), encoding='utf-8')
