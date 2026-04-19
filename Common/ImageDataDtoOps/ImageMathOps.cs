using System;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Runtime.Intrinsics.Arm;

namespace Ruifei.ImageDtoOps
{
    /// <summary>
    /// 图像逐元素数学运算算子。
    /// 
    /// 当前提供：
    /// - Add
    /// - Subtract
    /// - AbsDiff
    /// - Min
    /// - Max
    /// 
    /// 说明：
    /// - 运算均按“元素”进行，不区分灰度/彩色
    /// - 多通道图像会按通道逐元素处理
    /// - Add/Subtract 默认采用饱和裁剪模式
    /// - 默认返回新的托管 DTO
    /// - Inplace 版本会直接覆盖源图
    /// </summary>
    public static class ImageMathOps
    {
        #region Public API

        public static ImageDataDto Add(
            ImageDataDto src1,
            ImageDataDto src2,
            ArithmeticOverflowMode overflowMode = ArithmeticOverflowMode.Saturate)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);

            var dst = ImageDataDtoHelper.CreateManagedOutputLike(src1, copyAlpha: true);
            AddCore(src1, src2, dst, overflowMode);
            return dst;
        }

        public static void AddInplace(
            ImageDataDto srcDst,
            ImageDataDto src2,
            ArithmeticOverflowMode overflowMode = ArithmeticOverflowMode.Saturate)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(srcDst, src2);
            AddCore(srcDst, src2, srcDst, overflowMode);
        }

        public static ImageDataDto Subtract(
            ImageDataDto src1,
            ImageDataDto src2,
            ArithmeticOverflowMode overflowMode = ArithmeticOverflowMode.Saturate)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);

            var dst = ImageDataDtoHelper.CreateManagedOutputLike(src1, copyAlpha: true);
            SubtractCore(src1, src2, dst, overflowMode);
            return dst;
        }

        public static void SubtractInplace(
            ImageDataDto srcDst,
            ImageDataDto src2,
            ArithmeticOverflowMode overflowMode = ArithmeticOverflowMode.Saturate)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(srcDst, src2);
            SubtractCore(srcDst, src2, srcDst, overflowMode);
        }

        public static ImageDataDto AbsDiff(ImageDataDto src1, ImageDataDto src2)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);

            var dst = ImageDataDtoHelper.CreateManagedOutputLike(src1, copyAlpha: true);
            AbsDiffCore(src1, src2, dst);
            return dst;
        }

        public static void AbsDiffInplace(ImageDataDto srcDst, ImageDataDto src2)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(srcDst, src2);
            AbsDiffCore(srcDst, src2, srcDst);
        }

        public static ImageDataDto Min(ImageDataDto src1, ImageDataDto src2)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);

            var dst = ImageDataDtoHelper.CreateManagedOutputLike(src1, copyAlpha: true);
            MinCore(src1, src2, dst);
            return dst;
        }

        public static void MinInplace(ImageDataDto srcDst, ImageDataDto src2)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(srcDst, src2);
            MinCore(srcDst, src2, srcDst);
        }

        public static ImageDataDto Max(ImageDataDto src1, ImageDataDto src2)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);

            var dst = ImageDataDtoHelper.CreateManagedOutputLike(src1, copyAlpha: true);
            MaxCore(src1, src2, dst);
            return dst;
        }

        public static void MaxInplace(ImageDataDto srcDst, ImageDataDto src2)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(srcDst, src2);
            MaxCore(srcDst, src2, srcDst);
        }

        #endregion

        #region Core dispatch

        private static unsafe void AddCore(
            ImageDataDto src1,
            ImageDataDto src2,
            ImageDataDto dst,
            ArithmeticOverflowMode overflowMode)
        {
            if (overflowMode != ArithmeticOverflowMode.Saturate)
                throw new NotSupportedException("Only Saturate mode is currently supported.");

            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);
            ImageDataDtoOpsHelper.ValidateSameShape(src1, dst);

            if (src1.ImageDepth == 8)
            {
                DispatchBinary8(src1, src2, dst, Add8);
            }
            else if (src1.ImageDepth == 16)
            {
                DispatchBinary16(src1, src2, dst, Add16);
            }
            else
            {
                throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
            }
        }

        private static unsafe void SubtractCore(
            ImageDataDto src1,
            ImageDataDto src2,
            ImageDataDto dst,
            ArithmeticOverflowMode overflowMode)
        {
            if (overflowMode != ArithmeticOverflowMode.Saturate)
                throw new NotSupportedException("Only Saturate mode is currently supported.");

            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);
            ImageDataDtoOpsHelper.ValidateSameShape(src1, dst);

            if (src1.ImageDepth == 8)
            {
                DispatchBinary8(src1, src2, dst, Subtract8);
            }
            else if (src1.ImageDepth == 16)
            {
                DispatchBinary16(src1, src2, dst, Subtract16);
            }
            else
            {
                throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
            }
        }

        private static unsafe void AbsDiffCore(
            ImageDataDto src1,
            ImageDataDto src2,
            ImageDataDto dst)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);
            ImageDataDtoOpsHelper.ValidateSameShape(src1, dst);

            if (src1.ImageDepth == 8)
            {
                DispatchBinary8(src1, src2, dst, AbsDiff8);
            }
            else if (src1.ImageDepth == 16)
            {
                DispatchBinary16(src1, src2, dst, AbsDiff16);
            }
            else
            {
                throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
            }
        }

        private static unsafe void MinCore(
            ImageDataDto src1,
            ImageDataDto src2,
            ImageDataDto dst)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);
            ImageDataDtoOpsHelper.ValidateSameShape(src1, dst);

            if (src1.ImageDepth == 8)
            {
                DispatchBinary8(src1, src2, dst, Min8);
            }
            else if (src1.ImageDepth == 16)
            {
                DispatchBinary16(src1, src2, dst, Min16);
            }
            else
            {
                throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
            }
        }

        private static unsafe void MaxCore(
            ImageDataDto src1,
            ImageDataDto src2,
            ImageDataDto dst)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);
            ImageDataDtoOpsHelper.ValidateSameShape(src1, dst);

            if (src1.ImageDepth == 8)
            {
                DispatchBinary8(src1, src2, dst, Max8);
            }
            else if (src1.ImageDepth == 16)
            {
                DispatchBinary16(src1, src2, dst, Max16);
            }
            else
            {
                throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
            }
        }

        /// <summary>
        /// 8bit 二元算子分发。
        /// 这里使用自定义 unsafe delegate，而不是 Action&lt;T...&gt;，
        /// 因为指针类型不能作为泛型类型参数。
        /// </summary>
        private static unsafe void DispatchBinary8(
            ImageDataDto src1,
            ImageDataDto src2,
            ImageDataDto dst,
            BinaryOp8 op)
        {
            int scalarCountPerRow = ImageDataDtoOpsHelper.GetScalarCountPerRow(src1);
            int rowValidBytes = ImageDataDtoOpsHelper.GetRowValidBytes(src1);
            int height = src1.ImageHeight;
            int src1Stride = ImageDataDtoHelper.GetStrideBytesPerRow(src1);
            int src2Stride = ImageDataDtoHelper.GetStrideBytesPerRow(src2);
            int dstStride = ImageDataDtoHelper.GetStrideBytesPerRow(dst);

            if (src1.ImageMemoryMode == ImageMemoryMode.Managed &&
                src2.ImageMemoryMode == ImageMemoryMode.Managed &&
                dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc1 = src1.ImageBytes!)
                fixed (byte* pSrc2 = src2.ImageBytes!)
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    op(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height);
                }
            }
            else
            {
                byte* pSrc1;
                byte* pSrc2;
                byte* pDst;

                fixed (byte* pSrc1Managed = src1.ImageBytes ?? Array.Empty<byte>())
                fixed (byte* pSrc2Managed = src2.ImageBytes ?? Array.Empty<byte>())
                fixed (byte* pDstManaged = dst.ImageBytes ?? Array.Empty<byte>())
                {
                    pSrc1 = src1.ImageMemoryMode == ImageMemoryMode.Managed ? pSrc1Managed : (byte*)src1.Image.ToPointer();
                    pSrc2 = src2.ImageMemoryMode == ImageMemoryMode.Managed ? pSrc2Managed : (byte*)src2.Image.ToPointer();
                    pDst = dst.ImageMemoryMode == ImageMemoryMode.Managed ? pDstManaged : (byte*)dst.Image.ToPointer();

                    op(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height);
                }
            }
        }

        /// <summary>
        /// 16bit 二元算子分发。
        /// </summary>
        private static unsafe void DispatchBinary16(
            ImageDataDto src1,
            ImageDataDto src2,
            ImageDataDto dst,
            BinaryOp16 op)
        {
            int scalarCountPerRow = ImageDataDtoOpsHelper.GetScalarCountPerRow(src1);
            int rowValidBytes = ImageDataDtoOpsHelper.GetRowValidBytes(src1);
            int height = src1.ImageHeight;
            int src1StrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(src1);
            int src2StrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(src2);
            int dstStrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(dst);

            if (src1.ImageMemoryMode == ImageMemoryMode.Managed &&
                src2.ImageMemoryMode == ImageMemoryMode.Managed &&
                dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc1Bytes = src1.ImageBytes!)
                fixed (byte* pSrc2Bytes = src2.ImageBytes!)
                fixed (byte* pDstBytes = dst.ImageBytes!)
                {
                    op((ushort*)pSrc1Bytes, src1StrideBytes,
                       (ushort*)pSrc2Bytes, src2StrideBytes,
                       (ushort*)pDstBytes, dstStrideBytes,
                       scalarCountPerRow, rowValidBytes, height);
                }
            }
            else
            {
                ushort* pSrc1;
                ushort* pSrc2;
                ushort* pDst;

                fixed (byte* pSrc1Managed = src1.ImageBytes ?? Array.Empty<byte>())
                fixed (byte* pSrc2Managed = src2.ImageBytes ?? Array.Empty<byte>())
                fixed (byte* pDstManaged = dst.ImageBytes ?? Array.Empty<byte>())
                {
                    pSrc1 = src1.ImageMemoryMode == ImageMemoryMode.Managed ? (ushort*)pSrc1Managed : (ushort*)src1.Image.ToPointer();
                    pSrc2 = src2.ImageMemoryMode == ImageMemoryMode.Managed ? (ushort*)pSrc2Managed : (ushort*)src2.Image.ToPointer();
                    pDst = dst.ImageMemoryMode == ImageMemoryMode.Managed ? (ushort*)pDstManaged : (ushort*)dst.Image.ToPointer();

                    op(pSrc1, src1StrideBytes, pSrc2, src2StrideBytes, pDst, dstStrideBytes, scalarCountPerRow, rowValidBytes, height);
                }
            }
        }

        #endregion

        #region Unsafe delegates

        private unsafe delegate void BinaryOp8(
            byte* src1, int src1Stride,
            byte* src2, int src2Stride,
            byte* dst, int dstStride,
            int scalarCountPerRow,
            int rowValidBytes,
            int height);

        private unsafe delegate void BinaryOp16(
            ushort* src1, int src1StrideBytes,
            ushort* src2, int src2StrideBytes,
            ushort* dst, int dstStrideBytes,
            int scalarCountPerRow,
            int rowValidBytes,
            int height);

        #endregion

        #region 8bit ops

        private static unsafe void Add8(
            byte* src1, int src1Stride,
            byte* src2, int src2Stride,
            byte* dst, int dstStride,
            int scalarCountPerRow,
            int rowValidBytes,
            int height)
        {
            for (int y = 0; y < height; y++)
            {
                byte* s1 = src1 + y * src1Stride;
                byte* s2 = src2 + y * src2Stride;
                byte* d = dst + y * dstStride;

                Add8Row(s1, s2, d, scalarCountPerRow);
                ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
            }
        }

        private static unsafe void Subtract8(
            byte* src1, int src1Stride,
            byte* src2, int src2Stride,
            byte* dst, int dstStride,
            int scalarCountPerRow,
            int rowValidBytes,
            int height)
        {
            for (int y = 0; y < height; y++)
            {
                byte* s1 = src1 + y * src1Stride;
                byte* s2 = src2 + y * src2Stride;
                byte* d = dst + y * dstStride;

                Subtract8Row(s1, s2, d, scalarCountPerRow);
                ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
            }
        }

        private static unsafe void AbsDiff8(
            byte* src1, int src1Stride,
            byte* src2, int src2Stride,
            byte* dst, int dstStride,
            int scalarCountPerRow,
            int rowValidBytes,
            int height)
        {
            for (int y = 0; y < height; y++)
            {
                byte* s1 = src1 + y * src1Stride;
                byte* s2 = src2 + y * src2Stride;
                byte* d = dst + y * dstStride;

                AbsDiff8Row(s1, s2, d, scalarCountPerRow);
                ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
            }
        }

        private static unsafe void Min8(
            byte* src1, int src1Stride,
            byte* src2, int src2Stride,
            byte* dst, int dstStride,
            int scalarCountPerRow,
            int rowValidBytes,
            int height)
        {
            for (int y = 0; y < height; y++)
            {
                byte* s1 = src1 + y * src1Stride;
                byte* s2 = src2 + y * src2Stride;
                byte* d = dst + y * dstStride;

                Min8Row(s1, s2, d, scalarCountPerRow);
                ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
            }
        }

        private static unsafe void Max8(
            byte* src1, int src1Stride,
            byte* src2, int src2Stride,
            byte* dst, int dstStride,
            int scalarCountPerRow,
            int rowValidBytes,
            int height)
        {
            for (int y = 0; y < height; y++)
            {
                byte* s1 = src1 + y * src1Stride;
                byte* s2 = src2 + y * src2Stride;
                byte* d = dst + y * dstStride;

                Max8Row(s1, s2, d, scalarCountPerRow);
                ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
            }
        }

        private static unsafe void Add8Row(byte* src1, byte* src2, byte* dst, int count)
        {
            int i = 0;

            if (Avx2.IsSupported)
            {
                for (; i <= count - 32; i += 32)
                {
                    var a = Avx.LoadVector256(src1 + i);
                    var b = Avx.LoadVector256(src2 + i);
                    var r = Avx2.AddSaturate(a, b);
                    Avx.Store(dst + i, r);
                }
            }
            else if (Sse2.IsSupported)
            {
                for (; i <= count - 16; i += 16)
                {
                    var a = Sse2.LoadVector128(src1 + i);
                    var b = Sse2.LoadVector128(src2 + i);
                    var r = Sse2.AddSaturate(a, b);
                    Sse2.Store(dst + i, r);
                }
            }
            else if (AdvSimd.IsSupported)
            {
                for (; i <= count - 16; i += 16)
                {
                    var a = AdvSimd.LoadVector128(src1 + i);
                    var b = AdvSimd.LoadVector128(src2 + i);
                    var r = AdvSimd.AddSaturate(a, b);
                    AdvSimd.Store(dst + i, r);
                }
            }

            for (; i < count; i++)
            {
                int sum = src1[i] + src2[i];
                dst[i] = sum > 255 ? (byte)255 : (byte)sum;
            }
        }

        private static unsafe void Subtract8Row(byte* src1, byte* src2, byte* dst, int count)
        {
            int i = 0;

            if (Avx2.IsSupported)
            {
                for (; i <= count - 32; i += 32)
                {
                    var a = Avx.LoadVector256(src1 + i);
                    var b = Avx.LoadVector256(src2 + i);
                    var r = Avx2.SubtractSaturate(a, b);
                    Avx.Store(dst + i, r);
                }
            }
            else if (Sse2.IsSupported)
            {
                for (; i <= count - 16; i += 16)
                {
                    var a = Sse2.LoadVector128(src1 + i);
                    var b = Sse2.LoadVector128(src2 + i);
                    var r = Sse2.SubtractSaturate(a, b);
                    Sse2.Store(dst + i, r);
                }
            }
            else if (AdvSimd.IsSupported)
            {
                for (; i <= count - 16; i += 16)
                {
                    var a = AdvSimd.LoadVector128(src1 + i);
                    var b = AdvSimd.LoadVector128(src2 + i);
                    var r = AdvSimd.SubtractSaturate(a, b);
                    AdvSimd.Store(dst + i, r);
                }
            }

            for (; i < count; i++)
            {
                int diff = src1[i] - src2[i];
                dst[i] = diff < 0 ? (byte)0 : (byte)diff;
            }
        }

        private static unsafe void AbsDiff8Row(byte* src1, byte* src2, byte* dst, int count)
        {
            int i = 0;

            if (Avx2.IsSupported)
            {
                for (; i <= count - 32; i += 32)
                {
                    var a = Avx.LoadVector256(src1 + i);
                    var b = Avx.LoadVector256(src2 + i);
                    var max = Avx2.Max(a, b);
                    var min = Avx2.Min(a, b);
                    var r = Avx2.Subtract(max, min);
                    Avx.Store(dst + i, r);
                }
            }
            else if (Sse2.IsSupported)
            {
                for (; i <= count - 16; i += 16)
                {
                    var a = Sse2.LoadVector128(src1 + i);
                    var b = Sse2.LoadVector128(src2 + i);
                    var max = Sse2.Max(a, b);
                    var min = Sse2.Min(a, b);
                    var r = Sse2.Subtract(max, min);
                    Sse2.Store(dst + i, r);
                }
            }
            else if (AdvSimd.IsSupported)
            {
                for (; i <= count - 16; i += 16)
                {
                    var a = AdvSimd.LoadVector128(src1 + i);
                    var b = AdvSimd.LoadVector128(src2 + i);
                    var max = AdvSimd.Max(a, b);
                    var min = AdvSimd.Min(a, b);
                    var r = AdvSimd.Subtract(max, min);
                    AdvSimd.Store(dst + i, r);
                }
            }

            for (; i < count; i++)
            {
                int a = src1[i];
                int b = src2[i];
                dst[i] = (byte)(a >= b ? a - b : b - a);
            }
        }

        private static unsafe void Min8Row(byte* src1, byte* src2, byte* dst, int count)
        {
            int i = 0;

            if (Avx2.IsSupported)
            {
                for (; i <= count - 32; i += 32)
                {
                    var a = Avx.LoadVector256(src1 + i);
                    var b = Avx.LoadVector256(src2 + i);
                    var r = Avx2.Min(a, b);
                    Avx.Store(dst + i, r);
                }
            }
            else if (Sse2.IsSupported)
            {
                for (; i <= count - 16; i += 16)
                {
                    var a = Sse2.LoadVector128(src1 + i);
                    var b = Sse2.LoadVector128(src2 + i);
                    var r = Sse2.Min(a, b);
                    Sse2.Store(dst + i, r);
                }
            }
            else if (AdvSimd.IsSupported)
            {
                for (; i <= count - 16; i += 16)
                {
                    var a = AdvSimd.LoadVector128(src1 + i);
                    var b = AdvSimd.LoadVector128(src2 + i);
                    var r = AdvSimd.Min(a, b);
                    AdvSimd.Store(dst + i, r);
                }
            }

            for (; i < count; i++)
            {
                dst[i] = src1[i] < src2[i] ? src1[i] : src2[i];
            }
        }

        private static unsafe void Max8Row(byte* src1, byte* src2, byte* dst, int count)
        {
            int i = 0;

            if (Avx2.IsSupported)
            {
                for (; i <= count - 32; i += 32)
                {
                    var a = Avx.LoadVector256(src1 + i);
                    var b = Avx.LoadVector256(src2 + i);
                    var r = Avx2.Max(a, b);
                    Avx.Store(dst + i, r);
                }
            }
            else if (Sse2.IsSupported)
            {
                for (; i <= count - 16; i += 16)
                {
                    var a = Sse2.LoadVector128(src1 + i);
                    var b = Sse2.LoadVector128(src2 + i);
                    var r = Sse2.Max(a, b);
                    Sse2.Store(dst + i, r);
                }
            }
            else if (AdvSimd.IsSupported)
            {
                for (; i <= count - 16; i += 16)
                {
                    var a = AdvSimd.LoadVector128(src1 + i);
                    var b = AdvSimd.LoadVector128(src2 + i);
                    var r = AdvSimd.Max(a, b);
                    AdvSimd.Store(dst + i, r);
                }
            }

            for (; i < count; i++)
            {
                dst[i] = src1[i] > src2[i] ? src1[i] : src2[i];
            }
        }

        #endregion

        #region 16bit ops

        private static unsafe void Add16(
            ushort* src1, int src1StrideBytes,
            ushort* src2, int src2StrideBytes,
            ushort* dst, int dstStrideBytes,
            int scalarCountPerRow,
            int rowValidBytes,
            int height)
        {
            int src1Stride = src1StrideBytes / sizeof(ushort);
            int src2Stride = src2StrideBytes / sizeof(ushort);
            int dstStride = dstStrideBytes / sizeof(ushort);

            for (int y = 0; y < height; y++)
            {
                ushort* s1 = src1 + y * src1Stride;
                ushort* s2 = src2 + y * src2Stride;
                ushort* d = dst + y * dstStride;

                for (int i = 0; i < scalarCountPerRow; i++)
                {
                    uint sum = (uint)s1[i] + s2[i];
                    d[i] = sum > ushort.MaxValue ? ushort.MaxValue : (ushort)sum;
                }

                ImageDataDtoOpsHelper.ZeroPadding((byte*)d, rowValidBytes, dstStrideBytes);
            }
        }

        private static unsafe void Subtract16(
            ushort* src1, int src1StrideBytes,
            ushort* src2, int src2StrideBytes,
            ushort* dst, int dstStrideBytes,
            int scalarCountPerRow,
            int rowValidBytes,
            int height)
        {
            int src1Stride = src1StrideBytes / sizeof(ushort);
            int src2Stride = src2StrideBytes / sizeof(ushort);
            int dstStride = dstStrideBytes / sizeof(ushort);

            for (int y = 0; y < height; y++)
            {
                ushort* s1 = src1 + y * src1Stride;
                ushort* s2 = src2 + y * src2Stride;
                ushort* d = dst + y * dstStride;

                for (int i = 0; i < scalarCountPerRow; i++)
                {
                    d[i] = s1[i] >= s2[i] ? (ushort)(s1[i] - s2[i]) : (ushort)0;
                }

                ImageDataDtoOpsHelper.ZeroPadding((byte*)d, rowValidBytes, dstStrideBytes);
            }
        }

        private static unsafe void AbsDiff16(
            ushort* src1, int src1StrideBytes,
            ushort* src2, int src2StrideBytes,
            ushort* dst, int dstStrideBytes,
            int scalarCountPerRow,
            int rowValidBytes,
            int height)
        {
            int src1Stride = src1StrideBytes / sizeof(ushort);
            int src2Stride = src2StrideBytes / sizeof(ushort);
            int dstStride = dstStrideBytes / sizeof(ushort);

            for (int y = 0; y < height; y++)
            {
                ushort* s1 = src1 + y * src1Stride;
                ushort* s2 = src2 + y * src2Stride;
                ushort* d = dst + y * dstStride;

                for (int i = 0; i < scalarCountPerRow; i++)
                {
                    d[i] = s1[i] >= s2[i]
                        ? (ushort)(s1[i] - s2[i])
                        : (ushort)(s2[i] - s1[i]);
                }

                ImageDataDtoOpsHelper.ZeroPadding((byte*)d, rowValidBytes, dstStrideBytes);
            }
        }

        private static unsafe void Min16(
            ushort* src1, int src1StrideBytes,
            ushort* src2, int src2StrideBytes,
            ushort* dst, int dstStrideBytes,
            int scalarCountPerRow,
            int rowValidBytes,
            int height)
        {
            int src1Stride = src1StrideBytes / sizeof(ushort);
            int src2Stride = src2StrideBytes / sizeof(ushort);
            int dstStride = dstStrideBytes / sizeof(ushort);

            for (int y = 0; y < height; y++)
            {
                ushort* s1 = src1 + y * src1Stride;
                ushort* s2 = src2 + y * src2Stride;
                ushort* d = dst + y * dstStride;

                for (int i = 0; i < scalarCountPerRow; i++)
                {
                    d[i] = s1[i] < s2[i] ? s1[i] : s2[i];
                }

                ImageDataDtoOpsHelper.ZeroPadding((byte*)d, rowValidBytes, dstStrideBytes);
            }
        }

        private static unsafe void Max16(
            ushort* src1, int src1StrideBytes,
            ushort* src2, int src2StrideBytes,
            ushort* dst, int dstStrideBytes,
            int scalarCountPerRow,
            int rowValidBytes,
            int height)
        {
            int src1Stride = src1StrideBytes / sizeof(ushort);
            int src2Stride = src2StrideBytes / sizeof(ushort);
            int dstStride = dstStrideBytes / sizeof(ushort);

            for (int y = 0; y < height; y++)
            {
                ushort* s1 = src1 + y * src1Stride;
                ushort* s2 = src2 + y * src2Stride;
                ushort* d = dst + y * dstStride;

                for (int i = 0; i < scalarCountPerRow; i++)
                {
                    d[i] = s1[i] > s2[i] ? s1[i] : s2[i];
                }

                ImageDataDtoOpsHelper.ZeroPadding((byte*)d, rowValidBytes, dstStrideBytes);
            }
        }

        #endregion
    }
}