using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Ruifei.ImageDtoOps;

public sealed class RemapPreparedMap : IDisposable
{
    private int _disposed;

    public int Width { get; set; }
    public int Height { get; set; }

    public int SourceWidth { get; set; }
    public int SourceHeight { get; set; }

    public RemapInterpolationMode InterpolationMode { get; set; }
    public RemapBorderMode BorderMode { get; set; }

    /// <summary>
    /// 每像素缓存结构对应的总元素数
    /// Nearest: count
    /// Bilinear: count
    /// Lanczos4: count * 8
    /// </summary>
    public int PixelCount => checked(Width * Height);

    #region Nearest
    public int[]? NearestX { get; set; }
    public int[]? NearestY { get; set; }
    #endregion

    #region Bilinear
    public int[]? X0 { get; set; }
    public int[]? Y0 { get; set; }
    public int[]? X1 { get; set; }
    public int[]? Y1 { get; set; }
    public float[]? Wx { get; set; }
    public float[]? Wy { get; set; }
    #endregion

    #region Lanczos4
    /// <summary>
    /// 长度 = PixelCount * 8
    /// 第 p 个像素第 k 个 tap:
    /// XTapIndices[p * 8 + k]
    /// </summary>
    public int[]? XTapIndices { get; set; }
    public int[]? YTapIndices { get; set; }

    /// <summary>
    /// 长度 = PixelCount * 8
    /// </summary>
    public float[]? XTapWeights { get; set; }
    public float[]? YTapWeights { get; set; }
    #endregion

    public void Validate()
    {
        if (Width <= 0) throw new InvalidOperationException("Width must be > 0.");
        if (Height <= 0) throw new InvalidOperationException("Height must be > 0.");
        if (SourceWidth <= 0) throw new InvalidOperationException("SourceWidth must be > 0.");
        if (SourceHeight <= 0) throw new InvalidOperationException("SourceHeight must be > 0.");

        int count = PixelCount;

        switch (InterpolationMode)
        {
            case RemapInterpolationMode.Nearest:
                if (NearestX == null || NearestY == null)
                    throw new InvalidOperationException("Nearest cache is incomplete.");
                if (NearestX.Length != count || NearestY.Length != count)
                    throw new InvalidOperationException("Nearest cache length mismatch.");
                break;

            case RemapInterpolationMode.Bilinear:
                if (X0 == null || Y0 == null || X1 == null || Y1 == null || Wx == null || Wy == null)
                    throw new InvalidOperationException("Bilinear cache is incomplete.");
                if (X0.Length != count || Y0.Length != count || X1.Length != count || Y1.Length != count ||
                    Wx.Length != count || Wy.Length != count)
                    throw new InvalidOperationException("Bilinear cache length mismatch.");
                break;

            case RemapInterpolationMode.Lanczos4:
                int tapLen = checked(count * 8);
                if (XTapIndices == null || YTapIndices == null || XTapWeights == null || YTapWeights == null)
                    throw new InvalidOperationException("Lanczos4 cache is incomplete.");
                if (XTapIndices.Length != tapLen || YTapIndices.Length != tapLen ||
                    XTapWeights.Length != tapLen || YTapWeights.Length != tapLen)
                    throw new InvalidOperationException("Lanczos4 cache length mismatch.");
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(InterpolationMode));
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        NearestX = null;
        NearestY = null;

        X0 = null;
        Y0 = null;
        X1 = null;
        Y1 = null;
        Wx = null;
        Wy = null;

        XTapIndices = null;
        YTapIndices = null;
        XTapWeights = null;
        YTapWeights = null;

        GC.SuppressFinalize(this);
    }

    ~RemapPreparedMap()
    {
        Dispose();
    }
}