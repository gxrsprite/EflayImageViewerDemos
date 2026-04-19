using System;
using System.Runtime.InteropServices;
using System.Threading;

public abstract class ImageBufferDtoBase : IDisposable
{
    private int _disposed;

    public bool EnableFinalizerFallback { get; }

    protected ImageBufferDtoBase(bool enableFinalizerFallback = true)
    {
        EnableFinalizerFallback = enableFinalizerFallback;

        if (!enableFinalizerFallback)
        {
            GC.SuppressFinalize(this);
        }
    }

    public int ImageWidth { get; set; }
    public int ImageHeight { get; set; }

    /// <summary>
    /// 占用空间位数，8/16
    /// </summary>
    public int ImageDepth { get; set; }

    /// <summary>
    /// 原始有效位深，比如 8/10/12/14/16
    /// </summary>
    public int RealDepth { get; set; }

    /// <summary>
    /// 主图像非托管指针
    /// </summary>
    public IntPtr Image { get; set; }

    /// <summary>
    /// 主图像托管数据
    /// </summary>
    public byte[]? ImageBytes { get; set; }

    /// <summary>
    /// Alpha 非托管指针，固定 8bit
    /// </summary>
    public IntPtr Alpha { get; set; }

    /// <summary>
    /// Alpha 托管数据，固定 8bit
    /// </summary>
    public byte[]? AlphaBytes { get; set; }

    public int ImageChannel { get; set; }

    /// <summary>
    /// 每行字节数。为 0 时按无 padding 处理
    /// </summary>
    public int StrideBytesPerRow { get; set; }

    public ImageMemoryMode ImageMemoryMode { get; set; }
    public ImageMemoryMode AlphaMemoryMode { get; set; }

    /// <summary>
    /// 获取主图每像素字节数
    /// </summary>
    public int GetBytesPerPixel()
    {
        ThrowIfDisposed();

        if (ImageChannel <= 0)
            throw new InvalidOperationException("ImageChannel must be > 0.");

        if (ImageDepth != 8 && ImageDepth != 16)
            throw new InvalidOperationException("ImageDepth must be 8 or 16.");

        checked
        {
            return ImageChannel * (ImageDepth / 8);
        }
    }

    /// <summary>
    /// 当 StrideBytesPerRow 为 0 时，自动按无 padding 计算
    /// </summary>
    public int GetStrideBytesPerRow()
    {
        ThrowIfDisposed();

        if (StrideBytesPerRow > 0)
            return StrideBytesPerRow;

        checked
        {
            return ImageWidth * GetBytesPerPixel();
        }
    }

    /// <summary>
    /// Alpha 固定 8bit 单通道时的 stride
    /// </summary>
    public int GetAlphaStrideBytesPerRow()
    {
        ThrowIfDisposed();

        checked
        {
            return ImageWidth;
        }
    }

    public bool HasUnmanagedImage => Image != IntPtr.Zero;
    public bool HasManagedImage => ImageBytes != null && ImageBytes.Length > 0;

    public bool HasUnmanagedAlpha => Alpha != IntPtr.Zero;
    public bool HasManagedAlpha => AlphaBytes != null && AlphaBytes.Length > 0;

    public bool HasAnyImage => HasUnmanagedImage || HasManagedImage;
    public bool HasAnyAlpha => HasUnmanagedAlpha || HasManagedAlpha;

    public bool IsManagedImage => !HasUnmanagedImage && HasManagedImage;
    public bool IsUnmanagedImage => HasUnmanagedImage;

    public bool IsManagedAlpha => !HasUnmanagedAlpha && HasManagedAlpha;
    public bool IsUnmanagedAlpha => HasUnmanagedAlpha;

    /// <summary>
    /// 主图像理论最小缓冲区大小
    /// </summary>
    public int GetImageBufferSize()
    {
        ThrowIfDisposed();

        checked
        {
            return GetStrideBytesPerRow() * ImageHeight;
        }
    }

    /// <summary>
    /// Alpha 理论最小缓冲区大小（固定8bit单通道）
    /// </summary>
    public int GetAlphaBufferSize()
    {
        ThrowIfDisposed();

        checked
        {
            return GetAlphaStrideBytesPerRow() * ImageHeight;
        }
    }

    /// <summary>
    /// 只检查结构是否基本可用
    /// </summary>
    public virtual void ValidateBasic()
    {
        ThrowIfDisposed();

        if (ImageWidth <= 0)
            throw new InvalidOperationException("ImageWidth must be > 0.");

        if (ImageHeight <= 0)
            throw new InvalidOperationException("ImageHeight must be > 0.");

        if (ImageChannel <= 0)
            throw new InvalidOperationException("ImageChannel must be > 0.");

        if (ImageDepth != 8 && ImageDepth != 16)
            throw new InvalidOperationException("ImageDepth must be 8 or 16.");

        if (RealDepth <= 0)
            RealDepth = ImageDepth;

        if (!HasAnyImage)
            throw new InvalidOperationException("Image or ImageBytes must be provided.");
    }

    ~ImageBufferDtoBase()
    {
        Dispose(false);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        ReleaseUnmanaged();

        if (disposing)
        {
            ImageBytes = null;
            AlphaBytes = null;
        }

        ImageMemoryMode = ImageBytes != null ? ImageMemoryMode.Managed : ImageMemoryMode.None;
        AlphaMemoryMode = AlphaBytes != null ? ImageMemoryMode.Managed : ImageMemoryMode.None;
    }

    protected unsafe virtual void ReleaseUnmanaged()
    {
        if (Image != IntPtr.Zero && ImageMemoryMode == ImageMemoryMode.Owned)
        {
            NativeMemory.Free(Image.ToPointer());
            Image = IntPtr.Zero;
        }

        if (Alpha != IntPtr.Zero && AlphaMemoryMode == ImageMemoryMode.Owned)
        {
            NativeMemory.Free(Alpha.ToPointer());
            Alpha = IntPtr.Zero;
        }
    }

    protected void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposed) != 0)
            throw new ObjectDisposedException(GetType().Name);
    }
}
