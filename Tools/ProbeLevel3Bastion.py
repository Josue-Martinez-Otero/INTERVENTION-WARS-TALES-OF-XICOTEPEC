# -*- coding: utf-8 -*-
"""Sonda 3 del Nivel 3: elige la meseta del bastion dentro del macizo NE y localiza
4 crestas alrededor para los generadores de escudo. Solo lectura.
"""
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

def cell(xm, zm):
    ix = int(round((xm + wx * 0.5) / wx * cols - 0.5))
    jz = int(round((wz * 0.5 - zm) / wz * rows - 0.5))
    return max(0, min(cols - 1, ix)), max(0, min(rows - 1, jz))

gy, gx = np.gradient(grid, cz, cx)
slope = np.degrees(np.arctan(np.hypot(gx, gy)))

print("=== MESETAS EN EL MACIZO NE (ventana 7x7, cota>=1250, interior) ===")
cands = []
for jz in range(6, 30):                 # z de +980 a +250
    for ix in range(30, 52):            # x de -20 a +620
        w = grid[jz - 3:jz + 4, ix - 3:ix + 4]
        if w.mean() < 1250:
            continue
        cands.append((w.max() - w.min(), -w.mean(), ix, jz, w.mean(), slope[jz, ix]))
cands.sort()
for flat, negm, ix, jz, mean, sl in cands[:6]:
    xm, zm = world(ix, jz)
    print("  rejilla(%2d,%2d) mundo(%5.0f,%5.0f) cota %6.1f m  desnivel 7x7 %4.1f m  pendiente %4.1f deg"
          % (ix, jz, xm, zm, mean, flat, sl))

if not cands:
    print("  ninguna"); raise SystemExit

flat, negm, ix0, jz0, cota0, sl0 = cands[0]
xm0, zm0 = world(ix0, jz0)
print("\n=== BASTION ELEGIDO: mundo (%.0f, %.0f) cota %.1f m ===" % (xm0, zm0, cota0))

print("\n=== PERFIL este-oeste por el bastion (z=%.0f) ===" % zm0)
for ix in range(max(0, ix0 - 12), min(cols, ix0 + 13), 2):
    xm, _ = world(ix, jz0)
    print("  x=%+6.0f m  cota %6.1f m  pendiente %4.1f deg" % (xm, grid[jz0, ix], slope[jz0, ix]))

print("\n=== PERFIL sur-norte por el bastion (x=%.0f) ===" % xm0)
for jz in range(max(0, jz0 - 12), min(rows, jz0 + 13), 2):
    _, zm = world(ix0, jz)
    print("  z=%+6.0f m  cota %6.1f m  pendiente %4.1f deg" % (zm, grid[jz, ix0], slope[jz, ix0]))

print("\n=== 4 CRESTAS ALREDEDOR (maximo de cota en cada cuadrante, radio 8-20 celdas) ===")
for name, sx, sz in (("NO", -1, +1), ("NE", +1, +1), ("SO", -1, -1), ("SE", +1, -1)):
    best = None
    for jz in range(max(0, jz0 - 20), min(rows, jz0 + 21)):
        for ix in range(max(0, ix0 - 20), min(cols, ix0 + 21)):
            dx, dz = ix - ix0, jz - jz0
            r = np.hypot(dx, dz)
            if r < 8 or r > 20:
                continue
            if np.sign(dx) != sx or np.sign(dz) != sz:
                continue
            key = (grid[jz, ix], -r)
            if best is None or key > best[0]:
                best = (key, ix, jz)
    if best:
        _, ix, jz = best
        xm, zm = world(ix, jz)
        print("  cresta %s  rejilla(%2d,%2d) mundo(%5.0f,%5.0f) cota %6.1f m  pendiente %4.1f deg"
              % (name, ix, jz, xm, zm, grid[jz, ix], slope[jz, ix]))

print("\n=== RUTA BASE OESTE -> BASTION (minimo coste, <=30 deg) ===")
import heapq
start = cell(-769, 261)
goal = (ix0, jz0)
print("  inicio rejilla%s cota %.0f   fin rejilla%s cota %.0f"
      % (start, grid[start[1], start[0]], goal, grid[goal[1], goal[0]]))
dist = {start: 0.0}; prev = {}; pq = [(0.0, start)]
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
        rise = grid[v[1], v[0]] - grid[u[1], u[0]]
        s = abs(np.degrees(np.arctan2(rise, step)))
        if s > 30:
            continue
        nd = d + step * (1.0 + (s / 10.0) ** 2)
        if nd < dist.get(v, 1e18):
            dist[v] = nd; prev[v] = u; heapq.heappush(pq, (nd, v))
if goal in prev:
    path = [goal]
    while path[-1] != start:
        path.append(prev[path[-1]])
    path.reverse()
    length = sum(np.hypot((path[i + 1][0] - path[i][0]) * cx, (path[i + 1][1] - path[i][1]) * cz)
                 for i in range(len(path) - 1))
    print("  alcanzada: %d celdas, %.0f m" % (len(path), length))
    for k in range(0, len(path), max(1, len(path) // 12)):
        xm, zm = world(*path[k])
        print("    u=%.4f v=%.4f  mundo(%5.0f,%5.0f)  cota %6.1f m"
              % (path[k][0] / (cols - 1), path[k][1] / (rows - 1), xm, zm, grid[path[k][1], path[k][0]]))
    xm, zm = world(*path[-1])
    print("    u=%.4f v=%.4f  mundo(%5.0f,%5.0f)  cota %6.1f m  <- FIN"
          % (path[-1][0] / (cols - 1), path[-1][1] / (rows - 1), xm, zm, grid[path[-1][1], path[-1][0]]))
else:
    print("  sin ruta con <=30 deg")
