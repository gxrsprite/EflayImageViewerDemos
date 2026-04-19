using System;
using System.Collections.Generic;

public readonly struct ColorStop
{
    public readonly double Position; // 0~1
    public readonly byte R;
    public readonly byte G;
    public readonly byte B;

    public ColorStop(double position, byte r, byte g, byte b)
    {
        Position = position;
        R = r;
        G = g;
        B = b;
    }
}

public static class PseudoColorFilterFactory
{
    #region Public - Create Filter

    /// <summary>
    /// 创建 8bit 灰度 -> RGB 伪彩滤镜。
    /// 名称忽略大小写。
    /// 可通过 customTables 传入外部配置表，例如 y6r/y6t/y4r/y4t/diff。
    /// </summary>
    public static ImageFilterHelper.GrayToColorFilter8 CreateGray8Filter(
        string name,
        IReadOnlyDictionary<string, PseudoColorRgb[]>? customTables = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentNullException(nameof(name));

        var table = ResolveTable(name, customTables);

        return (byte src, out byte r, out byte g, out byte b) =>
        {
            var c = table[src];
            r = c.R;
            g = c.G;
            b = c.B;
        };
    }

    /// <summary>
    /// 创建 16bit 灰度 -> RGB 伪彩滤镜。
    /// 会根据 realDepth 将 16bit 值压缩到 0~255 后查表。
    /// 名称忽略大小写。
    /// 可通过 customTables 传入外部配置表，例如 y6r/y6t/y4r/y4t/diff。
    /// </summary>
    public static ImageFilterHelper.Gray16ToColorFilter CreateGray16Filter(
        string name,
        int realDepth = 16,
        IReadOnlyDictionary<string, PseudoColorRgb[]>? customTables = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentNullException(nameof(name));

        var table = ResolveTable(name, customTables);

        int maxValue = realDepth >= 16 ? 65535 : ((1 << realDepth) - 1);
        if (maxValue <= 0)
            maxValue = 65535;

        return (ushort src, out byte r, out byte g, out byte b) =>
        {
            int v = src;
            if (v > maxValue)
                v = maxValue;

            byte idx = (byte)((v * 255 + (maxValue / 2)) / maxValue);

            var c = table[idx];
            r = c.R;
            g = c.G;
            b = c.B;
        };
    }

    #endregion

    #region Public - Resolve Table

    /// <summary>
    /// 根据名称获取伪彩表。
    /// 名称忽略大小写。
    /// 先查 customTables，再查内置表。
    /// 返回值始终为长度 256 的新数组或传入数组引用。
    /// </summary>
    public static PseudoColorRgb[] ResolveTable(
        string name,
        IReadOnlyDictionary<string, PseudoColorRgb[]>? customTables = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentNullException(nameof(name));

        if (TryGetCustomTable(name, customTables, out var custom))
        {
            ValidateTable(custom, name);
            return custom;
        }

        switch (NormalizeName(name))
        {
            case "jet":
                return CreateJetTable();

            case "hsv":
                return CreateHsvTable();

            case "turbo":
                return CreateTurboTable();

            case "viridis":
                return CreateViridisTable();

            case "inferno":
                return CreateInfernoTable();

            case "magma":
                return CreateMagmaTable();

            case "cividis":
                return CreateCividisTable();

            default:
                throw new KeyNotFoundException($"Unknown pseudo color table: {name}");
        }
    }

    #endregion

    #region Public - Built-in Tables

    public static PseudoColorRgb[] CreateJetTable()
    {
        var table = new PseudoColorRgb[256];
        FillJetTable(table);
        return table;
    }

    public static PseudoColorRgb[] CreateHsvTable()
    {
        var table = new PseudoColorRgb[256];
        FillHsvTable(table);
        return table;
    }

    public static PseudoColorRgb[] CreateTurboTable()
    {
        var table = new PseudoColorRgb[256];
        FillTurboTable(table);
        return table;
    }

    public static PseudoColorRgb[] CreateViridisTable()
    {
        return BuildGradientTable(
            new ColorStop(0.00, 68, 1, 84),
            new ColorStop(0.25, 59, 82, 139),
            new ColorStop(0.50, 33, 145, 140),
            new ColorStop(0.75, 94, 201, 98),
            new ColorStop(1.00, 253, 231, 37)
        );
    }

    public static PseudoColorRgb[] CreateInfernoTable()
    {
        return BuildGradientTable(
            new ColorStop(0.00, 0, 0, 4),
            new ColorStop(0.25, 87, 15, 109),
            new ColorStop(0.50, 187, 55, 84),
            new ColorStop(0.75, 249, 142, 8),
            new ColorStop(1.00, 252, 255, 164)
        );
    }

    public static PseudoColorRgb[] CreateMagmaTable()
    {
        return BuildGradientTable(
            new ColorStop(0.00, 0, 0, 4),
            new ColorStop(0.25, 80, 18, 123),
            new ColorStop(0.50, 182, 54, 121),
            new ColorStop(0.75, 251, 136, 97),
            new ColorStop(1.00, 252, 253, 191)
        );
    }

    public static PseudoColorRgb[] CreateCividisTable()
    {
        return BuildGradientTable(
            new ColorStop(0.00, 0, 32, 76),
            new ColorStop(0.25, 40, 82, 119),
            new ColorStop(0.50, 101, 125, 118),
            new ColorStop(0.75, 170, 170, 110),
            new ColorStop(1.00, 255, 233, 69)
        );
    }

    #endregion

    #region Public - Fill Built-in Tables

    public static void FillJetTable(Span<PseudoColorRgb> table)
    {
        EnsureMinLength256(table);

        for (int i = 0; i < 256; i++)
        {
            double x = i / 255.0;

            double r = Clamp01(1.5 - Math.Abs(4.0 * x - 3.0));
            double g = Clamp01(1.5 - Math.Abs(4.0 * x - 2.0));
            double b = Clamp01(1.5 - Math.Abs(4.0 * x - 1.0));

            table[i] = new PseudoColorRgb(
                ToByte255(r),
                ToByte255(g),
                ToByte255(b));
        }
    }

    public static void FillHsvTable(Span<PseudoColorRgb> table)
    {
        EnsureMinLength256(table);

        for (int i = 0; i < 256; i++)
        {
            double h = (i / 255.0) * 360.0;
            HsvToRgb(h, 1.0, 1.0, out byte r, out byte g, out byte b);
            table[i] = new PseudoColorRgb(r, g, b);
        }
    }

    public static void FillTurboTable(Span<PseudoColorRgb> table)
    {
        EnsureMinLength256(table);

        for (int i = 0; i < 256; i++)
        {
            double x = i / 255.0;

            double r = 0.13572138
                     + 4.61539260 * x
                     - 42.66032258 * x * x
                     + 132.13108234 * x * x * x
                     - 152.94239396 * x * x * x * x
                     + 59.28637943 * x * x * x * x * x;

            double g = 0.09140261
                     + 2.19418839 * x
                     + 4.84296658 * x * x
                     - 14.18503333 * x * x * x
                     + 4.27729857 * x * x * x * x
                     + 2.82956604 * x * x * x * x * x;

            double b = 0.10667330
                     + 12.64194608 * x
                     - 60.58204836 * x * x
                     + 110.36276771 * x * x * x
                     - 89.90310912 * x * x * x * x
                     + 27.34824973 * x * x * x * x * x;

            table[i] = new PseudoColorRgb(
                ToByte255(r),
                ToByte255(g),
                ToByte255(b));
        }
    }

    #endregion

    #region Public - Gradient Builder

    public static PseudoColorRgb[] BuildGradientTable(params ColorStop[] stops)
    {
        if (stops == null || stops.Length < 2)
            throw new ArgumentException("At least 2 color stops are required.", nameof(stops));

        var table = new PseudoColorRgb[256];

        for (int i = 0; i < 256; i++)
        {
            double x = i / 255.0;

            int j = 0;
            while (j < stops.Length - 2 && x > stops[j + 1].Position)
                j++;

            var s0 = stops[j];
            var s1 = stops[j + 1];

            double denom = s1.Position - s0.Position;
            double t = denom == 0 ? 0 : (x - s0.Position) / denom;

            if (t < 0) t = 0;
            if (t > 1) t = 1;

            byte r = (byte)(s0.R + (s1.R - s0.R) * t + 0.5);
            byte g = (byte)(s0.G + (s1.G - s0.G) * t + 0.5);
            byte b = (byte)(s0.B + (s1.B - s0.B) * t + 0.5);

            table[i] = new PseudoColorRgb(r, g, b);
        }

        return table;
    }

    #endregion

    #region Private - Custom Tables

    private static bool TryGetCustomTable(
        string name,
        IReadOnlyDictionary<string, PseudoColorRgb[]>? customTables,
        out PseudoColorRgb[] table)
    {
        table = null!;

        if (customTables == null || customTables.Count == 0)
            return false;

        foreach (var kv in customTables)
        {
            if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                table = kv.Value;
                return true;
            }
        }

        return false;
    }

    #endregion

    #region Private - Validation

    private static void ValidateTable(PseudoColorRgb[] table, string name)
    {
        if (table == null)
            throw new ArgumentNullException(nameof(table), $"Pseudo color table '{name}' is null.");

        if (table.Length != 256)
            throw new ArgumentException($"Pseudo color table '{name}' length must be 256.");
    }

    private static void EnsureMinLength256(Span<PseudoColorRgb> table)
    {
        if (table.Length < 256)
            throw new ArgumentException("Table length must be at least 256.", nameof(table));
    }

    #endregion

    #region Private - Name Normalize

    private static string NormalizeName(string name)
    {
        return name.Trim().ToLowerInvariant();
    }

    #endregion

    #region Private - Color Math

    private static void HsvToRgb(
        double h,
        double s,
        double v,
        out byte r,
        out byte g,
        out byte b)
    {
        h %= 360.0;
        if (h < 0) h += 360.0;

        double c = v * s;
        double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        double m = v - c;

        double rf, gf, bf;

        if (h < 60)
        {
            rf = c; gf = x; bf = 0;
        }
        else if (h < 120)
        {
            rf = x; gf = c; bf = 0;
        }
        else if (h < 180)
        {
            rf = 0; gf = c; bf = x;
        }
        else if (h < 240)
        {
            rf = 0; gf = x; bf = c;
        }
        else if (h < 300)
        {
            rf = x; gf = 0; bf = c;
        }
        else
        {
            rf = c; gf = 0; bf = x;
        }

        r = ToByte255(rf + m);
        g = ToByte255(gf + m);
        b = ToByte255(bf + m);
    }

    private static double Clamp01(double v)
    {
        if (v < 0) return 0;
        if (v > 1) return 1;
        return v;
    }

    private static byte ToByte255(double v)
    {
        v = Clamp01(v);
        return (byte)(v * 255.0 + 0.5);
    }

    #endregion
}