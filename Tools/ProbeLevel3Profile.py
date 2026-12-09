# -*- coding: utf-8 -*-
"""Diagnostico del perfil del camino del Nivel 3: replica la polilinea y la cota
natural a lo largo de la traza para ver donde se desvia. Solo lectura."""
import numpy as np
from PIL import Image

SRC = r"Tools\_lvl3\output_hh.tif"
MIN, MAX = 893.53040, 1500.64771
grid = np.array(Image.open(SRC), dtype=np.float64)
rows, cols = grid.shape
WX, WZ = 1798.36, 2334.34

def elev(u, v):
    fx = u * (cols - 1)
    fy = (1.0 - v) * (rows - 1)
    x0 = min(int(fx), cols - 2); y0 = min(int(fy), rows - 2)
    tx, ty = fx - x0, fy - y0
    a = grid[y0, x0] * (1 - tx) + grid[y0, x0 + 1] * tx
    b = grid[y0 + 1, x0] * (1 - tx) + grid[y0 + 1, x0 + 1] * tx
    return a * (1 - ty) + b * ty

ROUTE = [(0.0724,0.6118),(0.0440,0.7056),(0.0385,0.7999),(0.0607,0.8856),(0.1553,0.9113),
         (0.2609,0.8984),(0.3666,0.8856),(0.4778,0.8770),(0.5834,0.8770),(0.6835,0.8856),
         (0.7669,0.8984),(0.8308,0.9147)]
pts = [(u*WX, v*WZ) for u, v in ROUTE]
cum = [0.0]
for i in range(1, len(pts)):
    cum.append(cum[-1] + np.hypot(pts[i][0]-pts[i-1][0], pts[i][1]-pts[i-1][1]))
total = cum[-1]

def point_at(s):
    s = max(0.0, min(total, s))
    for i in range(1, len(pts)):
        if s > cum[i]:
            continue
        seg = cum[i]-cum[i-1]
        t = 0.0 if seg < 1e-4 else (s-cum[i-1])/seg
        return (pts[i-1][0]+(pts[i][0]-pts[i-1][0])*t, pts[i-1][1]+(pts[i][1]-pts[i-1][1])*t)
    return pts[-1]

print("largo total %.1f m" % total)
n = int(total/4)+1
prof = []
for i in range(n):
    p = point_at(i*total/(n-1))
    prof.append(elev(p[0]/WX, p[1]/WZ))
prof = np.array(prof)

print("\n=== COTA NATURAL CADA 20 MUESTRAS (80 m) ===")
prev = None
for i in range(0, n, 20):
    p = point_at(i*total/(n-1))
    d = "" if prev is None else "  d=%+6.1f" % (prof[i]-prev)
    print("  s=%5.0f m  mundo(%6.0f,%6.0f)  cota %7.1f%s" % (i*4, p[0]-WX/2, p[1]-WZ/2, prof[i], d))
    prev = prof[i]

# media movil como el builder
win = 22
smooth = np.array([prof[max(0,i-win):min(n,i+win+1)].mean() for i in range(n)])
print("\n=== DESVIO media movil (win=%d) ===" % win)
dev = smooth-prof
print("  max |desvio| = %.1f m  en s=%.0f m" % (np.abs(dev).max(), np.abs(dev).argmax()*4))
for i in range(0, n, 40):
    print("  s=%5.0f  natural %7.1f  suave %7.1f  desvio %+6.1f" % (i*4, prof[i], smooth[i], dev[i]))

print("\n=== PENDIENTE DE LA TRAZA (grados, ventana 20 m) ===")
worst = 0
for i in range(10, n-10):
    g = abs(np.degrees(np.arctan2(prof[i+5]-prof[i-5], 40.0)))
    if g > worst:
        worst = g; worst_s = i*4
print("  maxima %.1f grados en s=%.0f m" % (worst, worst_s))
