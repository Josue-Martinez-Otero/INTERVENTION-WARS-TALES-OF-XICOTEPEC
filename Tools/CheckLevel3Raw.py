# -*- coding: utf-8 -*-
"""Comprueba que el .raw de 1025 reproduzca el tif fuente 62x76, y detecta si esta
volteado en vertical. Solo lectura."""
import numpy as np
from PIL import Image

TIF = r"Tools\_lvl3\output_hh.tif"
RAW = r"C:\Users\jops_\Downloads\rasters_COP30\xicotepec_nivel3_1025.raw"
MIN, MAX = 893.53040, 1500.64771

tif = np.array(Image.open(TIF), dtype=np.float64)      # [fila 0 = norte, col 0 = oeste]
raw = (np.fromfile(RAW, dtype="<u2").reshape(1025, 1025).astype(np.float64) / 65535.0)
raw_e = MIN + raw * (MAX - MIN)

def tif_at(u, v):        # v=0 sur, v=1 norte (convencion de Unity)
    fx = u * (tif.shape[1] - 1); fy = (1.0 - v) * (tif.shape[0] - 1)
    return tif[int(round(fy)), int(round(fx))], fx, fy

def raw_at(u, v, flip=False):
    fx = u * 1024.0; fy = (1.0 - v) * 1024.0
    if flip:
        fy = 1024.0 - fy
    return raw_e[int(round(fy)), int(round(fx))], fx, fy

print("=== COMPARACION tif fuente vs .raw 1025 (misma u,v) ===")
print("  %-22s %8s %8s %8s" % ("punto (u,v)", "tif", "raw", "raw-volteado"))
tests = [("base        ", 0.0724, 0.6118), ("giro norte  ", 0.1553, 0.9113),
         ("franja      ", 0.4778, 0.8770), ("falda       ", 0.6835, 0.8856),
         ("meseta      ", 0.8308, 0.9147), ("cima NE     ", 0.9672, 0.9867),
         ("centro      ", 0.5, 0.5), ("sur-centro  ", 0.55, 0.03)]
for label, u, v in tests:
    t, _, _ = tif_at(u, v)
    r, _, _ = raw_at(u, v)
    rf, _, _ = raw_at(u, v, flip=True)
    print("  %-22s %8.1f %8.1f %8.1f" % (label, t, r, rf))

# correlacion global en rejilla 40x40
us = np.linspace(0.02, 0.98, 40)
vs = np.linspace(0.02, 0.98, 40)
A, B, C = [], [], []
for v in vs:
    for u in us:
        A.append(tif_at(u, v)[0]); B.append(raw_at(u, v)[0]); C.append(raw_at(u, v, flip=True)[0])
A, B, C = map(np.array, (A, B, C))
print("\n  correlacion tif~raw          %.5f   error medio %.1f m  max %.1f m"
      % (np.corrcoef(A, B)[0, 1], np.abs(A - B).mean(), np.abs(A - B).max()))
print("  correlacion tif~raw-volteado %.5f   error medio %.1f m  max %.1f m"
      % (np.corrcoef(A, C)[0, 1], np.abs(A - C).mean(), np.abs(A - C).max()))

print("\n  tif  min %.1f max %.1f" % (tif.min(), tif.max()))
print("  raw  min %.1f max %.1f" % (raw_e.min(), raw_e.max()))
