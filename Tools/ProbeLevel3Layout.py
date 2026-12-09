# -*- coding: utf-8 -*-
"""Sonda de layout del Nivel 3: lee la rejilla real 62x76 del DEM (float32) y
vuelca cotas, extension en metros, ubicacion de la cima, pendientes y mesetas.
Solo lectura.
"""
import numpy as np
from PIL import Image

SRC = r"Tools\_lvl3\output_hh.tif"
DEG_X = 0.0002777777777777778   # ModelPixelScale
DEG_Y = 0.0002777777777777778
LON0 = -97.95833334444444       # ModelTiepoint
LAT0 = 20.28750001111111

im = Image.open(SRC)
grid = np.array(im, dtype=np.float64)          # [fila, columna], fila 0 = norte
rows, cols = grid.shape
e_min, e_max = grid.min(), grid.max()
relief = e_max - e_min

lat_c = LAT0 - DEG_Y * rows * 0.5
m_per_deg_lon = 111319.49 * np.cos(np.radians(lat_c))
m_per_deg_lat = 110574.0
world_x = DEG_X * cols * m_per_deg_lon
world_z = DEG_Y * rows * m_per_deg_lat
cell_x = world_x / cols
cell_z = world_z / rows

print("=== DEM NIVEL 3 (output_hh.tif de rasters_COP310.tar.gz) ===")
print("  rejilla real        %d x %d  (X x Y)" % (cols, rows))
print("  cota min / max      %.2f / %.2f m   desnivel %.2f m" % (e_min, e_max, relief))
print("  media / std         %.2f / %.2f m" % (grid.mean(), grid.std()))
print("  extension real      %.1f x %.1f m" % (world_x, world_z))
print("  celda real          %.2f x %.2f m" % (cell_x, cell_z))
print("  centro geografico   lon %.6f  lat %.6f" % (LON0 + DEG_X * cols * 0.5, LAT0 - DEG_Y * rows * 0.5))

# --- cima y sima ---
jmax, imax = np.unravel_index(grid.argmax(), grid.shape)
jmin, imin = np.unravel_index(grid.argmin(), grid.shape)
def world(ix, jz):
    x = (ix + 0.5) / cols * world_x - world_x * 0.5
    z = world_z * 0.5 - (jz + 0.5) / rows * world_z   # fila 0 = norte = +Z
    return x, z
xmax_m, zmax_m = world(imax, jmax)
xmin_m, zmin_m = world(imin, jmin)
print("\n  CIMA  cota %.2f m  rejilla(%d,%d)  mundo(%.0f, %.0f)  norm(%.3f, %.3f)"
      % (e_max, imax, jmax, xmax_m, zmax_m, imax / (cols - 1), jmax / (rows - 1)))
print("  SIMA  cota %.2f m  rejilla(%d,%d)  mundo(%.0f, %.0f)  norm(%.3f, %.3f)"
      % (e_min, imin, jmin, xmin_m, zmin_m, imin / (cols - 1), jmin / (rows - 1)))

# --- mapa de cotas ---
print("\n=== MAPA DE COTAS (filas = norte arriba, columnas = oeste->este) ===")
R, C = 26, 31
hdr = "       " + "".join("%5d" % int(i * (cols - 1) / (C - 1)) for i in range(C))
print(hdr)
for j in range(R):
    jz = int(round(j * (rows - 1) / (R - 1)))
    line = "  f%2d  " % jz
    for i in range(C):
        ix = int(round(i * (cols - 1) / (C - 1)))
        line += "%5.0f" % grid[jz, ix]
    print(line)

# --- pendientes reales ---
gy, gx = np.gradient(grid, cell_z, cell_x)
slope = np.degrees(np.arctan(np.hypot(gx, gy)))
for lim in (25, 35, 45, 60):
    print("  pendiente <= %2d deg: %5.1f%% del mapa" % (lim, 100.0 * (slope <= lim).mean()))
print("  pendiente media %.1f deg, maxima %.1f deg" % (slope.mean(), slope.max()))

# --- mesetas: ventanas planas y altas ---
print("\n=== CANDIDATOS A MESETA (ventana 5x5, cota alta y plana) ===")
cands = []
for jz in range(2, rows - 2):
    for ix in range(2, cols - 2):
        w = grid[jz - 2:jz + 3, ix - 2:ix + 3]
        flat = w.max() - w.min()
        cands.append((flat, -w.mean(), ix, jz, w.mean(), slope[jz, ix]))
cands.sort()
seen = []
for flat, negmean, ix, jz, mean, sl in cands:
    if len(seen) >= 8:
        break
    if any(abs(ix - s[2]) < 6 and abs(jz - s[3]) < 6 for s in seen):
        continue
    seen.append((flat, negmean, ix, jz, mean, sl))
for flat, negmean, ix, jz, mean, sl in seen:
    xm, zm = world(ix, jz)
    print("  meseta rejilla(%2d,%2d) mundo(%5.0f,%5.0f) cota %6.1f m  desnivel 5x5 %4.1f m  pendiente %4.1f deg"
          % (ix, jz, xm, zm, mean, flat, sl))

# --- corredores de cota: donde esta cada franja ---
print("\n=== FRANJAS DE COTA (%% del mapa en cada rango) ===")
edges = [850, 950, 1050, 1150, 1250, 1350, 1450, 1550]
for k in range(len(edges) - 1):
    pct = 100.0 * ((grid >= edges[k]) & (grid < edges[k + 1])).mean()
    print("  %4d-%4d m : %5.1f%%" % (edges[k], edges[k + 1], pct))

print("\n=== PERFIL NORTE->SUR por la columna central (%d) ===" % (cols // 2))
for jz in range(0, rows, 4):
    print("  z=%+7.0f m  cota %6.1f m" % (world(cols // 2, jz)[1], grid[jz, cols // 2]))
