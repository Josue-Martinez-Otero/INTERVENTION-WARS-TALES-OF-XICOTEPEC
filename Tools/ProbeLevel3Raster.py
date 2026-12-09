# -*- coding: utf-8 -*-
"""Sonda de solo lectura del DEM del Nivel 3.
Lee la cabecera GeoTIFF (dimensiones, ModelPixelScale, ModelTiepoint) y el .raw
uint16 de 1025x1025, y vuelca min/max y un mapa ASCII de cotas normalizadas.
"""
import struct
import numpy as np

TIF = r"C:\Users\jops_\Downloads\rasters_COP30\xicotepec_nivel3_1025.tif"
RAW = r"C:\Users\jops_\Downloads\rasters_COP30\xicotepec_nivel3_1025.raw"

TAG_NAMES = {
    256: "ImageWidth", 257: "ImageLength", 258: "BitsPerSample", 259: "Compression",
    262: "Photometric", 277: "SamplesPerPixel", 339: "SampleFormat",
    33550: "ModelPixelScale", 33922: "ModelTiepoint", 34264: "ModelTransformation",
    34735: "GeoKeyDirectory", 34736: "GeoDoubleParams", 34737: "GeoAsciiParams",
    42113: "GDAL_NODATA",
}
TYPE_SIZE = {1: 1, 2: 1, 3: 2, 4: 4, 5: 8, 12: 8, 16: 8}


def read_tiff_tags(path):
    b = open(path, "rb").read()
    little = b[0:2] == b"II"
    e = "<" if little else ">"
    u16 = lambda o: struct.unpack(e + "H", b[o:o + 2])[0]
    u32 = lambda o: struct.unpack(e + "I", b[o:o + 4])[0]
    ifd = u32(4)
    n = u16(ifd)
    out = {"_bytes": len(b), "_little": little, "_ifd": ifd, "_entries": n}
    for i in range(n):
        p = ifd + 2 + i * 12
        tag = u16(p)
        typ = u16(p + 2)
        count = u32(p + 4)
        size = TYPE_SIZE.get(typ, 1) * count
        off = p + 8 if size <= 4 else u32(p + 8)
        name = TAG_NAMES.get(tag)
        if name is None:
            continue
        if typ == 2:
            val = b[off:off + min(count, 200)].decode("ascii", "replace").strip("\x00")
        elif typ == 3:
            val = [u16(off + k * 2) for k in range(min(count, 32))]
        elif typ == 4:
            val = [u32(off + k * 4) for k in range(min(count, 32))]
        elif typ == 12:
            val = list(struct.unpack(e + "%dd" % min(count, 32), b[off:off + 8 * min(count, 32)]))
        else:
            val = "(tipo %d, %d valores)" % (typ, count)
        out[name] = val
    return out


print("=== CABECERA GeoTIFF: xicotepec_nivel3_1025.tif ===")
tags = read_tiff_tags(TIF)
for k, v in tags.items():
    print("  %-22s %s" % (k, v))

print("\n=== DEM float32 dentro del .tif (si Pillow puede) ===")
try:
    from PIL import Image
    im = Image.open(TIF)
    print("  modo=%s  tamano=%s" % (im.mode, im.size))
    arr = np.array(im, dtype=np.float64)
    print("  min=%.5f  max=%.5f  media=%.5f  std=%.5f  desnivel=%.5f"
          % (arr.min(), arr.max(), arr.mean(), arr.std(), arr.max() - arr.min()))
    TIF_OK = True
except Exception as ex:
    print("  no se pudo leer con Pillow: %r" % (ex,))
    arr = None
    TIF_OK = False

print("\n=== .raw uint16 1025x1025 ===")
raw = np.fromfile(RAW, dtype="<u2")
print("  muestras=%d  esperado=%d  ok=%s" % (raw.size, 1025 * 1025, raw.size == 1025 * 1025))
g = raw.reshape(1025, 1025).astype(np.float64) / 65535.0
print("  normalizado: min=%.6f  max=%.6f" % (g.min(), g.max()))
if TIF_OK:
    print("  correlacion raw-normalizado vs tif-float: %s" %
          ("lineal" if abs(np.corrcoef(g.ravel(), arr.ravel())[0, 1] - 1.0) < 1e-6 else "NO lineal"))

nmin = None if not TIF_OK else arr.min()
nmax = None if not TIF_OK else arr.max()

print("\n=== MAPA DE COTAS (24 filas x 40 columnas, norte arriba) ===")
R, C = 24, 40
for j in range(R):
    row = []
    for i in range(C):
        py = int((j + 0.5) * 1025 / R)
        px = int((i + 0.5) * 1025 / C)
        v = g[py, px]
        row.append("%5.1f" % (v * 100.0) if not TIF_OK else "%6.0f" % (nmin + v * (nmax - nmin)))
    print("  " + " ".join(row))

print("\n=== PERFIL POR FILAS (cota en el centro de cada fila) ===")
for j in range(0, R):
    py = int((j + 0.5) * 1025 / R)
    band = g[py, :]
    if TIF_OK:
        print("  fila %2d  y_norm=%.3f  min=%7.1f  max=%7.1f" %
              (j, j / (R - 1), nmin + band.min() * (nmax - nmin), nmin + band.max() * (nmax - nmin)))
    else:
        print("  fila %2d  y_norm=%.3f  min_norm=%.4f  max_norm=%.4f" %
              (j, j / (R - 1), band.min(), band.max()))
