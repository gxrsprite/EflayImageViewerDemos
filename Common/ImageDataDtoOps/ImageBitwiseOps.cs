using System;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Runtime.Intrinsics.Arm;

namespace Ruifei.ImageDtoOps
{
    /// <summary>
    /// 图像位运算算子。
    /// 
    /// 支持：
    /// - And
    /// - Or
    /// - Xor
    /// - Not
    /// 
    /// 说明：
    /// - 按“原始字节”进行位运算，因此同时适用于 8bit / 16bit / 多通道
    /// - 对 16bit 图像来说，本质上是对 ushort 的两个字节分别做位运算
    ///   这与 OpenCV 的行为一致
    /// - 默认返回新的托管 DTO
    /// - Inplace 方法直接修改源图
    /// </summary>
    public static class ImageBitwiseOps
    {
        public static ImageDataDto And(ImageDataDto src1, ImageDataDto src2)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);
            var dst = ImageDataDtoHelper.CreateManagedOutputLike(src1, copyAlpha: true);
            AndCore(src1, src2, dst);
            return dst;
        }

        public static void AndInplace(ImageDataDto srcDst, ImageDataDto src2)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(srcDst, src2);
            AndCore(srcDst, src2, srcDst);
        }

        public static ImageDataDto Or(ImageDataDto src1, ImageDataDto src2)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);
            var dst = ImageDataDtoHelper.CreateManagedOutputLike(src1, copyAlpha: true);
            OrCore(src1, src2, dst);
            return dst;
        }

        public static void OrInplace(ImageDataDto srcDst, ImageDataDto src2)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(srcDst, src2);
            OrCore(srcDst, src2, srcDst);
        }

        public static ImageDataDto Xor(ImageDataDto src1, ImageDataDto src2)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);
            var dst = ImageDataDtoHelper.CreateManagedOutputLike(src1, copyAlpha: true);
            XorCore(src1, src2, dst);
            return dst;
        }

        public static void XorInplace(ImageDataDto srcDst, ImageDataDto src2)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(srcDst, src2);
            XorCore(srcDst, src2, srcDst);
        }

        public static ImageDataDto Not(ImageDataDto src)
        {
            ImageDataDtoHelper.Validate(src);
            var dst = ImageDataDtoHelper.CreateManagedOutputLike(src, copyAlpha: true);
            NotCore(src, dst);
            return dst;
        }

        public static void NotInplace(ImageDataDto src)
        {
            ImageDataDtoHelper.Validate(src);
            NotCore(src, src);
        }

        private static unsafe void AndCore(ImageDataDto src1, ImageDataDto src2, ImageDataDto dst)
        {
            BinaryBitwiseCore(src1, src2, dst, BitwiseBinaryOp.And);
        }

        private static unsafe void OrCore(ImageDataDto src1, ImageDataDto src2, ImageDataDto dst)
        {
            BinaryBitwiseCore(src1, src2, dst, BitwiseBinaryOp.Or);
        }

        private static unsafe void XorCore(ImageDataDto src1, ImageDataDto src2, ImageDataDto dst)
        {
            BinaryBitwiseCore(src1, src2, dst, BitwiseBinaryOp.Xor);
        }

        private static unsafe void NotCore(ImageDataDto src, ImageDataDto dst)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src, dst);

            int rowValidBytes = ImageDataDtoOpsHelper.GetRowValidBytes(src);
            int height = src.ImageHeight;
            int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
            int dstStride = ImageDataDtoHelper.GetStrideBytesPerRow(dst);

            if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
                dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc = src.ImageBytes!)
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    UnaryBitwiseCore(pSrc, srcStride, pDst, dstStride, rowValidBytes, height, BitwiseUnaryOp.Not);
                }
            }
            else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc = src.ImageBytes!)
                {
                    byte* pDst = (byte*)dst.Image.ToPointer();
                    UnaryBitwiseCore(pSrc, srcStride, pDst, dstStride, rowValidBytes, height, BitwiseUnaryOp.Not);
                }
            }
            else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                byte* pSrc = (byte*)src.Image.ToPointer();
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    UnaryBitwiseCore(pSrc, srcStride, pDst, dstStride, rowValidBytes, height, BitwiseUnaryOp.Not);
                }
            }
            else
            {
                byte* pSrc = (byte*)src.Image.ToPointer();
                byte* pDst = (byte*)dst.Image.ToPointer();
                UnaryBitwiseCore(pSrc, srcStride, pDst, dstStride, rowValidBytes, height, BitwiseUnaryOp.Not);
            }
        }

        /// <summary>
        /// 双输入位运算核心。
        /// 逐行处理，只处理有效图像数据字节，不对 padding 参与位运算。
        /// 输出 padding 区域统一清零。
        /// </summary>
        private static unsafe void BinaryBitwiseCore(ImageDataDto src1, ImageDataDto src2, ImageDataDto dst, BitwiseBinaryOp op)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);
            ImageDataDtoOpsHelper.ValidateSameShape(src1, dst);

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
                    BinaryBitwiseCore(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, rowValidBytes, height, op);
                }
            }
            else if (src1.ImageMemoryMode == ImageMemoryMode.Managed &&
                     src2.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc1 = src1.ImageBytes!)
                fixed (byte* pSrc2 = src2.ImageBytes!)
                {
                    byte* pDst = (byte*)dst.Image.ToPointer();
                    BinaryBitwiseCore(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, rowValidBytes, height, op);
                }
            }
            else if (src1.ImageMemoryMode == ImageMemoryMode.Managed &&
                     dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc1 = src1.ImageBytes!)
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    byte* pSrc2 = (byte*)src2.Image.ToPointer();
                    BinaryBitwiseCore(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, rowValidBytes, height, op);
                }
            }
            else if (src2.ImageMemoryMode == ImageMemoryMode.Managed &&
                     dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc2 = src2.ImageBytes!)
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    byte* pSrc1 = (byte*)src1.Image.ToPointer();
                    BinaryBitwiseCore(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, rowValidBytes, height, op);
                }
            }
            else if (src1.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc1 = src1.ImageBytes!)
                {
                    byte* pSrc2 = (byte*)src2.Image.ToPointer();
                    byte* pDst = (byte*)dst.Image.ToPointer();
                    BinaryBitwiseCore(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, rowValidBytes, height, op);
                }
            }
            else if (src2.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc2 = src2.ImageBytes!)
                {
                    byte* pSrc1 = (byte*)src1.Image.ToPointer();
                    byte* pDst = (byte*)dst.Image.ToPointer();
                    BinaryBitwiseCore(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, rowValidBytes, height, op);
                }
            }
            else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    byte* pSrc1 = (byte*)src1.Image.ToPointer();
                    byte* pSrc2 = (byte*)src2.Image.ToPointer();
                    BinaryBitwiseCore(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, rowValidBytes, height, op);
                }
            }
            else
            {
                byte* pSrc1 = (byte*)src1.Image.ToPointer();
                byte* pSrc2 = (byte*)src2.Image.ToPointer();
                byte* pDst = (byte*)dst.Image.ToPointer();
                BinaryBitwiseCore(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, rowValidBytes, height, op);
            }
        }

        private static unsafe void BinaryBitwiseCore(
            byte* src1, int src1Stride,
            byte* src2, int src2Stride,
            byte* dst, int dstStride,
            int rowValidBytes,
            int height,
            BitwiseBinaryOp op)
        {
            for (int y = 0; y < height; y++)
            {
                byte* s1 = src1 + y * src1Stride;
                byte* s2 = src2 + y * src2Stride;
                byte* d = dst + y * dstStride;

                BinaryBitwiseRow(s1, s2, d, rowValidBytes, op);
                ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
            }
        }

        private static unsafe void UnaryBitwiseCore(
            byte* src, int srcStride,
            byte* dst, int dstStride,
            int rowValidBytes,
            int height,
            BitwiseUnaryOp op)
        {
            for (int y = 0; y < height; y++)
            {
                byte* s = src + y * srcStride;
                byte* d = dst + y * dstStride;

                UnaryBitwiseRow(s, d, rowValidBytes, op);
                ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
            }
        }

        /// <summary>
        /// 单行双输入位运算，优先走 SIMD，失败或不支持时走标量回落。
        /// </summary>
        private static unsafe void BinaryBitwiseRow(byte* src1, byte* src2, byte* dst, int count, BitwiseBinaryOp op)
        {
            int i = 0;

            if (Avx2.IsSupported)
            {
                for (; i <= count - 32; i += 32)
                {
                    Vector256<byte> a = Avx.LoadVector256(src1 + i);
                    Vector256<byte> b = Avx.LoadVector256(src2 + i);
                    Vector256<byte> r = op switch
                    {
                        BitwiseBinaryOp.And => Avx2.And(a, b),
                        BitwiseBinaryOp.Or => Avx2.Or(a, b),
                        BitwiseBinaryOp.Xor => Avx2.Xor(a, b),
                        _ => throw new NotSupportedException()
                    };
                    Avx.Store(dst + i, r);
                }
            }
            else if (Sse2.IsSupported)
            {
                for (; i <= count - 16; i += 16)
                {
                    Vector128<byte> a = Sse2.LoadVector128(src1 + i);
                    Vector128<byte> b = Sse2.LoadVector128(src2 + i);
                    Vector128<byte> r = op switch
                    {
                        BitwiseBinaryOp.And => Sse2.And(a, b),
                        BitwiseBinaryOp.Or => Sse2.Or(a, b),
                        BitwiseBinaryOp.Xor => Sse2.Xor(a, b),
                        _ => throw new NotSupportedException()
                    };
                    Sse2.Store(dst + i, r);
                }
            }
            else if (AdvSimd.IsSupported)
            {
                for (; i <= count - 16; i += 16)
                {
                    Vector128<byte> a = AdvSimd.LoadVector128(src1 + i);
                    Vector128<byte> b = AdvSimd.LoadVector128(src2 + i);
                    Vector128<byte> r = op switch
                    {
                        BitwiseBinaryOp.And => AdvSimd.And(a, b),
                        BitwiseBinaryOp.Or => AdvSimd.Or(a, b),
                        BitwiseBinaryOp.Xor => AdvSimd.Xor(a, b),
                        _ => throw new NotSupportedException()
                    };
                    AdvSimd.Store(dst + i, r);
                }
            }

            for (; i < count; i++)
            {
                dst[i] = op switch
                {
                    BitwiseBinaryOp.And => (byte)(src1[i] & src2[i]),
                    BitwiseBinaryOp.Or => (byte)(src1[i] | src2[i]),
                    BitwiseBinaryOp.Xor => (byte)(src1[i] ^ src2[i]),
                    _ => throw new NotSupportedException()
                };
            }
        }

        /// <summary>
        /// 单行单输入位运算，优先走 SIMD，失败或不支持时走标量回落。
        /// </summary>
        private static unsafe void UnaryBitwiseRow(byte* src, byte* dst, int count, BitwiseUnaryOp op)
        {
            int i = 0;

            if (Avx2.IsSupported)
            {
                Vector256<byte> allOnes = Vector256.Create((byte)0xFF);

                for (; i <= count - 32; i += 32)
                {
                    Vector256<byte> a = Avx.LoadVector256(src + i);
                    Vector256<byte> r = op switch
                    {
                        BitwiseUnaryOp.Not => Avx2.Xor(a, allOnes),
                        _ => throw new NotSupportedException()
                    };
                    Avx.Store(dst + i, r);
                }
            }
            else if (Sse2.IsSupported)
            {
                Vector128<byte> allOnes = Vector128.Create((byte)0xFF);

                for (; i <= count - 16; i += 16)
                {
                    Vector128<byte> a = Sse2.LoadVector128(src + i);
                    Vector128<byte> r = op switch
                    {
                        BitwiseUnaryOp.Not => Sse2.Xor(a, allOnes),
                        _ => throw new NotSupportedException()
                    };
                    Sse2.Store(dst + i, r);
                }
            }
            else if (AdvSimd.IsSupported)
            {
                Vector128<byte> allOnes = Vector128.Create((byte)0xFF);

                for (; i <= count - 16; i += 16)
                {
                    Vector128<byte> a = AdvSimd.LoadVector128(src + i);
                    Vector128<byte> r = op switch
                    {
                        BitwiseUnaryOp.Not => AdvSimd.Xor(a, allOnes),
                        _ => throw new NotSupportedException()
                    };
                    AdvSimd.Store(dst + i, r);
                }
            }

            for (; i < count; i++)
            {
                dst[i] = op switch
                {
                    BitwiseUnaryOp.Not => (byte)~src[i],
                    _ => throw new NotSupportedException()
                };
            }
        }

        private enum BitwiseBinaryOp
        {
            And,
            Or,
            Xor
        }

        private enum BitwiseUnaryOp
        {
            Not
        }
    }
}