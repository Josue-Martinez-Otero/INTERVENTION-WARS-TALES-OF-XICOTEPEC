using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Lee las cabeceras GeoTIFF de un .tif sin dependencias externas (parseo TIFF a mano)
// para recuperar la georreferencia que Unity descarta: escala de pixel, origen y formato.
public static class ReadGeoTiffTags
{
    const string TifPath = @"C:\Users\jops_\Downloads\rasters_COP30\xicotepec_1025.tif";

    public static string Execute()
    {
        var log = new StringBuilder();
        if (!File.Exists(TifPath)) return "no existe " + TifPath;
        var b = File.ReadAllBytes(TifPath);
        log.AppendLine($"bytes={b.Length:N0}");

        bool little = b[0] == 'I' && b[1] == 'I';
        if (!little && !(b[0] == 'M' && b[1] == 'M')) return "no parece TIFF";
        U16 = v => little ? (ushort)(v[0] | (v[1] << 8)) : (ushort)((v[0] << 8) | v[1]);
        U32 = v => little ? (uint)(v[0] | (v[1] << 8) | (v[2] << 16) | (v[3] << 24))
                          : (uint)((v[0] << 24) | (v[1] << 16) | (v[2] << 8) | v[3]);
        log.AppendLine($"byte order: {(little ? "little" : "big")}  magic={U16(Slice(b, 2, 2))}");

        uint ifd = U32(Slice(b, 4, 4));
        int entries = U16(Slice(b, (int)ifd, 2));
        log.AppendLine($"IFD@{ifd}  entradas={entries}\n");

        for (int i = 0; i < entries; i++)
        {
            int e = (int)ifd + 2 + i * 12;
            ushort tag = U16(Slice(b, e, 2));
            ushort type = U16(Slice(b, e + 2, 2));
            uint count = U32(Slice(b, e + 4, 4));
            int size = TypeSize(type) * (int)count;
            int valOff = size <= 4 ? e + 8 : (int)U32(Slice(b, e + 8, 4));

            string name = TagName(tag);
            if (name == null) continue;
            string val = type == 2 ? Encoding.ASCII.GetString(b, valOff, Math.Min((int)count, 200)).TrimEnd('\0')
                     : type == 3 ? JoinShorts(b, valOff, (int)count)
                     : type == 4 ? JoinUInts(b, valOff, (int)count)
                     : type == 12 ? JoinDoubles(b, valOff, (int)count, little)
                     : type == 16 ? "LONG8/" + count : $"(tipo {type}, {count} valores)";
            log.AppendLine($"  tag {tag,5} {name,-24} = {val}");
        }
        return log.ToString();
    }

    // --- pequeñas utilidades ---
    static Func<byte[], ushort> U16;
    static Func<byte[], uint> U32;

    static byte[] Slice(byte[] b, int off, int len) { var r = new byte[len]; Array.Copy(b, off, r, 0, len); return r; }
    static int TypeSize(int t) => t == 1 ? 1 : t == 2 ? 1 : t == 3 ? 2 : t == 4 ? 4 : t == 5 ? 8 : t == 12 ? 8 : t == 16 ? 8 : 1;

    static string JoinShorts(byte[] b, int off, int n)
    {
        var s = new StringBuilder();
        for (int i = 0; i < Math.Min(n, 12); i++) s.Append(U16(Slice(b, off + i * 2, 2))).Append(' ');
        return s.ToString();
    }
    static string JoinUInts(byte[] b, int off, int n)
    {
        var s = new StringBuilder();
        for (int i = 0; i < Math.Min(n, 12); i++) s.Append(U32(Slice(b, off + i * 4, 4))).Append(' ');
        return s.ToString();
    }
    static string JoinDoubles(byte[] b, int off, int n, bool little)
    {
        var s = new StringBuilder();
        for (int i = 0; i < Math.Min(n, 12); i++)
        {
            var raw = Slice(b, off + i * 8, 8);
            if (!little) Array.Reverse(raw);
            s.Append(BitConverter.ToDouble(raw, 0).ToString("G10")).Append("  ");
        }
        return s.ToString();
    }

    static string TagName(ushort tag)
    {
        switch (tag)
        {
            case 256: return "ImageWidth";
            case 257: return "ImageLength";
            case 258: return "BitsPerSample";
            case 259: return "Compression";
            case 262: return "Photometric";
            case 277: return "SamplesPerPixel";
            case 339: return "SampleFormat";
            case 33550: return "ModelPixelScale";
            case 33922: return "ModelTiepoint";
            case 34264: return "ModelTransformation";
            case 34735: return "GeoKeyDirectory";
            case 34736: return "GeoDoubleParams";
            case 34737: return "GeoAsciiParams";
            case 42113: return "GDAL_NODATA";
            default: return null;
        }
    }
}
