using Common.Analysis;
using Microsoft.AspNetCore.Mvc;
using Ruifei.ImageDtoOps;
using System.Buffers.Binary;
using System.IO;

[ApiController]
[Route("api/imageView")]
public unsafe class ImageViewController : ControllerBase
{
    public ImageViewController()
    {
    }

    [HttpPost("OpenImage")]
    public ActionResult<MessageResponse<Common.OpenImageResponse>> OpenImage([FromBody] OpenImageRequest request)
    {
        if (request == null)
            return BadRequest("请求不能为空");

        var response = new MessageResponse<Common.OpenImageResponse>
        {
            Data = new Common.OpenImageResponse
            {
                ImageID = Guid.Empty,
                XLength = Global.Image?.ImageWidth ?? 0,
                YLength = Global.Image?.ImageHeight ?? 0
            },
            ErrorCode = 0,
            ErrorMessage = string.Empty
        };

        return Ok(response);
    }

    [HttpPost("GetImageRegion")]
    public MessageResponse<byte[]> GetImageRegion([FromBody] GetRegionRequest request, CancellationToken cancellationToken)
    {
        if (!TryValidateRegionRequest(request, out string? error))
            return Fail<byte[]>(error);

        ImageDataDto? transformed = null;
        try
        {
            // 区域渲染是 WPF 主视口的取图路径。
            // 返回的 PNG 必须和客户端当前显示参数一致：
            // 缩放、旋转、翻转、归一化、亮度/对比度，以及可选伪彩。
            cancellationToken.ThrowIfCancellationRequested();
            transformed = BuildDisplayImage(request, cancellationToken);
            using var ms = new MemoryStream(Math.Max(1024, transformed.ImageWidth * transformed.ImageHeight));

            if (TryGetPseudoColorMapType(request.PseudoColor, out PseudoColorMapType mapType))
            {
                // 伪彩在灰度显示图生成之后再应用。
                cancellationToken.ThrowIfCancellationRequested();
                using ImageColorDto pseudoColor = PseudoColorHelper.GrayToPseudoColor(
                    transformed,
                    mapType,
                    outputManaged: false);
                cancellationToken.ThrowIfCancellationRequested();
                PngEncoder.Encode(pseudoColor, ms);
            }
            else if (transformed.ImageDepth == 8)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PngEncoder.Encode(transformed,ms);
            }
            else if (transformed.ImageDepth == 16)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PngEncoder.Encode(transformed, ms);
            }
            else
            {
                return Fail<byte[]>("编码阶段只支持 8bit / 16bit");
            }

            cancellationToken.ThrowIfCancellationRequested();
            return Success(ms.ToArray());
        }
        catch (OperationCanceledException)
        {
            // WPF 客户端会取消被新缩放/拖动取代的旧请求，后端应尽早停止并等待客户端请求最新视图。
            HttpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            return Fail<byte[]>("请求已取消");
        }
        finally
        {
            if (transformed is not null)
                ImageDataDtoHelper.Free(transformed);
        }
    }


    [HttpPost("InspectPixel")]
    public ActionResult<PixelInspectorResult> InspectPixel([FromBody] PixelInspectRequest request, CancellationToken cancellationToken)
    {
        if (request?.Region is null)
            return BadRequest("请求不能为空");

        if (!TryValidateRegionRequest(request.Region, out string? error))
            return BadRequest(error);

        ImageDataDto? transformed = null;
        try
        {
            // Pixel Inspector 用于采样鼠标指针下方的单个像素。
            // 这里刻意复用 BuildDisplayImage，确保返回值和当前视口渲染结果一致，
            // 而不是绕过旋转、翻转、亮度/对比度等显示状态直接读取原始图。
            cancellationToken.ThrowIfCancellationRequested();
            transformed = BuildDisplayImage(request.Region, cancellationToken);
            int x = Math.Clamp(request.X, 0, transformed.ImageWidth - 1);
            int y = Math.Clamp(request.Y, 0, transformed.ImageHeight - 1);
            int value = ReadPixelValueAny(transformed, x, y);

            return Ok(new PixelInspectorResult
            {
                X = x,
                Y = y,
                RawText = value.ToString(),
                DisplayText = value.ToString()
            });
        }
        catch (OperationCanceledException)
        {
            return StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        finally
        {
            if (transformed is not null)
                ImageDataDtoHelper.Free(transformed);
        }
    }

    [HttpPost("GetLineProfile")]
    public ActionResult<LineProfileResult> GetLineProfile([FromBody] LineProfileRequest request, CancellationToken cancellationToken)
    {
        if (request?.Region is null)
            return BadRequest("请求不能为空");

        if (!TryValidateRegionRequest(request.Region, out string? error))
            return BadRequest(error);

        ImageDataDto? transformed = null;
        try
        {
            // 线剖面基于显示阶段图像计算，保证曲线值和用户看到的图像一致。
            cancellationToken.ThrowIfCancellationRequested();
            transformed = BuildDisplayImage(request.Region, cancellationToken);
            return Ok(BuildLineProfile(transformed, request));
        }
        catch (OperationCanceledException)
        {
            return StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        finally
        {
            if (transformed is not null)
                ImageDataDtoHelper.Free(transformed);
        }
    }

    [HttpPost("GetRoiStatistics")]
    public ActionResult<RoiStatisticsResult> GetRoiStatistics([FromBody] RoiRequest request, CancellationToken cancellationToken)
    {
        if (request?.Region is null)
            return BadRequest("请求不能为空");

        if (!TryValidateRegionRequest(request.Region, out string? error))
            return BadRequest(error);

        ImageDataDto? transformed = null;
        try
        {
            // ROI 统计使用视口坐标和显示值，不使用原始 RAW 图像坐标。
            cancellationToken.ThrowIfCancellationRequested();
            transformed = BuildDisplayImage(request.Region, cancellationToken);
            RectInt roi = CreateRoiRect(request, transformed.ImageWidth, transformed.ImageHeight);
            return Ok(BuildRoiStatistics(transformed, roi));
        }
        catch (OperationCanceledException)
        {
            return StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        finally
        {
            if (transformed is not null)
                ImageDataDtoHelper.Free(transformed);
        }
    }

    [HttpPost("GetHistogram")]
    public ActionResult<HistogramResult> GetHistogram([FromBody] RoiRequest request, CancellationToken cancellationToken)
    {
        if (request?.Region is null)
            return BadRequest("请求不能为空");

        if (!TryValidateRegionRequest(request.Region, out string? error))
            return BadRequest(error);

        ImageDataDto? transformed = null;
        try
        {
            // 直方图使用和 ROI 统计相同的视口 ROI / 显示值约定。
            cancellationToken.ThrowIfCancellationRequested();
            transformed = BuildDisplayImage(request.Region, cancellationToken);
            RectInt roi = CreateRoiRect(request, transformed.ImageWidth, transformed.ImageHeight);
            return Ok(BuildHistogram(transformed, roi));
        }
        catch (OperationCanceledException)
        {
            return StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        finally
        {
            if (transformed is not null)
                ImageDataDtoHelper.Free(transformed);
        }
    }

    [HttpPost("LoadFromFile")]
    public unsafe IActionResult LoadFromFile([FromBody] FileLoadRequest request)
    {
        if (request == null || string.IsNullOrEmpty(request.FilePath))
            return BadRequest("文件路径不能为空");

        if (request.ImageInfo == null)
            return BadRequest("图像信息不能为空");

        try
        {
            if (!System.IO.File.Exists(request.FilePath))
                return BadRequest("文件不存在");

            // 在 BigMemory/unsafe 处理前先校验 RAW 元数据。
            // 错误的宽、高、位深可能导致 try/catch 无法恢复的 native 内存访问错误。
            if (!TryValidateFileImageInfo(request.FilePath, request.ImageInfo, out string? validationError))
                return BadRequest(validationError);

            if (Global.Image != null)
            {
                ImageDataDtoHelper.Free(Global.Image);
            }

            var memoryInfo = BigMemory.ReadFromFile(request.FilePath);
            void* sourcePtr = memoryInfo.Point.ToPointer();

            var imageDto = new ImageDataDto
            {
                Image = new IntPtr(sourcePtr),
                ImageWidth = request.ImageInfo.imageWidth,
                ImageHeight = request.ImageInfo.imageHeight,
                ImageDepth = request.ImageInfo.imageDepth,
                RealDepth = request.ImageInfo.realDepth,
                ImageChannel = request.ImageInfo.imageChannel,
                ImageMemoryMode = ImageMemoryMode.Owned,
                StrideBytesPerRow = request.ImageInfo.imageWidth * (request.ImageInfo.imageDepth / 8) * request.ImageInfo.imageChannel
            };

            Global.Image = imageDto;

            var response = new LoadImageResponse
            {
                ImageId = Guid.NewGuid(),
                ImageWidth = request.ImageInfo.imageWidth,
                ImageHeight = request.ImageInfo.imageHeight
            };
            return Ok(response);
        }
        catch (Exception ex)
        {
            return BadRequest($"加载失败: {ex.Message}");
        }
    }

    private static bool TryValidateFileImageInfo(string filePath, ImageInfo imageInfo, out string? error)
    {
        error = null;

        // 阻止非法 RAW 元数据进入 unsafe 图像处理链路。
        // 一旦触碰 native 内存，AccessViolationException 就不再是普通可恢复的校验错误。
        if (imageInfo.imageWidth <= 0 || imageInfo.imageHeight <= 0)
        {
            error = "图像宽高必须大于 0";
            return false;
        }

        if (imageInfo.imageDepth is not (8 or 16))
        {
            error = "当前只支持 8bit / 16bit RAW 图像";
            return false;
        }

        if (imageInfo.imageChannel != 1)
        {
            error = "当前远程查看器只支持单通道灰度 RAW 图像";
            return false;
        }

        if (imageInfo.realDepth > 0 && imageInfo.realDepth > imageInfo.imageDepth)
        {
            error = "realDepth 不能大于 imageDepth";
            return false;
        }

        long bytesPerPixel = imageInfo.imageDepth / 8L;
        long expectedBytes;
        try
        {
            expectedBytes = checked((long)imageInfo.imageWidth * imageInfo.imageHeight * imageInfo.imageChannel * bytesPerPixel);
        }
        catch (OverflowException)
        {
            error = "图像尺寸过大，字节数计算溢出";
            return false;
        }

        long actualBytes = new FileInfo(filePath).Length;
        if (expectedBytes != actualBytes)
        {
            error = $"RAW 文件长度与图像信息不匹配，期望 {expectedBytes} bytes，实际 {actualBytes} bytes。请检查宽度、高度、位深和通道数。";
            return false;
        }

        return true;
    }

    private static bool TryValidateRegionRequest(GetRegionRequest? request, out string? error)
    {
        error = null;

        // 在分配中间图像前，先校验所有会影响裁剪尺寸和变换的请求参数。
        if (request == null)
        {
            error = "请求不能为空";
            return false;
        }

        if (request.ImageId == Guid.Empty)
        {
            error = "ImageId 不能为空";
            return false;
        }

        if (request.Width <= 0 || request.Height <= 0)
        {
            error = "CropWidth/CropHeight 必须大于 0";
            return false;
        }

        if (request.Scale <= 0)
        {
            error = "Scale 必须大于 0";
            return false;
        }

        if (request.Rotation is not (0 or 90 or 180 or 270))
        {
            error = "Rotation 只支持 0/90/180/270";
            return false;
        }

        if (Global.Image == null)
        {
            error = "没有加载图像";
            return false;
        }

        return true;
    }

    private static bool TryGetPseudoColorMapType(string? pseudoColor, out PseudoColorMapType mapType)
    {
        // 空伪彩表示保持灰度显示；否则解析 WPF 客户端传入的伪彩图名称。
        if (!string.IsNullOrWhiteSpace(pseudoColor) &&
            Enum.TryParse(pseudoColor, true, out mapType))
        {
            return true;
        }

        mapType = default;
        return false;
    }

    private static ImageDataDto BuildDisplayImage(GetRegionRequest request, CancellationToken cancellationToken)
    {
        // 构建视口渲染和分析接口共用的标准显示阶段图像。
        // 将这条链路集中在这里，确保线剖面、ROI 统计、直方图和 Pixel Inspector
        // 都使用和 GetImageRegion 相同的缩放、旋转、翻转、归一化和亮度/对比度逻辑。
        ImageDataDto src = Global.Image ?? throw new InvalidOperationException("没有加载图像");

        ImageDataDto? cropped = null;
        ImageDataDto? scaled = null;
        ImageDataDto? normalized = null;
        ImageDataDto? transformed = null;

        int min = 10;
        int max = 2050;

        try
        {
            // 在耗时阶段之间检查取消，避免已废弃的缩放/拖动请求继续占用后端计算。
            cancellationToken.ThrowIfCancellationRequested();
            int finalWidth = request.Width;
            int finalHeight = request.Height;

            // 后端根据 Scale 从原图采样更大或更小的区域，
            // 再缩放回客户端请求的输出尺寸。
            int sourceCropWidth = Math.Max(1, (int)Math.Round(finalWidth / request.Scale));
            int sourceCropHeight = Math.Max(1, (int)Math.Round(finalHeight / request.Scale));

            if (src.ImageDepth == 8)
            {
                // 8-bit grayscale can be cropped directly.
                cropped = ImageDataDtoHelper.CropRegionWithPaddingAlphaToDto(
                    source: src.Image.ToPointer(),
                    imageWidth: src.ImageWidth,
                    imageHeight: src.ImageHeight,
                    centerX: request.CenterX,
                    centerY: request.CenterY,
                    cropWidth: sourceCropWidth,
                    cropHeight: sourceCropHeight,
                    pixelSize: 1,
                    strideBytesPerRow: src.StrideBytesPerRow,
                    realDepth: src.RealDepth > 0 ? src.RealDepth : 8);
            }
            else if (src.ImageDepth == 16)
            {
                // 16-bit source is converted to a displayable grayscale DTO during crop.
                cropped = ImageDataDtoHelper.CropRegionWithPaddingAlpha16To8ToDto(
                    source: src.Image.ToPointer(),
                    imageWidth: src.ImageWidth,
                    imageHeight: src.ImageHeight,
                    centerX: request.CenterX,
                    centerY: request.CenterY,
                    cropWidth: sourceCropWidth,
                    cropHeight: sourceCropHeight,
                    strideBytesPerRow: src.StrideBytesPerRow,
                    shift: 4,
                    realDepth: src.RealDepth > 0 ? src.RealDepth : 16);
            }
            else
            {
                throw new InvalidOperationException("只支持 8bit / 16bit");
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (cropped.ImageWidth != finalWidth || cropped.ImageHeight != finalHeight)
            {
                // 裁剪后再缩放，保证返回 buffer 始终匹配视口缓冲区尺寸。
                scaled = ImageDataDtoTransform.ScaleBicubic(cropped, finalWidth, finalHeight);
            }
            else
            {
                scaled = ImageDataDtoHelper.Clone(cropped, false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (request.EnableNormalize && max > min)
            {
                // 在旋转、翻转和亮度/对比度处理前归一化，保证后续分析看到同一份显示阶段图像。
                normalized = ImageDataDtoNormalizeHelper.NormalizeKeepRealDepth(scaled, min, max);
            }
            else
            {
                normalized = ImageDataDtoHelper.Clone(scaled, false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            transformed = ImageDataDtoTransform.RotateAndFlip(
                normalized,
                request.Rotation,
                request.FlipX,
                request.FlipY);

            cancellationToken.ThrowIfCancellationRequested();
            if (Math.Abs(request.Brightness) > 0.01 || Math.Abs(request.Contrast) > 0.01)
            {
                // 亮度/对比度是可选伪彩编码前的最后一个灰度处理阶段。
                double contrastFactor = 1.0 + (request.Contrast / 100.0);
                var tonedImage = ImageToneOps.AdjustBrightnessContrast(
                    transformed,
                    request.Brightness,
                    contrastFactor);

                ImageDataDtoHelper.Free(transformed);
                transformed = tonedImage;
            }

            cancellationToken.ThrowIfCancellationRequested();
            return transformed;
        }
        finally
        {
            if (cropped is not null)
                ImageDataDtoHelper.Free(cropped);
            if (scaled is not null)
                ImageDataDtoHelper.Free(scaled);
            if (normalized is not null)
                ImageDataDtoHelper.Free(normalized);
        }
    }

    private static LineProfileResult BuildLineProfile(ImageDataDto image, LineProfileRequest request)
    {
        // 在显示图像坐标中采样包含端点的线段，使用简单的最近邻步进。
        int x0 = Math.Clamp(request.X0, 0, image.ImageWidth - 1);
        int y0 = Math.Clamp(request.Y0, 0, image.ImageHeight - 1);
        int x1 = Math.Clamp(request.X1, 0, image.ImageWidth - 1);
        int y1 = Math.Clamp(request.Y1, 0, image.ImageHeight - 1);

        int steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
        steps = Math.Max(1, steps);

        double[] distances = new double[steps + 1];
        double[] values = new double[steps + 1];

        for (int i = 0; i <= steps; i++)
        {
            double t = i / (double)steps;
            int x = (int)Math.Round(x0 + ((x1 - x0) * t));
            int y = (int)Math.Round(y0 + ((y1 - y0) * t));

            x = Math.Clamp(x, 0, image.ImageWidth - 1);
            y = Math.Clamp(y, 0, image.ImageHeight - 1);

            values[i] = ReadPixelValueAny(image, x, y);
            distances[i] = Math.Sqrt(Math.Pow(x - x0, 2) + Math.Pow(y - y0, 2));
        }

        return new LineProfileResult
        {
            Distances = distances,
            Values = values,
            ValueLabel = "Display Value"
        };
    }

    private static RoiStatisticsResult BuildRoiStatistics(ImageDataDto image, RectInt roi)
    {
        // 使用 double 累加一阶和二阶矩，提升大 ROI 下均值和标准差的稳定性。
        long count = (long)roi.Width * roi.Height;
        int min = int.MaxValue;
        int max = int.MinValue;
        double sum = 0;
        double sumSquares = 0;

        for (int y = roi.Y; y < roi.Bottom; y++)
        {
            for (int x = roi.X; x < roi.Right; x++)
            {
                int value = ReadPixelValueAny(image, x, y);
                if (value < min)
                    min = value;
                if (value > max)
                    max = value;
                sum += value;
                sumSquares += (double)value * value;
            }
        }

        double mean = count == 0 ? 0 : sum / count;
        double variance = count == 0 ? 0 : Math.Max(0, (sumSquares / count) - (mean * mean));

        return new RoiStatisticsResult
        {
            ValueLabel = "Display Value",
            X = roi.X,
            Y = roi.Y,
            Width = roi.Width,
            Height = roi.Height,
            PixelCount = count,
            Min = count == 0 ? 0 : min,
            Max = count == 0 ? 0 : max,
            Mean = mean,
            StdDev = Math.Sqrt(variance),
            Sum = sum
        };
    }

    private static HistogramResult BuildHistogram(ImageDataDto image, RectInt roi)
    {
        // 直方图桶数限制为 256，避免 16bit 大范围数据给客户端显示带来过高成本。
        long count = (long)roi.Width * roi.Height;
        if (count == 0)
        {
            return new HistogramResult
            {
                ValueLabel = "Display Value",
                BinCenters = [0],
                Counts = [0],
                Min = 0,
                Max = 0,
                PixelCount = 0
            };
        }

        int min = int.MaxValue;
        int max = int.MinValue;

        for (int y = roi.Y; y < roi.Bottom; y++)
        {
            for (int x = roi.X; x < roi.Right; x++)
            {
                int value = ReadPixelValueAny(image, x, y);
                if (value < min)
                    min = value;
                if (value > max)
                    max = value;
            }
        }

        int binCount = Math.Clamp(max - min + 1, 1, 256);
        double[] centers = new double[binCount];
        double[] bins = new double[binCount];
        double range = Math.Max(1, max - min + 1);

        for (int i = 0; i < binCount; i++)
        {
            centers[i] = min + ((i + 0.5) * range / binCount);
        }

        for (int y = roi.Y; y < roi.Bottom; y++)
        {
            for (int x = roi.X; x < roi.Right; x++)
            {
                int value = ReadPixelValueAny(image, x, y);
                int index = (int)(((value - min) * (double)binCount) / range);
                bins[Math.Min(index, binCount - 1)]++;
            }
        }

        return new HistogramResult
        {
            ValueLabel = "Display Value",
            BinCenters = centers,
            Counts = bins,
            Min = min,
            Max = max,
            PixelCount = count
        };
    }

    private static RectInt CreateRoiRect(RoiRequest request, int width, int height)
    {
        // 归一化拖拽方向，并将 ROI 限制在变换后的显示图像范围内。
        int x0 = Math.Clamp(Math.Min(request.X0, request.X1), 0, width - 1);
        int y0 = Math.Clamp(Math.Min(request.Y0, request.Y1), 0, height - 1);
        int x1 = Math.Clamp(Math.Max(request.X0, request.X1), 0, width);
        int y1 = Math.Clamp(Math.Max(request.Y0, request.Y1), 0, height);

        return new RectInt(
            x0,
            y0,
            Math.Max(1, x1 - x0),
            Math.Max(1, y1 - y0));
    }

    private static int ReadPixelValueAny(ImageDataDto image, int x, int y)
    {
        // ImageDataDto 可能由托管字节数组或非托管指针承载，取决于当前变换阶段。
        int bytesPerPixel = image.ImageDepth / 8;
        int offset = (y * image.StrideBytesPerRow) + (x * bytesPerPixel);

        if (image.ImageBytes is not null)
        {
            return image.ImageDepth switch
            {
                8 => image.ImageBytes[offset],
                16 => BinaryPrimitives.ReadUInt16LittleEndian(image.ImageBytes.AsSpan(offset, 2)),
                _ => throw new NotSupportedException($"Unsupported depth: {image.ImageDepth}.")
            };
        }

        if (image.Image == IntPtr.Zero)
            throw new InvalidOperationException("Image data is not available.");

        byte* source = (byte*)image.Image.ToPointer();
        return image.ImageDepth switch
        {
            8 => source[offset],
            16 => *(ushort*)(source + offset),
            _ => throw new NotSupportedException($"Unsupported depth: {image.ImageDepth}.")
        };
    }

    private readonly record struct RectInt(int X, int Y, int Width, int Height)
    {
        public int Right => X + Width;

        public int Bottom => Y + Height;
    }
    
    
    private MessageResponse<T> Fail<T>(string? error)
    {
        // 保持 MessageResponse 包装结构稳定，避免破坏 WPF 客户端解析逻辑。
        return new MessageResponse<T>() { ErrorMessage = error };
    }

    private MessageResponse<T> Success<T>(T data)
    {
        // 区域图像字节仍按设计放在 MessageResponse<byte[]> 中返回。
        return new MessageResponse<T>() { Data = data };
    }
}
