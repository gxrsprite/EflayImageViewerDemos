
using System;
using System.Buffers;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

public class BigMemory
{
    public static MemoryInfo ReadFromFile(string path)
    {
        int bufferSize = 102400;
        MemoryInfo memoryInfo = new MemoryInfo();

        long offset = 0;
        FileInfo fi = new FileInfo(path);
        memoryInfo.Size = fi.Length;
        IntPtr point = Marshal.AllocHGlobal((nint)fi.Length);
        memoryInfo.Point = point;

        using var fs = fi.OpenRead();
        byte[] buffer = new byte[bufferSize];
        while (true)
        {
            //if (offset + bufferSize > memoryInfo.Size)
            //{
            //  bufferSize = (int)(memoryInfo.Size - offset);
            //}
            int readCount = fs.Read(buffer, 0, buffer.Length);
            if (readCount > 0)
            {
                Marshal.Copy(buffer, 0, point.Add(offset), readCount);
            }
            offset += readCount;
            if (offset >= memoryInfo.Size)
                break;
        }

        return memoryInfo;
    }

    public static MemoryInfo ReadFromFileToPoint(string path, IntPtr pointer)
    {
        int bufferSize = 102400;
        MemoryInfo memoryInfo = new MemoryInfo();

        long offset = 0;
        FileInfo fi = new FileInfo(path);
        memoryInfo.Size = fi.Length;


        using var fs = fi.OpenRead();
        byte[] buffer = new byte[bufferSize];
        while (true)
        {
            //if (offset + bufferSize > memoryInfo.Size)
            //{
            //  bufferSize = (int)(memoryInfo.Size - offset);
            //}
            int readCount = fs.Read(buffer, 0, buffer.Length);
            if (readCount > 0)
            {
                Marshal.Copy(buffer, 0, pointer.Add(offset), readCount);
            }
            offset += readCount;
            if (offset >= memoryInfo.Size)
                break;
        }

        return memoryInfo;
    }

    public static void WriteToSteam(IntPtr point, long length, Stream stream)
    {
        int bufferSize = 102400;
        byte[] buffer = new byte[bufferSize];
        long offset = 0;

        while (true)
        {
            if (offset + bufferSize > length)
            {
                bufferSize = (int)(length - offset);
            }
            Marshal.Copy((nint)(point + offset), buffer, 0, bufferSize);
            stream.Write(buffer, 0, bufferSize);
            offset += bufferSize;
            if (offset >= length)
            {
                break;
            }
        }
    }

    public static unsafe void WriteToFile(IntPtr point, string path, long length)
    {
        int bufferSize = 102400;
        //byte[] buffer = new byte[bufferSize];
        long offset = 0;
        using FileStream fs = File.OpenWrite(path);

        while (true)
        {
            if (offset + bufferSize > length)
            {
                bufferSize = (int)(length - offset);
            }
            //Marshal.Copy((nint)(point + offset), buffer, 0, bufferSize);
            //fs.Write(buffer, 0, bufferSize);
            Span<Byte> span = new Span<Byte>(point.Add(offset).ToPointer(), bufferSize);
            fs.Write(span);
            offset += bufferSize;
            if (offset >= length)
            {
                break;
            }
        }
        fs.Flush();
        fs.Close();
    }

    public static unsafe void WriteToFile(FileStream fs, IntPtr point, int length)
    {
        Span<Byte> span = new Span<Byte>(point.ToPointer(), length);
        fs.Write(span);
    }

    public static unsafe void WriteToFile(FileStream fs, IntPtr point, long length)
    {
        int bufferSize = 102400;
        long offset = 0;
        while (true)
        {
            if (offset + bufferSize > length)
            {
                bufferSize = (int)(length - offset);
            }
            Span<Byte> span = new Span<Byte>(point.Add(offset).ToPointer(), bufferSize);
            fs.Write(span);
            offset += bufferSize;
            if (offset >= length)
            {
                break;
            }
        }

    }

    public static async Task WriteToFileAsync(IntPtr point, string path, long length)
    {
        int bufferSize = 102400;
        byte[] buffer = new byte[bufferSize];
        long offset = 0;
        using FileStream fs = File.OpenWrite(path);

        while (true)
        {
            if (offset + bufferSize > length)
            {
                bufferSize = (int)(length - offset);
            }
            Marshal.Copy((nint)(point + offset), buffer, 0, bufferSize);
            await fs.WriteAsync(buffer, 0, bufferSize);
            offset += bufferSize;
            if (offset >= length)
            {
                break;
            }
        }
        await fs.FlushAsync();
        fs.Close();
    }

    public static void WriteToFile(Stream stream, string path, long length)
    {
        int bufferSize = 102400;
        byte[] buffer = new byte[bufferSize];
        long offset = 0;
        using FileStream fs = File.OpenWrite(path);

        while (true)
        {
            if (offset + bufferSize > length)
            {
                bufferSize = (int)(length - offset);
            }

            int readCount = stream.Read(buffer, 0, bufferSize);

            fs.Write(buffer, 0, bufferSize);
            offset += readCount;
            if (offset >= length)
            {
                break;
            }
        }
        fs.Flush();
        fs.Close();
    }

    public static void WriteToAction(IntPtr point, long length, Action<byte[], int> readFromBuffer)
    {
        int bufferSize = 102400;
        byte[] buffer = new byte[bufferSize];
        long offset = 0;

        while (true)
        {
            if (offset + bufferSize > length)
            {
                bufferSize = (int)(length - offset);
            }
            Marshal.Copy((nint)(point + offset), buffer, 0, bufferSize);
            readFromBuffer(buffer, bufferSize);
            offset += bufferSize;
            if (offset >= length)
            {
                break;
            }
        }
    }

    public static async Task WriteNativeMemory(Stream stream, IBufferWriter<byte> writer)
    {
        long length = stream.Length;
        int bufferSize = 102400;
        byte[] buffer = new byte[bufferSize];
        long offset = 0;

        while (true)
        {
            if (offset + bufferSize > length)
            {
                bufferSize = (int)(length - offset);
            }
            int readLength = await stream.ReadAsync(buffer, 0, bufferSize);
            if (readLength == bufferSize)
            {
                writer.Write(buffer);
            }
            else
            {
                writer.Write(buffer.AsSpan().Slice(0, readLength));
            }

            offset += readLength;
            if (offset >= length)
            {
                break;
            }
        }
    }


    public static void Copy(IntPtr p1, IntPtr p2, long length)
    {
        int bufferSize = int.MaxValue;
        long offset = 0;

        while (true)
        {
            if (offset + bufferSize > length)
            {
                bufferSize = (int)(length - offset);
            }
            //Copy
            offset += bufferSize;
            if (offset >= length)
            {
                break;
            }
        }
    }
}

public class MemoryInfo
{
    public IntPtr Point;
    public long Size;
}
