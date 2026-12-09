# -*- coding: utf-8 -*-
"""Sonda 2 del Nivel 3: mesetas altas, crestas y ruta de minimo coste desde el
valle sur hasta la cima real. Solo lectura.
"""
import heapq
import numpy as np
from PIL import Image

SRC = r"Tools\_lvl3\output_hh.tif"
DEG = 0.0002777777777777778
LON0, LAT0 = -97.95833334444444, 20.28750001111111

grid = np.array(Image.open(SRC), dtype=np.float64)
rows, cols = grid.shape
lat_c = LAT0 - DEG * rows * 0.5
wx = DEG * cols * 111319.49 * np.cos(np.radians(lat_c))
wz = DEG * rows * 110574.0
cx, cz = wx / cols, wz / rows

def world(ix, jz):
    return ((ix + 0.5) / cols * wx - wx * 0.5, wz * 0.5 - (jz + 0.5) / rows * wz)

gy, gx = np.gradient(grid, cz, cx)
slope = np.degrees(np.arctan(np.hypot(gx, gy)))

print("=== MESETAS ALTAS (5x5 plano, cota >= 1250 m) ===")
cands = []
for jz in range(2, rows - 2):
    for ix in range(2, cols - 2):
        w = grid[jz - 2:jz + 3, ix - 2:ix + 3]
        if w.mean() < 1250:
            continue
        cands.append((w.max() - w.min(), -w.mean(), ix, jz, w.mean(), slope[jz, ix]))
cands.sort()
if not cands:
    print("  ninguna")
for flat, negm, ix, jz, mean, sl in cands[:10]:
    xm, zm = world(ix, jz)
    print("  rejilla(%2d,%2d) mundo(%5.0f,%5.0f) cota %6.1f m  desnivel %4.1f m  pendiente %4.1f deg"
          % (ix, jz, xm, zm, mean, flat, sl))

print("\n=== MASCARA DE ALTURA (N arriba). '#'>=1400  '+'>=1300  '='>=1200  '.'>=1100  ' ' resto ===")
for jz in range(0, rows, 2):
    line = "  "
    for ix in range(0, cols, 1):
        v = grid[jz, ix]
        line += "#" if v >= 1400 else "+" if v >= 1300 else "=" if v >= 1200 else "." if v >= 1100 else " "
    print("%3d %s" % (jz, line))

print("\n=== MASCARA DE PENDIENTE (>45 deg = 'X') ===")
for jz in range(0, rows, 2):
    line = "  "
    for ix in range(0, cols, 1):
        s = slope[jz, ix]
        line += "X" if s > 45 else "/" if s > 30 else "."
    print("%3d %s" % (jz, line))

# ---- ruta de minimo coste: entrada sur -> cima ----
start = (34, 74)          # valle sur
goal = (59, 1)            # hombro de la cima, un poco al sur del borde
def cota(ix, jz):
    return grid[jz, ix]

print("\n=== RUTA DE MINIMO COSTE (%d,%d)cota%.0f -> (%d,%d)cota%.0f ==="
      % (start[0], start[1], cota(*start), goal[0], goal[1], cota(*goal)))
dist = {start: 0.0}
prev = {}
pq = [(0.0, start)]
NB = [(-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)]
while pq:
    d, u = heapq.heappop(pq)
    if d > dist.get(u, 1e18):
        continue
    if u == goal:
        break
    for dx, dz in NB:
        v = (u[0] + dx, u[1] + dz)
        if not (0 <= v[0] < cols and 0 <= v[1] < rows):
            continue
        step = np.hypot(dx * cx, dz * cz)
        rise = cota(*v) - cota(*u)
        s = abs(np.degrees(np.arctan2(rise, step)))
        if s > 38:                      # nada de escalar mas de 38 grados
            continue
        cost = step * (1.0 + (s / 12.0) ** 2)
        nd = d + cost
        if nd < dist.get(v, 1e18):
            dist[v] = nd
            prev[v] = u
            heapq.heappush(pq, (nd, v))
if goal in prev:
    path = [goal]
    while path[-1] != start:
        path.append(prev[path[-1]])
    path.reverse()
    length = sum(np.hypot((path[i + 1][0] - path[i][0]) * cx, (path[i + 1][1] - path[i][1]) * cz)
                 for i in range(len(path) - 1))
    rises = [abs(np.degrees(np.arctan2(cota(*path[i + 1]) - cota(*path[i]),
                                        np.hypot((path[i + 1][0] - path[i][0]) * cx,
                                                 (path[i + 1][1] - path[i][1]) * cz))))
             for i in range(len(path) - 1)]
    print("  alcanzada: %d celdas, largo %.0f m, pendiente media %.1f deg, max %.1f deg"
          % (len(path), length, np.mean(rises), np.max(rises)))
    print("  waypoints (mundo x,z / cota):")
    for k in range(0, len(path), max(1, len(path) // 10)):
        xm, zm = world(*path[k])
        print("    (%5.0f, %5.0f)  %6.1f m   rejilla%s" % (xm, zm, cota(*path[k]), path[k]))
    xm, zm = world(*path[-1])
    print("    (%5.0f, %5.0f)  %6.1f m   rejilla%s  <- FIN" % (xm, zm, cota(*path[-1]), path[-1]))
else:
    print("  NO hay ruta con pendiente <= 38 grados")
