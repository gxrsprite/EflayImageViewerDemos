using System.Runtime.InteropServices;
using System.Buffers.Binary;
using System.Text.Json;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Ruifei.ImageDtoOps;
using SixLabors.ImageSharp.PixelFormats;

namespace AvaloniaMemoryImageViewer;

public unsafe sealed class ImageViewportRenderer : IDisposable
{
    private static readonly LogScope Logger = AppLogger.ForContext<ImageViewportRenderer>();

    private MemoryInfo? _memoryInfo;
    private ImageDataDto? _decodedImage;
    private ImageColorDto? _decodedColorImage;
    private ImageInfo? _imageInfo;
    private MinMaxResult? _loadedImageMinMax;
    private ImageDataDto? _cachedBeforeNormalizeImage;
    private ImageDataDto? _cachedBeforePseudoColorImage;
    private ImageColorDto? _cachedColorDisplayImage;
    private int _cachedAnalysisWidth;
    private int _cachedAnalysisHeight;

    public ViewerState State { get; } = new();

    public bool HasImage => (_memoryInfo is not null || _decodedImage is not null || _decodedColorImage is not null) && _imageInfo is not null;

    public bool IsColorImage => _decodedColorImage is not null;

    public string CurrentFilePath { get; private set; } = string.Empty;

    public void Dispose()
    {
        ClearAnalysisCache();
        ReleaseMemory();
    }

    public void LoadImage(string imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
            throw new ArgumentException("Image path is required.", nameof(imagePath));

        string extension = Path.GetExtension(imagePath).ToLowerInvariant();
        switch (extension)
        {
            case ".raw":
                LoadRaw(imagePath);
                return;
            case ".png":
                using (FileStream stream = File.OpenRead(imagePath))
                {
                    LoadDecodedImage(PngDecoder.DecodeImageDataDto(stream), imagePath);
                }

                return;
            case ".tif":
            case ".tiff":
                using (FileStream stream = File.OpenRead(imagePath))
                {
                    LoadDecodedImage(TiffDecoder.DecodeImageDataDto(stream), imagePath);
                }

                return;
            default:
                throw new NotSupportedException($"Unsupported image format: {extension}");
        }
    }

    public void LoadColorImage(string imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
            throw new ArgumentException("Image path is required.", nameof(imagePath));

        string extension = Path.GetExtension(imagePath).ToLowerInvariant();
        switch (extension)
        {
            case ".png":
                using (FileStream stream = File.OpenRead(imagePath))
                {
                    LoadDecodedColorImage(PngDecoder.DecodeImageColorDto(stream), imagePath);
                }

                return;
            case ".jpg":
            case ".jpeg":
                using (FileStream stream = File.OpenRead(imagePath))
                {
                    LoadDecodedColorImage(DecodeColorJpeg(stream), imagePath);
                }

                return;
            case ".tif":
            case ".tiff":
                using (FileStream stream = File.OpenRead(imagePath))
                {
                    LoadDecodedColorImage(DecodeColorTiff(stream), imagePath);
                }

                return;
            default:
                throw new NotSupportedException("Color image open currently supports PNG/JPEG/TIFF only.");
        }
    }

    private void LoadRaw(string rawFilePath)
    {
        if (string.IsNullOrWhiteSpace(rawFilePath))
            throw new ArgumentException("RAW file path is required.", nameof(rawFilePath));

        string jsonPath = Path.ChangeExtension(rawFilePath, ".json");
        if (!File.Exists(jsonPath))
            throw new FileNotFoundException("Matching JSON metadata file was not found.", jsonPath);

        ImageInfo? imageInfo = JsonSerializer.Deserialize(
            File.ReadAllText(jsonPath),
            ViewerJsonSerializerContext.Default.ImageInfo);
        if (imageInfo is null)
            throw new InvalidOperationException("Failed to parse JSON metadata file.");

        ValidateRawImageFile(rawFilePath, imageInfo);

        ReleaseMemory();
        ClearAnalysisCache();

        _memoryInfo = BigMemory.ReadFromFile(rawFilePath);
        _imageInfo = imageInfo;
        CurrentFilePath = rawFilePath;
        _loadedImageMinMax = FindMinMax(_memoryInfo.Point, imageInfo);

        Reset();
    }

    private static void ValidateRawImageFile(string rawFilePath, ImageInfo imageInfo)
    {
        if (imageInfo.imageWidth <= 0 || imageInfo.imageHeight <= 0)
            throw new InvalidOperationException("RAW metadata image width and height must be greater than 0.");

        if (imageInfo.imageDepth is not (8 or 16))
            throw new NotSupportedException("The Avalonia viewer currently supports 8-bit and 16-bit RAW images only.");

        if (imageInfo.imageChannel != 1)
            throw new NotSupportedException("The Avalonia viewer currently supports grayscale single-channel RAW images only.");

        if (imageInfo.realDepth > 0 && imageInfo.realDepth > imageInfo.imageDepth)
            throw new InvalidOperationException("RAW metadata realDepth cannot be greater than imageDepth.");

        long expectedBytes;
        try
        {
            expectedBytes = checked((long)imageInfo.imageWidth * imageInfo.imageHeight * imageInfo.imageChannel * (imageInfo.imageDepth / 8L));
        }
        catch (OverflowException)
        {
            throw new InvalidOperationException("RAW metadata dimensions are too large.");
        }

        long actualBytes = new FileInfo(rawFilePath).Length;
        if (expectedBytes != actualBytes)
        {
            throw new InvalidOperationException(
                $"RAW file length does not match metadata. Expected {expectedBytes} bytes, actual {actualBytes} bytes. Check width, height, depth and channel count.");
        }
    }

    private void LoadDecodedImage(ImageDataDto decodedImage, string imagePath)
    {
        try
        {
            decodedImage.ValidateBasic();

            if (decodedImage.ImageChannel != 1)
                throw new NotSupportedException("Only grayscale single-channel PNG/TIFF images are supported.");
            if (!decodedImage.HasUnmanagedImage)
                throw new InvalidOperationException("Decoded image must provide unmanaged image data.");

            ReleaseMemory();
            ClearAnalysisCache();

            _decodedImage = decodedImage;
            _imageInfo = new ImageInfo
            {
                imageWidth = decodedImage.ImageWidth,
                imageHeight = decodedImage.ImageHeight,
                imageDepth = decodedImage.ImageDepth,
                realDepth = decodedImage.RealDepth <= 0 ? decodedImage.ImageDepth : decodedImage.RealDepth,
                imageChannel = decodedImage.ImageChannel,
                ScanDirection = null,
                LightRoadType = null,
                Transpose = null
            };
            CurrentFilePath = imagePath;
            _loadedImageMinMax = FindMinMax(decodedImage.Image, _imageInfo);

            Reset();
        }
        catch
        {
            decodedImage.Dispose();
            throw;
        }
    }

    private void LoadDecodedColorImage(ImageColorDto decodedImage, string imagePath)
    {
        try
        {
            decodedImage.ValidateBasic();
            ImageColorDtoHelper.Validate(decodedImage);

            ReleaseMemory();
            ClearAnalysisCache();

            _decodedColorImage = decodedImage;
            _imageInfo = new ImageInfo
            {
                imageWidth = decodedImage.ImageWidth,
                imageHeight = decodedImage.ImageHeight,
                imageDepth = decodedImage.ImageDepth,
                realDepth = decodedImage.RealDepth <= 0 ? decodedImage.ImageDepth : decodedImage.RealDepth,
                imageChannel = decodedImage.ImageChannel,
                ScanDirection = null,
                LightRoadType = null,
                Transpose = null
            };
            CurrentFilePath = imagePath;
            _loadedImageMinMax = null;

            Reset();
        }
        catch
        {
            decodedImage.Dispose();
            throw;
        }
    }

    public void Reset()
    {
        if (_imageInfo is null)
            return;

        State.Scale = 1.0;
        State.CenterX = _imageInfo.imageWidth / 2;
        State.CenterY = _imageInfo.imageHeight / 2;
        State.Brightness = 0;
        State.Contrast = 0;
        State.EnablePseudoColor = false;
        State.PseudoColorMapType = PseudoColorMapType.Jet;
        State.RotationDegrees = 0;
        State.FlipHorizontal = false;
        State.FlipVertical = false;
        State.Normalize = false;
        State.MathOperations.Clear();
    }

    public void RotateClockwise()
    {
        State.RotationDegrees = (State.RotationDegrees + 90) % 360;
    }

    public void RotateCounterClockwise()
    {
        State.RotationDegrees = (State.RotationDegrees + 270) % 360;
    }

    public void ToggleFlipHorizontal()
    {
        State.FlipHorizontal = !State.FlipHorizontal;
    }

    public void ToggleFlipVertical()
    {
        State.FlipVertical = !State.FlipVertical;
    }

    public void Zoom(double factor)
    {
        State.Scale = Math.Clamp(State.Scale * factor, 0.05, 64.0);
    }

    public void FitToViewport(int viewWidth, int viewHeight)
    {
        if (_imageInfo is null || viewWidth <= 0 || viewHeight <= 0)
            return;

        (int preTransformViewWidth, int preTransformViewHeight) = GetPreTransformViewSize(viewWidth, viewHeight);
        double scaleX = (double)preTransformViewWidth / _imageInfo.imageWidth;
        double scaleY = (double)preTransformViewHeight / _imageInfo.imageHeight;

        State.Scale = Math.Clamp(Math.Min(scaleX, scaleY), 0.05, 64.0);
        State.CenterX = _imageInfo.imageWidth / 2;
        State.CenterY = _imageInfo.imageHeight / 2;
    }

    public void ShowActualPixels()
    {
        if (_imageInfo is null)
            return;

        State.Scale = 1.0;
        State.CenterX = _imageInfo.imageWidth / 2;
        State.CenterY = _imageInfo.imageHeight / 2;
    }

    public void Pan(double deltaPixelsX, double deltaPixelsY)
    {
        if (_imageInfo is null)
            return;

        double scale = Math.Max(State.Scale, 0.0001);
        (double imageDeltaX, double imageDeltaY) = MapDisplayDeltaToImageDelta(deltaPixelsX, deltaPixelsY);
        State.CenterX = (int)Math.Round(State.CenterX - imageDeltaX / scale);
        State.CenterY = (int)Math.Round(State.CenterY - imageDeltaY / scale);
        ClampCenter();
    }

    public string GetStatusText()
    {
        if (_imageInfo is null)
            return "No image loaded.";

        string flipText = State.FlipHorizontal || State.FlipVertical
            ? $"{(State.FlipHorizontal ? "H" : string.Empty)}{(State.FlipVertical ? "V" : string.Empty)}"
            : "Off";

        if (IsColorImage)
        {
            return $"Zoom {State.Scale:F2}x | Center ({State.CenterX}, {State.CenterY}) | RGB {_imageInfo.imageDepth}bit | Rotate {State.RotationDegrees} | Flip {flipText} | Bright {(int)Math.Round(State.Brightness)} | Contrast {(int)Math.Round(State.Contrast)}";
        }

        string normalizeText = State.Normalize && _loadedImageMinMax is MinMaxResult mm
            ? $"Norm({mm.Min}-{mm.Max})"
            : "Norm(Off)";
        string mathText = State.HasMathOperations
            ? $"Math({string.Join(" -> ", State.MathOperations.Select(DescribeMathOperation))})"
            : "Math(Off)";

        return $"Zoom {State.Scale:F2}x | Center ({State.CenterX}, {State.CenterY}) | Depth {_imageInfo.imageDepth}bit | Rotate {State.RotationDegrees} | Flip {flipText} | {normalizeText} | {mathText} | Pseudo {(State.EnablePseudoColor ? State.PseudoColorMapType : "Off")}";
    }

    public Bitmap? Render(int viewWidth, int viewHeight)
    {
        if ((_memoryInfo is null && _decodedImage is null && _decodedColorImage is null) || _imageInfo is null || viewWidth <= 0 || viewHeight <= 0)
            return null;

        State.ViewWidth = viewWidth;
        State.ViewHeight = viewHeight;
        ClampCenter();
        ClearAnalysisCache();

        if (IsColorImage)
            return RenderColor(viewWidth, viewHeight);

        int bytesPerPixel = _imageInfo.imageDepth / 8;
        if (bytesPerPixel <= 0)
            throw new NotSupportedException("Only 8-bit and 16-bit grayscale images are supported.");
        EnsureAnalysisCache(viewWidth, viewHeight);

        if (_cachedBeforePseudoColorImage is null || _cachedBeforeNormalizeImage is null)
            throw new InvalidOperationException("Analysis cache is not available.");

        (int cropWidth, int cropHeight) = GetCurrentCropSize(viewWidth, viewHeight);

        string mode = State.EnablePseudoColor ? State.PseudoColorMapType.ToString() : "Gray";
        if (ViewerAppSettingsStore.Current.EnableDebugPngDump)
        {
            using MemoryStream pngStream = new();

            if (State.EnablePseudoColor)
            {
                using ImageColorDto pseudoColor = PseudoColorHelper.GrayToPseudoColor(
                    _cachedBeforePseudoColorImage,
                    State.PseudoColorMapType,
                    outputManaged: false);
                PngEncoder.Encode(pseudoColor, pngStream);
            }
            else
            {
                PngEncoder.Encode(_cachedBeforePseudoColorImage, pngStream);
            }

            string debugPngPath = WriteDebugPng(
                pngStream.ToArray(),
                viewWidth,
                viewHeight,
                cropWidth,
                cropHeight,
                mode);
            Logger.Information(
                "Render pipeline band-extract->crop->scale->brightness/contrast->8bit->rotate->flip->pseudo complete, view={ViewWidth}x{ViewHeight}, crop={CropWidth}x{CropHeight}, mode={Mode}, file={DebugPngPath}",
                viewWidth,
                viewHeight,
                cropWidth,
                cropHeight,
                mode,
                debugPngPath);
        }
        else
        {
            Logger.Information(
                "Render pipeline band-extract->crop->scale->brightness/contrast->8bit->rotate->flip->pseudo complete, view={ViewWidth}x{ViewHeight}, crop={CropWidth}x{CropHeight}, mode={Mode}",
                viewWidth,
                viewHeight,
                cropWidth,
                cropHeight,
                mode);
        }

        return State.EnablePseudoColor
            ? CreateBitmapFromPseudoColor(_cachedBeforePseudoColorImage, State.PseudoColorMapType)
            : CreateBitmapFromGray8(_cachedBeforePseudoColorImage);
    }

    public LineProfileSampleResult SampleLineProfile(
        Point startPoint,
        Point endPoint,
        AnalysisSampleStage sampleStage,
        int viewWidth,
        int viewHeight,
        int overscanPixels)
    {
        if ((_memoryInfo is null && _decodedImage is null && _decodedColorImage is null) || _imageInfo is null)
            throw new InvalidOperationException("Image source is not loaded.");

        int renderWidth = viewWidth + (overscanPixels * 2);
        int renderHeight = viewHeight + (overscanPixels * 2);
        Point imageStart = new(startPoint.X + overscanPixels, startPoint.Y + overscanPixels);
        Point imageEnd = new(endPoint.X + overscanPixels, endPoint.Y + overscanPixels);

        if (IsColorImage)
        {
            using ImageColorDto sampledColorImage = BuildColorAnalysisImageRaw(renderWidth, renderHeight);
            return SampleLineProfileFromColorImage(sampledColorImage, imageStart, imageEnd, "Raw Luma");
        }

        using ImageDataDto sampledGrayImage = BuildAnalysisImage(sampleStage, renderWidth, renderHeight);

        return SampleLineProfileFromImage(
            sampledGrayImage,
            imageStart,
            imageEnd,
            GetValueLabel(sampleStage));
    }

    public RoiStatisticsResult SampleRectangleStatistics(
        Point startPoint,
        Point endPoint,
        AnalysisSampleStage sampleStage,
        int viewWidth,
        int viewHeight,
        int overscanPixels)
    {
        if ((_memoryInfo is null && _decodedImage is null && _decodedColorImage is null) || _imageInfo is null)
            throw new InvalidOperationException("Image source is not loaded.");

        int renderWidth = viewWidth + (overscanPixels * 2);
        int renderHeight = viewHeight + (overscanPixels * 2);

        if (IsColorImage)
        {
            EnsureColorAnalysisCache(renderWidth, renderHeight);
            if (_cachedColorDisplayImage is null)
                throw new InvalidOperationException("Color analysis cache is not available.");

            RectInt colorRoi = CreateRoiRect(startPoint, endPoint, overscanPixels, _cachedColorDisplayImage.ImageWidth, _cachedColorDisplayImage.ImageHeight);
            return AnalyzeColorRoi(_cachedColorDisplayImage, colorRoi, "Display Luma");
        }

        using ImageDataDto sampledImage = BuildAnalysisImage(sampleStage, renderWidth, renderHeight);
        RectInt roi = CreateRoiRect(startPoint, endPoint, overscanPixels, sampledImage.ImageWidth, sampledImage.ImageHeight);
        return AnalyzeRoi(sampledImage, roi, GetValueLabel(sampleStage));
    }

    public HistogramResult SampleHistogram(
        Point startPoint,
        Point endPoint,
        AnalysisSampleStage sampleStage,
        int viewWidth,
        int viewHeight,
        int overscanPixels)
    {
        if ((_memoryInfo is null && _decodedImage is null && _decodedColorImage is null) || _imageInfo is null)
            throw new InvalidOperationException("Image source is not loaded.");

        int renderWidth = viewWidth + (overscanPixels * 2);
        int renderHeight = viewHeight + (overscanPixels * 2);

        if (IsColorImage)
        {
            EnsureColorAnalysisCache(renderWidth, renderHeight);
            if (_cachedColorDisplayImage is null)
                throw new InvalidOperationException("Color analysis cache is not available.");

            RectInt colorRoi = CreateRoiRect(startPoint, endPoint, overscanPixels, _cachedColorDisplayImage.ImageWidth, _cachedColorDisplayImage.ImageHeight);
            return BuildColorHistogram(_cachedColorDisplayImage, colorRoi, "Display Luma");
        }

        using ImageDataDto sampledImage = BuildAnalysisImage(sampleStage, renderWidth, renderHeight);
        RectInt roi = CreateRoiRect(startPoint, endPoint, overscanPixels, sampledImage.ImageWidth, sampledImage.ImageHeight);
        return BuildHistogram(sampledImage, roi, GetValueLabel(sampleStage));
    }

    public PixelInspectorResult? InspectPixel(Point hostPoint, int viewWidth, int viewHeight, int overscanPixels)
    {
        if ((_memoryInfo is null && _decodedImage is null && _decodedColorImage is null) || _imageInfo is null)
            return null;

        int renderWidth = viewWidth + (overscanPixels * 2);
        int renderHeight = viewHeight + (overscanPixels * 2);
        if (IsColorImage)
        {
            EnsureColorAnalysisCache(renderWidth, renderHeight);
            if (_cachedColorDisplayImage is null)
                return null;
        }
        else
        {
            EnsureAnalysisCache(renderWidth, renderHeight);

            if (_cachedBeforeNormalizeImage is null || _cachedBeforePseudoColorImage is null)
                return null;
        }

        int displayX = (int)Math.Round(hostPoint.X) + overscanPixels;
        int displayY = (int)Math.Round(hostPoint.Y) + overscanPixels;
        int displayWidth = IsColorImage ? _cachedColorDisplayImage!.ImageWidth : _cachedBeforePseudoColorImage!.ImageWidth;
        int displayHeight = IsColorImage ? _cachedColorDisplayImage!.ImageHeight : _cachedBeforePseudoColorImage!.ImageHeight;
        if (displayX < 0 ||
            displayY < 0 ||
            displayX >= displayWidth ||
            displayY >= displayHeight)
        {
            return null;
        }

        SourcePoint? sourcePoint = TryMapDisplayPointToSourcePoint(displayX, displayY, renderWidth, renderHeight);
        if (sourcePoint is null)
            return null;

        if (IsColorImage)
        {
            using ImageColorDto borrowedColorSource = CreateBorrowedColorSourceDto();
            ColorPixel raw = ReadColorPixelAny(borrowedColorSource, sourcePoint.Value.X, sourcePoint.Value.Y);
            ColorPixel display = ReadColorPixel(_cachedColorDisplayImage!, displayX, displayY);
            return new PixelInspectorResult
            {
                X = sourcePoint.Value.X,
                Y = sourcePoint.Value.Y,
                RawText = $"R{raw.R} G{raw.G} B{raw.B}",
                DisplayText = $"R{display.R} G{display.G} B{display.B}"
            };
        }

        int rawValue;
        using (ImageDataDto borrowedSource = CreateBorrowedSourceDto())
        {
            rawValue = ReadPixelValueAny(borrowedSource, sourcePoint.Value.X, sourcePoint.Value.Y);
        }

        return new PixelInspectorResult
        {
            X = sourcePoint.Value.X,
            Y = sourcePoint.Value.Y,
            RawText = rawValue.ToString(),
            DisplayText = ReadPixelValue(_cachedBeforePseudoColorImage!, displayX, displayY).ToString()
        };
    }

    private ImageDataDto BuildViewportSource(int cropWidth, int cropHeight)
    {
        if (_imageInfo is null)
            throw new InvalidOperationException("Image source is not loaded.");

        using ImageDataDto borrowedSource = CreateBorrowedSourceDto();
        ImageDataDto borrowed = ImageDataDtoHelper.ToManagedCopy(borrowedSource);

        try
        {
            bool isTransposed = _imageInfo.Transpose ?? false;
            ImageDataDto workingImage = borrowed;
            ImageDataDto? ownedWorkingImage = null;

            int workingCenterX = State.CenterX;
            int workingCenterY = State.CenterY;
            int workingCropWidth = cropWidth;
            int workingCropHeight = cropHeight;

            if (isTransposed)
            {
                ownedWorkingImage = ImageDataDtoTransform.Rotate90CW(workingImage, MemoryConvertType.ToManaged);
                workingImage = ownedWorkingImage;

                workingCenterX = State.CenterY;
                workingCenterY = _imageInfo.imageWidth - 1 - State.CenterX;
                workingCropWidth = cropHeight;
                workingCropHeight = cropWidth;
            }

            ImageDataDtoCropHelper.CropBandResult bandResult =
                ImageDataDtoCropHelper.ExtractRowBandWithPaddingToDto(
                    workingImage,
                    workingCenterY,
                    workingCropHeight);

            try
            {
                if (bandResult.Dto is null)
                    throw new InvalidOperationException("Band extraction failed.");

                ImageDataDto cropped = ImageDataDtoCropHelper.CropWithPaddingFromDto(
                    bandResult,
                    workingCenterX,
                    workingCropWidth);

                if (ownedWorkingImage is not null)
                {
                    ownedWorkingImage.Dispose();
                }

                borrowed.Dispose();

                if (!isTransposed)
                    return cropped;

                ImageDataDto rotatedBack = ImageDataDtoTransform.Rotate90CCW(cropped, MemoryConvertType.ToManaged);
                cropped.Dispose();
                return rotatedBack;
            }
            finally
            {
                bandResult.Dto?.Dispose();
            }
        }
        catch
        {
            borrowed.Dispose();
            throw;
        }
    }

    private Bitmap RenderColor(int viewWidth, int viewHeight)
    {
        EnsureColorAnalysisCache(viewWidth, viewHeight);
        if (_cachedColorDisplayImage is null)
            throw new InvalidOperationException("Color analysis cache is not available.");

        (int cropWidth, int cropHeight) = GetCurrentCropSize(viewWidth, viewHeight);

        if (ViewerAppSettingsStore.Current.EnableDebugPngDump)
        {
            using MemoryStream pngStream = new();
            PngEncoder.Encode(_cachedColorDisplayImage, pngStream);

            string debugPngPath = WriteDebugPng(
                pngStream.ToArray(),
                viewWidth,
                viewHeight,
                cropWidth,
                cropHeight,
                "Color");
            Logger.Information(
                "Render pipeline color-crop->scale->brightness/contrast->rotate->flip complete, view={ViewWidth}x{ViewHeight}, crop={CropWidth}x{CropHeight}, file={DebugPngPath}",
                viewWidth,
                viewHeight,
                cropWidth,
                cropHeight,
                debugPngPath);
        }
        else
        {
            Logger.Information(
                "Render pipeline color-crop->scale->brightness/contrast->rotate->flip complete, view={ViewWidth}x{ViewHeight}, crop={CropWidth}x{CropHeight}",
                viewWidth,
                viewHeight,
                cropWidth,
                cropHeight);
        }

        return CreateBitmapFromColor(_cachedColorDisplayImage);
    }

    private ImageColorDto BuildColorAnalysisImage(int viewWidth, int viewHeight)
    {
        (int preTransformViewWidth, int preTransformViewHeight) = GetPreTransformViewSize(viewWidth, viewHeight);
        int cropWidth = Math.Max(1, (int)Math.Round(preTransformViewWidth / State.Scale));
        int cropHeight = Math.Max(1, (int)Math.Round(preTransformViewHeight / State.Scale));

        using ImageColorDto cropped = BuildColorViewportSource(cropWidth, cropHeight);
        using ImageColorDto scaled = ImageColorDtoTransform.Resize(
            cropped,
            preTransformViewWidth,
            preTransformViewHeight,
            ImageResizeMode.Adaptive,
            outputManaged: true);
        using ImageColorDto adjusted = ApplyColorBrightnessContrast(scaled);
        return ApplyColorRotationFlip(adjusted);
    }

    private ImageColorDto BuildColorAnalysisImageRaw(int viewWidth, int viewHeight)
    {
        (int preTransformViewWidth, int preTransformViewHeight) = GetPreTransformViewSize(viewWidth, viewHeight);
        int cropWidth = Math.Max(1, (int)Math.Round(preTransformViewWidth / State.Scale));
        int cropHeight = Math.Max(1, (int)Math.Round(preTransformViewHeight / State.Scale));

        using ImageColorDto cropped = BuildColorViewportSource(cropWidth, cropHeight);
        using ImageColorDto scaled = ImageColorDtoTransform.Resize(
            cropped,
            preTransformViewWidth,
            preTransformViewHeight,
            ImageResizeMode.Adaptive,
            outputManaged: true);
        return ApplyColorRotationFlip(scaled);
    }

    private ImageColorDto BuildColorViewportSource(int cropWidth, int cropHeight)
    {
        using ImageColorDto borrowedSource = CreateBorrowedColorSourceDto();
        return CropColorWithPadding(
            borrowedSource,
            State.CenterX,
            State.CenterY,
            cropWidth,
            cropHeight);
    }

    private ImageDataDto BuildAnalysisImage(AnalysisSampleStage sampleStage, int viewWidth, int viewHeight)
    {
        (int preTransformViewWidth, int preTransformViewHeight) = GetPreTransformViewSize(viewWidth, viewHeight);
        int cropWidth = Math.Max(1, (int)Math.Round(preTransformViewWidth / State.Scale));
        int cropHeight = Math.Max(1, (int)Math.Round(preTransformViewHeight / State.Scale));

        using ImageDataDto cropped = BuildViewportSource(cropWidth, cropHeight);
        using ImageDataDto scaledImageBase = ScaleToViewport(cropped, preTransformViewWidth, preTransformViewHeight);

        if (sampleStage == AnalysisSampleStage.BeforeNormalize)
        {
            using ImageDataDto rotatedScaled = ApplyRotation(scaledImageBase);
            return ApplyFlip(rotatedScaled);
        }

        using ImageDataDto normalizedImage = ApplyNormalize(scaledImageBase);
        using ImageDataDto beforeToneMath = ApplyMathOperations(normalizedImage, MathOperationStage.BeforeTone);
        ApplyBrightnessContrast(beforeToneMath);
        using ImageDataDto afterToneMath = ApplyMathOperations(beforeToneMath, MathOperationStage.AfterTone);
        using ImageDataDto displayGray = ImageDisplayOps.ToDisplayGray8(
            afterToneMath,
            convertType: MemoryConvertType.ToManaged);
        using ImageDataDto rotatedGray = ApplyRotation(displayGray);
        return ApplyFlip(rotatedGray);
    }

    private static Bitmap CreateBitmapFromGray8(ImageDataDto gray8)
    {
        if (gray8.ImageBytes is null)
            throw new InvalidOperationException("Gray8 display image must be managed.");

        int width = gray8.ImageWidth;
        int height = gray8.ImageHeight;
        int stride = checked(width * 4);
        byte[] bgra = new byte[checked(stride * height)];

        byte[] source = gray8.ImageBytes;
        for (int i = 0; i < source.Length; i++)
        {
            byte gray = source[i];
            int di = i * 4;
            bgra[di] = gray;
            bgra[di + 1] = gray;
            bgra[di + 2] = gray;
            bgra[di + 3] = 255;
        }

        return CreateBitmapFromBgraBytes(bgra, width, height, stride);
    }

    private static Bitmap CreateBitmapFromPseudoColor(ImageDataDto gray8, PseudoColorMapType mapType)
    {
        using ImageColorDto pseudoColor = PseudoColorHelper.GrayToPseudoColor(
            gray8,
            mapType,
            outputManaged: true);

        if (pseudoColor.ImageBytes is null)
            throw new InvalidOperationException("Pseudo color image must be managed.");

        int width = pseudoColor.ImageWidth;
        int height = pseudoColor.ImageHeight;
        int stride = checked(width * 4);
        byte[] bgra = new byte[checked(stride * height)];

        byte[] rgb = pseudoColor.ImageBytes;
        for (int di = 0, si = 0; si < rgb.Length; si += 3, di += 4)
        {
            bgra[di] = rgb[si + 2];
            bgra[di + 1] = rgb[si + 1];
            bgra[di + 2] = rgb[si];
            bgra[di + 3] = 255;
        }

        return CreateBitmapFromBgraBytes(bgra, width, height, stride);
    }

    private static Bitmap CreateBitmapFromColor(ImageColorDto color)
    {
        ImageColorDto managedColor = color.ImageBytes is not null ? color : ImageColorDtoHelper.Clone(color, MemoryConvertType.ToManaged, cloneAlpha: true);

        try
        {
            if (managedColor.ImageBytes is null)
                throw new InvalidOperationException("Color display image must be managed.");

            int width = managedColor.ImageWidth;
            int height = managedColor.ImageHeight;
            int stride = checked(width * 4);
            byte[] bgra = new byte[checked(stride * height)];
            byte[] rgb = managedColor.ImageBytes;
            byte[]? alpha = managedColor.AlphaBytes;
            int srcStride = managedColor.StrideBytesPerRow;
            int bytesPerSample = managedColor.ImageDepth / 8;
            int pixelSize = managedColor.ImageChannel * bytesPerSample;

            for (int y = 0; y < height; y++)
            {
                int srcRow = y * srcStride;
                int dstRow = y * stride;
                for (int x = 0; x < width; x++)
                {
                    int si = srcRow + (x * pixelSize);
                    int di = dstRow + (x * 4);
                    byte r = ToDisplayByte(rgb, si, managedColor.ImageDepth, managedColor.RealDepth);
                    byte g = ToDisplayByte(rgb, si + bytesPerSample, managedColor.ImageDepth, managedColor.RealDepth);
                    byte b = ToDisplayByte(rgb, si + (bytesPerSample * 2), managedColor.ImageDepth, managedColor.RealDepth);

                    bgra[di] = b;
                    bgra[di + 1] = g;
                    bgra[di + 2] = r;
                    bgra[di + 3] = alpha is null ? (byte)255 : alpha[(y * width) + x];
                }
            }

            return CreateBitmapFromBgraBytes(bgra, width, height, stride);
        }
        finally
        {
            if (!ReferenceEquals(managedColor, color))
                managedColor.Dispose();
        }
    }

    private static Bitmap CreateBitmapFromBgraBytes(byte[] bgra, int width, int height, int stride)
    {
        fixed (byte* pBgra = bgra)
        {
            return new Bitmap(
                PixelFormat.Bgra8888,
                AlphaFormat.Opaque,
                (IntPtr)pBgra,
                new PixelSize(width, height),
                new Vector(96, 96),
                stride);
        }
    }

    private void ClampCenter()
    {
        if (_imageInfo is null)
            return;

        State.CenterX = Math.Clamp(State.CenterX, 0, Math.Max(0, _imageInfo.imageWidth - 1));
        State.CenterY = Math.Clamp(State.CenterY, 0, Math.Max(0, _imageInfo.imageHeight - 1));
    }

    private void ApplyBrightnessContrast(ImageDataDto image)
    {
        if (Math.Abs(State.Brightness) < 0.0001 && Math.Abs(State.Contrast) < 0.0001)
            return;

        double brightness = ImageToneParameterHelper.MapBrightnessSlider(
            (int)Math.Round(State.Brightness),
            image.ImageDepth,
            image.RealDepth);
        double contrast = ImageToneParameterHelper.MapContrastSlider((int)Math.Round(State.Contrast));

        ImageToneOps.AdjustBrightnessContrastInplace(image, brightness, contrast);
    }

    private ImageColorDto ApplyColorBrightnessContrast(ImageColorDto image)
    {
        if (Math.Abs(State.Brightness) < 0.0001 && Math.Abs(State.Contrast) < 0.0001)
            return ImageColorDtoHelper.Clone(image, MemoryConvertType.ToManaged, cloneAlpha: true);

        double brightness = ImageToneParameterHelper.MapBrightnessSlider(
            (int)Math.Round(State.Brightness),
            image.ImageDepth,
            image.RealDepth);
        double contrast = ImageToneParameterHelper.MapContrastSlider((int)Math.Round(State.Contrast));
        double pivot = GetColorPivot(image);

        return image.ImageDepth switch
        {
            8 => ImageFilterHelper.ApplyFilter(
                image,
                (byte r, byte g, byte b, out byte dr, out byte dg, out byte db) =>
                {
                    dr = ClampToByte((r - pivot) * contrast + pivot + brightness);
                    dg = ClampToByte((g - pivot) * contrast + pivot + brightness);
                    db = ClampToByte((b - pivot) * contrast + pivot + brightness);
                },
                outputManaged: true,
                copyAlpha: true),
            16 => ImageFilterHelper.ApplyFilter(
                image,
                (ushort r, ushort g, ushort b, out ushort dr, out ushort dg, out ushort db) =>
                {
                    dr = ClampToUInt16((r - pivot) * contrast + pivot + brightness);
                    dg = ClampToUInt16((g - pivot) * contrast + pivot + brightness);
                    db = ClampToUInt16((b - pivot) * contrast + pivot + brightness);
                },
                outputManaged: true,
                copyAlpha: true),
            _ => throw new NotSupportedException($"Unsupported color depth: {image.ImageDepth}.")
        };
    }

    private ImageDataDto ApplyNormalize(ImageDataDto image)
    {
        if (!State.Normalize || _loadedImageMinMax is not MinMaxResult minMax || minMax.IsFlat)
            return CloneManaged(image);

        return ImageDataDtoNormalizeHelper.NormalizeKeepRealDepth(
            image,
            minMax.Min,
            minMax.Max,
            MemoryConvertType.ToManaged);
    }

    private ImageDataDto ApplyRotation(ImageDataDto source)
    {
        return State.RotationDegrees switch
        {
            90 => ImageDataDtoTransform.Rotate90CW(source, MemoryConvertType.ToManaged),
            180 => ImageDataDtoTransform.Rotate180(source, MemoryConvertType.ToManaged),
            270 => ImageDataDtoTransform.Rotate90CCW(source, MemoryConvertType.ToManaged),
            _ => CloneManaged(source)
        };
    }

    private ImageDataDto ApplyFlip(ImageDataDto source)
    {
        ImageDataDto current = source;
        ImageDataDto? ownedResult = null;

        if (State.FlipHorizontal)
        {
            ownedResult = ImageDataDtoTransform.FlipHorizontal(current, MemoryConvertType.ToManaged);
            current = ownedResult;
        }

        if (State.FlipVertical)
        {
            ImageDataDto flippedVertical = ImageDataDtoTransform.FlipVertical(current, MemoryConvertType.ToManaged);
            if (ownedResult is not null)
                ownedResult.Dispose();

            ownedResult = flippedVertical;
            current = flippedVertical;
        }

        return ownedResult ?? CloneManaged(source);
    }

    private ImageColorDto ApplyColorRotationFlip(ImageColorDto source)
    {
        ImageColorDto current = State.RotationDegrees switch
        {
            90 => ImageColorDtoTransform.Rotate90(source, outputManaged: true),
            180 => ImageColorDtoTransform.Rotate180(source, outputManaged: true),
            270 => ImageColorDtoTransform.Rotate270(source, outputManaged: true),
            _ => ImageColorDtoHelper.Clone(source, outputManaged: true, cloneAlpha: true)
        };

        if (State.FlipHorizontal)
        {
            ImageColorDto flipped = ImageColorDtoTransform.FlipHorizontal(current, outputManaged: true);
            current.Dispose();
            current = flipped;
        }

        if (State.FlipVertical)
        {
            ImageColorDto flipped = ImageColorDtoTransform.FlipVertical(current, outputManaged: true);
            current.Dispose();
            current = flipped;
        }

        return current;
    }

    private static ImageDataDto ScaleToViewport(ImageDataDto source, int viewWidth, int viewHeight)
    {
        return ImageDataDtoTransform.Resize(
            source,
            viewWidth,
            viewHeight,
            ImageResizeMode.Adaptive,
            outputManaged: true);
    }

    private static ImageDataDto CloneManaged(ImageDataDto source)
    {
        return ImageDataDtoHelper.ToManagedCopy(source);
    }

    private static LineProfileSampleResult SampleLineProfileFromImage(
        ImageDataDto image,
        Point startPoint,
        Point endPoint,
        string valueLabel)
    {
        ImageDataDto managedImage = image.ImageBytes is not null ? image : ImageDataDtoHelper.ToManagedCopy(image);
        try
        {
            if (managedImage.ImageBytes is null)
                throw new InvalidOperationException("Expected managed image data for line profile sampling.");

            double dx = endPoint.X - startPoint.X;
            double dy = endPoint.Y - startPoint.Y;
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy))));
            double lineLength = Math.Sqrt((dx * dx) + (dy * dy));

            double[] distances = new double[steps + 1];
            double[] values = new double[steps + 1];
            byte[] bytes = managedImage.ImageBytes;
            int stride = managedImage.StrideBytesPerRow;
            int bytesPerPixel = managedImage.ImageDepth / 8;

            for (int i = 0; i <= steps; i++)
            {
                double t = steps == 0 ? 0 : (double)i / steps;
                int x = Math.Clamp((int)Math.Round(startPoint.X + (dx * t)), 0, managedImage.ImageWidth - 1);
                int y = Math.Clamp((int)Math.Round(startPoint.Y + (dy * t)), 0, managedImage.ImageHeight - 1);
                int offset = (y * stride) + (x * bytesPerPixel);

                values[i] = managedImage.ImageDepth switch
                {
                    8 => bytes[offset],
                    16 => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2)),
                    _ => throw new NotSupportedException($"Unsupported line profile depth: {managedImage.ImageDepth}.")
                };
                distances[i] = lineLength * t;
            }

            return new LineProfileSampleResult
            {
                Distances = distances,
                Values = values,
                ValueLabel = valueLabel
            };
        }
        finally
        {
            if (!ReferenceEquals(managedImage, image))
                managedImage.Dispose();
        }
    }

    private static LineProfileSampleResult SampleLineProfileFromColorImage(
        ImageColorDto image,
        Point startPoint,
        Point endPoint,
        string valueLabel)
    {
        ImageColorDto managedImage = image.ImageBytes is not null ? image : ImageColorDtoHelper.Clone(image, MemoryConvertType.ToManaged, cloneAlpha: true);
        try
        {
            if (managedImage.ImageBytes is null)
                throw new InvalidOperationException("Expected managed color image data for line profile sampling.");

            double dx = endPoint.X - startPoint.X;
            double dy = endPoint.Y - startPoint.Y;
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy))));
            double lineLength = Math.Sqrt((dx * dx) + (dy * dy));

            double[] distances = new double[steps + 1];
            double[] values = new double[steps + 1];

            for (int i = 0; i <= steps; i++)
            {
                double t = steps == 0 ? 0 : (double)i / steps;
                int x = Math.Clamp((int)Math.Round(startPoint.X + (dx * t)), 0, managedImage.ImageWidth - 1);
                int y = Math.Clamp((int)Math.Round(startPoint.Y + (dy * t)), 0, managedImage.ImageHeight - 1);
                values[i] = ReadColorLuma(managedImage, x, y);
                distances[i] = lineLength * t;
            }

            return new LineProfileSampleResult
            {
                Distances = distances,
                Values = values,
                ValueLabel = valueLabel
            };
        }
        finally
        {
            if (!ReferenceEquals(managedImage, image))
                managedImage.Dispose();
        }
    }

    private void EnsureAnalysisCache(int viewWidth, int viewHeight)
    {
        if (_cachedBeforeNormalizeImage is not null &&
            _cachedBeforePseudoColorImage is not null &&
            _cachedAnalysisWidth == viewWidth &&
            _cachedAnalysisHeight == viewHeight)
        {
            return;
        }

        ImageDataDto beforeNormalize = BuildAnalysisImage(AnalysisSampleStage.BeforeNormalize, viewWidth, viewHeight);
        ImageDataDto beforePseudoColor = BuildAnalysisImage(AnalysisSampleStage.BeforePseudoColor, viewWidth, viewHeight);
        ReplaceAnalysisCache(beforeNormalize, beforePseudoColor, viewWidth, viewHeight);
    }

    private void EnsureColorAnalysisCache(int viewWidth, int viewHeight)
    {
        if (_cachedColorDisplayImage is not null &&
            _cachedAnalysisWidth == viewWidth &&
            _cachedAnalysisHeight == viewHeight)
        {
            return;
        }

        ImageColorDto colorDisplay = BuildColorAnalysisImage(viewWidth, viewHeight);
        ReplaceColorAnalysisCache(colorDisplay, viewWidth, viewHeight);
    }

    private void ReplaceAnalysisCache(ImageDataDto beforeNormalize, ImageDataDto beforePseudoColor, int viewWidth, int viewHeight)
    {
        ClearAnalysisCache();
        _cachedBeforeNormalizeImage = beforeNormalize;
        _cachedBeforePseudoColorImage = beforePseudoColor;
        _cachedAnalysisWidth = viewWidth;
        _cachedAnalysisHeight = viewHeight;
    }

    private void ReplaceColorAnalysisCache(ImageColorDto colorDisplay, int viewWidth, int viewHeight)
    {
        ClearAnalysisCache();
        _cachedColorDisplayImage = colorDisplay;
        _cachedAnalysisWidth = viewWidth;
        _cachedAnalysisHeight = viewHeight;
    }

    private void ClearAnalysisCache()
    {
        _cachedBeforeNormalizeImage?.Dispose();
        _cachedBeforePseudoColorImage?.Dispose();
        _cachedColorDisplayImage?.Dispose();
        _cachedBeforeNormalizeImage = null;
        _cachedBeforePseudoColorImage = null;
        _cachedColorDisplayImage = null;
        _cachedAnalysisWidth = 0;
        _cachedAnalysisHeight = 0;
    }

    private (int Width, int Height) GetCurrentCropSize(int viewWidth, int viewHeight)
    {
        (int preTransformViewWidth, int preTransformViewHeight) = GetPreTransformViewSize(viewWidth, viewHeight);
        return (
            Math.Max(1, (int)Math.Round(preTransformViewWidth / State.Scale)),
            Math.Max(1, (int)Math.Round(preTransformViewHeight / State.Scale)));
    }

    private static string GetValueLabel(AnalysisSampleStage sampleStage)
    {
        return sampleStage == AnalysisSampleStage.BeforeNormalize ? "Gray Value" : "Display Gray";
    }

    private SourcePoint? TryMapDisplayPointToSourcePoint(int displayX, int displayY, int renderWidth, int renderHeight)
    {
        if (_imageInfo is null)
            return null;

        (int preTransformWidth, int preTransformHeight) = GetPreTransformViewSize(renderWidth, renderHeight);
        int cropWidth = Math.Max(1, (int)Math.Round(preTransformWidth / State.Scale));
        int cropHeight = Math.Max(1, (int)Math.Round(preTransformHeight / State.Scale));

        int flippedX = State.FlipHorizontal ? (renderWidth - 1 - displayX) : displayX;
        int flippedY = State.FlipVertical ? (renderHeight - 1 - displayY) : displayY;

        int scaledX;
        int scaledY;
        switch (State.RotationDegrees)
        {
            case 90:
                scaledX = preTransformWidth - 1 - flippedY;
                scaledY = flippedX;
                break;
            case 180:
                scaledX = preTransformWidth - 1 - flippedX;
                scaledY = preTransformHeight - 1 - flippedY;
                break;
            case 270:
                scaledX = flippedY;
                scaledY = preTransformHeight - 1 - flippedX;
                break;
            default:
                scaledX = flippedX;
                scaledY = flippedY;
                break;
        }

        int cropX = MapScaledCoordinateToCropCoordinate(scaledX, preTransformWidth, cropWidth);
        int cropY = MapScaledCoordinateToCropCoordinate(scaledY, preTransformHeight, cropHeight);
        int sourceX = State.CenterX - (cropWidth / 2) + cropX;
        int sourceY = State.CenterY - (cropHeight / 2) + cropY;

        if (sourceX < 0 || sourceY < 0 || sourceX >= _imageInfo.imageWidth || sourceY >= _imageInfo.imageHeight)
            return null;

        return new SourcePoint(sourceX, sourceY);
    }

    private static int MapScaledCoordinateToCropCoordinate(int scaledCoordinate, int scaledLength, int cropLength)
    {
        if (scaledLength <= 1 || cropLength <= 1)
            return 0;

        double normalized = (scaledCoordinate + 0.5) / scaledLength;
        int cropCoordinate = (int)Math.Floor(normalized * cropLength);
        return Math.Clamp(cropCoordinate, 0, cropLength - 1);
    }

    private static RoiStatisticsResult AnalyzeRoi(ImageDataDto image, RectInt roi, string valueLabel)
    {
        ImageDataDto managedImage = image.ImageBytes is not null ? image : ImageDataDtoHelper.ToManagedCopy(image);
        try
        {
            if (managedImage.ImageBytes is null)
                throw new InvalidOperationException("Expected managed image data for ROI analysis.");

            long pixelCount = (long)roi.Width * roi.Height;
            long min = long.MaxValue;
            long max = long.MinValue;
            double sum = 0;
            double sumSquares = 0;

            for (int y = roi.Y; y < roi.Bottom; y++)
            {
                for (int x = roi.X; x < roi.Right; x++)
                {
                    int value = ReadPixelValue(managedImage, x, y);
                    if (value < min)
                        min = value;
                    if (value > max)
                        max = value;

                    sum += value;
                    sumSquares += (double)value * value;
                }
            }

            double mean = pixelCount == 0 ? 0 : sum / pixelCount;
            double variance = pixelCount == 0 ? 0 : Math.Max(0, (sumSquares / pixelCount) - (mean * mean));

            return new RoiStatisticsResult
            {
                X = roi.X,
                Y = roi.Y,
                Width = roi.Width,
                Height = roi.Height,
                PixelCount = pixelCount,
                Min = pixelCount == 0 ? 0 : (int)min,
                Max = pixelCount == 0 ? 0 : (int)max,
                Mean = mean,
                StdDev = Math.Sqrt(variance),
                Sum = sum,
                ValueLabel = valueLabel
            };
        }
        finally
        {
            if (!ReferenceEquals(managedImage, image))
                managedImage.Dispose();
        }
    }

    private static HistogramResult BuildHistogram(ImageDataDto image, RectInt roi, string valueLabel)
    {
        ImageDataDto managedImage = image.ImageBytes is not null ? image : ImageDataDtoHelper.ToManagedCopy(image);
        try
        {
            if (managedImage.ImageBytes is null)
                throw new InvalidOperationException("Expected managed image data for histogram.");

            long pixelCount = (long)roi.Width * roi.Height;
            if (pixelCount == 0)
            {
                return new HistogramResult
                {
                    ValueLabel = valueLabel,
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
                    int value = ReadPixelValue(managedImage, x, y);
                    if (value < min)
                        min = value;
                    if (value > max)
                        max = value;
                }
            }

            int binCount = Math.Clamp(max - min + 1, 1, 256);
            double[] counts = new double[binCount];
            double[] centers = new double[binCount];
            double range = Math.Max(1, max - min + 1);

            for (int i = 0; i < binCount; i++)
            {
                centers[i] = min + ((i + 0.5) * range / binCount);
            }

            for (int y = roi.Y; y < roi.Bottom; y++)
            {
                for (int x = roi.X; x < roi.Right; x++)
                {
                    int value = ReadPixelValue(managedImage, x, y);
                    int index = (int)(((value - min) * (double)binCount) / range);
                    if (index >= binCount)
                        index = binCount - 1;
                    counts[index]++;
                }
            }

            return new HistogramResult
            {
                ValueLabel = valueLabel,
                BinCenters = centers,
                Counts = counts,
                Min = min,
                Max = max,
                PixelCount = pixelCount
            };
        }
        finally
        {
            if (!ReferenceEquals(managedImage, image))
                managedImage.Dispose();
        }
    }

    private static RoiStatisticsResult AnalyzeColorRoi(ImageColorDto image, RectInt roi, string valueLabel)
    {
        ImageColorDto managedImage = image.ImageBytes is not null ? image : ImageColorDtoHelper.Clone(image, MemoryConvertType.ToManaged, cloneAlpha: true);
        try
        {
            if (managedImage.ImageBytes is null)
                throw new InvalidOperationException("Expected managed color image data for ROI analysis.");

            long pixelCount = (long)roi.Width * roi.Height;
            int min = int.MaxValue;
            int max = int.MinValue;
            double sum = 0;
            double sumSquares = 0;

            for (int y = roi.Y; y < roi.Bottom; y++)
            {
                for (int x = roi.X; x < roi.Right; x++)
                {
                    int value = ReadColorLuma(managedImage, x, y);
                    min = Math.Min(min, value);
                    max = Math.Max(max, value);
                    sum += value;
                    sumSquares += (double)value * value;
                }
            }

            double mean = pixelCount == 0 ? 0 : sum / pixelCount;
            double variance = pixelCount == 0 ? 0 : Math.Max(0, (sumSquares / pixelCount) - (mean * mean));

            return new RoiStatisticsResult
            {
                X = roi.X,
                Y = roi.Y,
                Width = roi.Width,
                Height = roi.Height,
                PixelCount = pixelCount,
                Min = pixelCount == 0 ? 0 : min,
                Max = pixelCount == 0 ? 0 : max,
                Mean = mean,
                StdDev = Math.Sqrt(variance),
                Sum = sum,
                ValueLabel = valueLabel
            };
        }
        finally
        {
            if (!ReferenceEquals(managedImage, image))
                managedImage.Dispose();
        }
    }

    private static HistogramResult BuildColorHistogram(ImageColorDto image, RectInt roi, string valueLabel)
    {
        ImageColorDto managedImage = image.ImageBytes is not null ? image : ImageColorDtoHelper.Clone(image, MemoryConvertType.ToManaged, cloneAlpha: true);
        try
        {
            if (managedImage.ImageBytes is null)
                throw new InvalidOperationException("Expected managed color image data for histogram.");

            long pixelCount = (long)roi.Width * roi.Height;
            if (pixelCount == 0)
            {
                return new HistogramResult
                {
                    ValueLabel = valueLabel,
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
                    int value = ReadColorLuma(managedImage, x, y);
                    min = Math.Min(min, value);
                    max = Math.Max(max, value);
                }
            }

            int binCount = Math.Clamp(max - min + 1, 1, 256);
            double[] counts = new double[binCount];
            double[] centers = new double[binCount];
            double range = Math.Max(1, max - min + 1);

            for (int i = 0; i < binCount; i++)
            {
                centers[i] = min + ((i + 0.5) * range / binCount);
            }

            for (int y = roi.Y; y < roi.Bottom; y++)
            {
                for (int x = roi.X; x < roi.Right; x++)
                {
                    int value = ReadColorLuma(managedImage, x, y);
                    int index = (int)(((value - min) * (double)binCount) / range);
                    counts[Math.Min(index, binCount - 1)]++;
                }
            }

            return new HistogramResult
            {
                ValueLabel = valueLabel,
                BinCenters = centers,
                Counts = counts,
                Min = min,
                Max = max,
                PixelCount = pixelCount
            };
        }
        finally
        {
            if (!ReferenceEquals(managedImage, image))
                managedImage.Dispose();
        }
    }

    private static RectInt CreateRoiRect(Point startPoint, Point endPoint, int overscanPixels, int imageWidth, int imageHeight)
    {
        int x0 = Math.Clamp((int)Math.Floor(Math.Min(startPoint.X, endPoint.X)) + overscanPixels, 0, imageWidth - 1);
        int y0 = Math.Clamp((int)Math.Floor(Math.Min(startPoint.Y, endPoint.Y)) + overscanPixels, 0, imageHeight - 1);
        int x1 = Math.Clamp((int)Math.Ceiling(Math.Max(startPoint.X, endPoint.X)) + overscanPixels, 0, imageWidth);
        int y1 = Math.Clamp((int)Math.Ceiling(Math.Max(startPoint.Y, endPoint.Y)) + overscanPixels, 0, imageHeight);

        return new RectInt(
            x0,
            y0,
            Math.Max(1, x1 - x0),
            Math.Max(1, y1 - y0));
    }

    private static int ReadPixelValue(ImageDataDto image, int x, int y)
    {
        if (image.ImageBytes is null)
            throw new InvalidOperationException("Expected managed image data.");

        int bytesPerPixel = image.ImageDepth / 8;
        int offset = (y * image.StrideBytesPerRow) + (x * bytesPerPixel);
        return image.ImageDepth switch
        {
            8 => image.ImageBytes[offset],
            16 => BinaryPrimitives.ReadUInt16LittleEndian(image.ImageBytes.AsSpan(offset, 2)),
            _ => throw new NotSupportedException($"Unsupported depth: {image.ImageDepth}.")
        };
    }

    private static int ReadPixelValueAny(ImageDataDto image, int x, int y)
    {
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

    private static int ReadColorLuma(ImageColorDto image, int x, int y)
    {
        ColorPixel pixel = ReadColorPixel(image, x, y);
        return (int)Math.Round((pixel.R * 0.299) + (pixel.G * 0.587) + (pixel.B * 0.114));
    }

    private static ColorPixel ReadColorPixel(ImageColorDto image, int x, int y)
    {
        if (image.ImageBytes is null)
            throw new InvalidOperationException("Expected managed color image data.");

        int bytesPerSample = image.ImageDepth / 8;
        int offset = (y * image.StrideBytesPerRow) + (x * image.ImageChannel * bytesPerSample);
        byte[] data = image.ImageBytes;

        int r = ReadColorComponent(data, offset, image.ImageDepth, image.RealDepth);
        int g = ReadColorComponent(data, offset + bytesPerSample, image.ImageDepth, image.RealDepth);
        int b = ReadColorComponent(data, offset + (bytesPerSample * 2), image.ImageDepth, image.RealDepth);
        return new ColorPixel(r, g, b);
    }

    private static ColorPixel ReadColorPixelAny(ImageColorDto image, int x, int y)
    {
        ImageColorDto managedImage = image.ImageBytes is not null ? image : ImageColorDtoHelper.Clone(image, MemoryConvertType.ToManaged, cloneAlpha: true);
        try
        {
            return ReadColorPixel(managedImage, x, y);
        }
        finally
        {
            if (!ReferenceEquals(managedImage, image))
                managedImage.Dispose();
        }
    }

    private readonly record struct ColorPixel(int R, int G, int B);

    private readonly record struct RectInt(int X, int Y, int Width, int Height)
    {
        public int Right => X + Width;

        public int Bottom => Y + Height;
    }

    private readonly record struct SourcePoint(int X, int Y);

    private static string WriteDebugPng(
        byte[] pngBytes,
        int viewWidth,
        int viewHeight,
        int cropWidth,
        int cropHeight,
        string mode)
    {
        string debugDirectory = Path.Combine(AppContext.BaseDirectory, "debug-png");
        Directory.CreateDirectory(debugDirectory);

        string fileName =
            $"{DateTime.Now:yyyyMMdd_HHmmss_fff}_{mode}_{viewWidth}x{viewHeight}_crop_{cropWidth}x{cropHeight}.png";
        string filePath = Path.Combine(debugDirectory, fileName);
        File.WriteAllBytes(filePath, pngBytes);
        return filePath;
    }

    private void ReleaseMemory()
    {
        ClearAnalysisCache();

        if (_memoryInfo is not null && _memoryInfo.Point != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_memoryInfo.Point);
        }

        _decodedImage?.Dispose();
        _decodedColorImage?.Dispose();

        _memoryInfo = null;
        _decodedImage = null;
        _decodedColorImage = null;
        _imageInfo = null;
        _loadedImageMinMax = null;
        CurrentFilePath = string.Empty;
    }

    private ImageDataDto CreateBorrowedSourceDto()
    {
        if (_imageInfo is null)
            throw new InvalidOperationException("Image metadata is not loaded.");

        if (_decodedImage is not null)
        {
            return ImageDataDtoFactory.FromUnmanaged(
                _decodedImage.Image,
                _decodedImage.ImageWidth,
                _decodedImage.ImageHeight,
                _decodedImage.ImageDepth,
                _decodedImage.ImageChannel,
                _decodedImage.Alpha,
                strideBytesPerRow: _decodedImage.StrideBytesPerRow,
                realDepth: _decodedImage.RealDepth,
                owned: false);
        }

        if (_memoryInfo is not null)
        {
            return ImageDataDtoFactory.FromUnmanaged(
                _memoryInfo.Point,
                _imageInfo.imageWidth,
                _imageInfo.imageHeight,
                _imageInfo.imageDepth,
                1,
                strideBytesPerRow: _imageInfo.imageWidth * (_imageInfo.imageDepth / 8),
                realDepth: _imageInfo.realDepth,
                owned: false);
        }

        throw new InvalidOperationException("Image source is not loaded.");
    }

    private ImageColorDto CreateBorrowedColorSourceDto()
    {
        if (_decodedColorImage is null)
            throw new InvalidOperationException("Color image source is not loaded.");

        return ImageColorDtoFactory.FromUnmanaged(
            _decodedColorImage.Image,
            _decodedColorImage.ImageWidth,
            _decodedColorImage.ImageHeight,
            _decodedColorImage.ImageDepth,
            _decodedColorImage.ImageChannel,
            _decodedColorImage.ColorSpace,
            _decodedColorImage.StorageLayout,
            _decodedColorImage.RgbOrder,
            _decodedColorImage.AlphaMode,
            _decodedColorImage.Alpha,
            strideBytesPerRow: _decodedColorImage.StrideBytesPerRow,
            realDepth: _decodedColorImage.RealDepth,
            owned: false);
    }

    private static ImageColorDto CropColorWithPadding(ImageColorDto source, int centerX, int centerY, int cropWidth, int cropHeight)
    {
        int pixelSize = source.ImageChannel * (source.ImageDepth / 8);
        int stride = source.StrideBytesPerRow > 0 ? source.StrideBytesPerRow : source.ImageWidth * pixelSize;
        IntPtr croppedImage;
        IntPtr croppedAlpha = IntPtr.Zero;

        if (source.HasUnmanagedImage)
        {
            croppedImage = (IntPtr)ImageHelper.CropRegionWithPadding(
                source.Image.ToPointer(),
                source.ImageWidth,
                source.ImageHeight,
                centerX,
                centerY,
                cropWidth,
                cropHeight,
                pixelSize,
                stride);
        }
        else
        {
            fixed (byte* pImage = source.ImageBytes!)
            {
                croppedImage = (IntPtr)ImageHelper.CropRegionWithPadding(
                    pImage,
                    source.ImageWidth,
                    source.ImageHeight,
                    centerX,
                    centerY,
                    cropWidth,
                    cropHeight,
                    pixelSize,
                    stride);
            }
        }

        if (source.HasAnyAlpha)
        {
            int alphaStride = source.GetAlphaStrideBytesPerRow();
            if (source.HasUnmanagedAlpha)
            {
                croppedAlpha = (IntPtr)ImageHelper.CropRegionWithPadding(
                    source.Alpha.ToPointer(),
                    source.ImageWidth,
                    source.ImageHeight,
                    centerX,
                    centerY,
                    cropWidth,
                    cropHeight,
                    1,
                    alphaStride);
            }
            else
            {
                fixed (byte* pAlpha = source.AlphaBytes!)
                {
                    croppedAlpha = (IntPtr)ImageHelper.CropRegionWithPadding(
                        pAlpha,
                        source.ImageWidth,
                        source.ImageHeight,
                        centerX,
                        centerY,
                        cropWidth,
                        cropHeight,
                        1,
                        alphaStride);
                }
            }
        }

        return ImageColorDtoFactory.FromUnmanaged(
            croppedImage,
            cropWidth,
            cropHeight,
            source.ImageDepth,
            source.ImageChannel,
            source.ColorSpace,
            source.StorageLayout,
            source.RgbOrder,
            source.AlphaMode,
            alpha: croppedAlpha,
            strideBytesPerRow: cropWidth * pixelSize,
            realDepth: source.RealDepth,
            owned: true);
    }

    private static ImageColorDto DecodeColorTiff(Stream stream)
    {
        using SixLabors.ImageSharp.Image<Rgba32> image = SixLabors.ImageSharp.Image.Load<Rgba32>(stream);
        Rgba32[] pixels = new Rgba32[checked(image.Width * image.Height)];
        image.CopyPixelDataTo(pixels);

        int rgbStride = image.Width * 3;
        int alphaStride = image.Width;
        byte[] rgbBytes = new byte[checked(rgbStride * image.Height)];
        byte[] alphaBytes = new byte[checked(alphaStride * image.Height)];

        for (int i = 0; i < pixels.Length; i++)
        {
            int rgbIndex = i * 3;
            rgbBytes[rgbIndex] = pixels[i].R;
            rgbBytes[rgbIndex + 1] = pixels[i].G;
            rgbBytes[rgbIndex + 2] = pixels[i].B;
            alphaBytes[i] = pixels[i].A;
        }

        IntPtr rgb = (IntPtr)NativeMemory.Alloc((nuint)rgbBytes.Length);
        IntPtr alpha = (IntPtr)NativeMemory.Alloc((nuint)alphaBytes.Length);

        fixed (byte* pRgbSrc = rgbBytes)
        fixed (byte* pAlphaSrc = alphaBytes)
        {
            Buffer.MemoryCopy(pRgbSrc, rgb.ToPointer(), rgbBytes.Length, rgbBytes.Length);
            Buffer.MemoryCopy(pAlphaSrc, alpha.ToPointer(), alphaBytes.Length, alphaBytes.Length);
        }

        return ImageColorDtoFactory.FromUnmanaged(
            rgb,
            image.Width,
            image.Height,
            8,
            3,
            ImageColorSpace.RGB,
            ImageStorageLayout.Interleaved,
            ImageRgbOrder.RGB,
            ImageAlphaMode.SeparatePlane8Bit,
            alpha: alpha,
            strideBytesPerRow: rgbStride,
            realDepth: 8,
            owned: true);
    }

    private static ImageColorDto DecodeColorJpeg(Stream stream)
    {
        using SixLabors.ImageSharp.Image<Rgb24> image = SixLabors.ImageSharp.Image.Load<Rgb24>(stream);
        Rgb24[] pixels = new Rgb24[checked(image.Width * image.Height)];
        image.CopyPixelDataTo(pixels);

        int rgbStride = image.Width * 3;
        byte[] rgbBytes = new byte[checked(rgbStride * image.Height)];

        for (int i = 0; i < pixels.Length; i++)
        {
            int rgbIndex = i * 3;
            rgbBytes[rgbIndex] = pixels[i].R;
            rgbBytes[rgbIndex + 1] = pixels[i].G;
            rgbBytes[rgbIndex + 2] = pixels[i].B;
        }

        IntPtr rgb = (IntPtr)NativeMemory.Alloc((nuint)rgbBytes.Length);
        fixed (byte* pRgbSrc = rgbBytes)
        {
            Buffer.MemoryCopy(pRgbSrc, rgb.ToPointer(), rgbBytes.Length, rgbBytes.Length);
        }

        return ImageColorDtoFactory.FromUnmanaged(
            rgb,
            image.Width,
            image.Height,
            8,
            3,
            ImageColorSpace.RGB,
            ImageStorageLayout.Interleaved,
            ImageRgbOrder.RGB,
            ImageAlphaMode.None,
            strideBytesPerRow: rgbStride,
            realDepth: 8,
            owned: true);
    }

    private static double GetColorPivot(ImageColorDto image)
    {
        if (image.RealDepth >= 1 && image.RealDepth <= 16)
            return ((1 << image.RealDepth) - 1) / 2.0;

        return image.ImageDepth == 16 ? 65535.0 / 2.0 : 255.0 / 2.0;
    }

    private static byte ClampToByte(double value) => (byte)Math.Clamp((int)Math.Round(value), 0, 255);

    private static ushort ClampToUInt16(double value) => (ushort)Math.Clamp((int)Math.Round(value), 0, ushort.MaxValue);

    private static byte ToDisplayByte(byte[] source, int offset, int imageDepth, int realDepth)
    {
        int component = ReadColorComponent(source, offset, imageDepth, realDepth);
        return (byte)Math.Clamp(component, 0, 255);
    }

    private static int ReadColorComponent(byte[] source, int offset, int imageDepth, int realDepth)
    {
        if (imageDepth == 8)
            return source[offset];

        int value = BinaryPrimitives.ReadUInt16LittleEndian(source.AsSpan(offset, 2));
        int effectiveDepth = realDepth > 0 ? realDepth : imageDepth;
        int max = Math.Max(1, (1 << Math.Min(effectiveDepth, 16)) - 1);
        return (int)Math.Round(value * 255.0 / max);
    }

    private static MinMaxResult FindMinMax(IntPtr imagePointer, ImageInfo imageInfo)
    {
        return ImageStatisticsHelper.FindMinMax(
            imagePointer,
            imageInfo.imageWidth,
            imageInfo.imageHeight,
            imageInfo.imageDepth / 8,
            imageInfo.imageWidth * (imageInfo.imageDepth / 8));
    }

    private static double RequireParameter(double? parameter, MathOperationType operation)
    {
        if (parameter is null)
            throw new InvalidOperationException($"Operation {operation} requires a numeric parameter.");

        return parameter.Value;
    }

    private ImageDataDto ApplyMathOperations(ImageDataDto image, MathOperationStage stage)
    {
        List<MathOperationEntry> operations = State.MathOperations
            .Where(operation => operation.Stage == stage)
            .ToList();

        if (operations.Count == 0)
            return CloneSameMemory(image);

        ImageDataDto current = CloneSameMemory(image);

        try
        {
            foreach (MathOperationEntry operation in operations)
            {
                ImageDataDto next = operation.Type switch
                {
                    MathOperationType.Add => ImageScalarMathOps.AddScalar(current, RequireParameter(operation.Parameter, operation.Type)),
                    MathOperationType.Subtract => ImageScalarMathOps.SubtractScalar(current, RequireParameter(operation.Parameter, operation.Type)),
                    MathOperationType.Multiply => ImageScalarMathOps.MultiplyScalar(current, RequireParameter(operation.Parameter, operation.Type)),
                    MathOperationType.Divide => ImagePointMathOps.DivideScalar(current, RequireParameter(operation.Parameter, operation.Type)),
                    MathOperationType.Log => ImagePointMathOps.Log(current),
                    MathOperationType.Exp => ImagePointMathOps.Exp(current),
                    MathOperationType.Gamma => ImagePointMathOps.Gamma(current, RequireParameter(operation.Parameter, operation.Type)),
                    _ => throw new NotSupportedException($"Unsupported math operation: {operation.Type}")
                };

                current.Dispose();
                current = next;
            }

            return current;
        }
        catch
        {
            current.Dispose();
            throw;
        }
    }

    private ImageDataDto CloneSameMemory(ImageDataDto source)
    {
        return ImageDataDtoHelper.Clone(source, MemoryConvertType.AsSame);
    }

    private static string DescribeMathOperation(MathOperationEntry operation)
    {
        string parameterText = operation.Parameter is null ? string.Empty : $" {operation.Parameter:G}";
        string stageText = operation.Stage == MathOperationStage.AfterTone ? " @AfterTone" : string.Empty;
        return $"{operation.Type}{parameterText}{stageText}";
    }

    private (int Width, int Height) GetPreTransformViewSize(int viewWidth, int viewHeight)
    {
        return State.RotationDegrees is 90 or 270
            ? (viewHeight, viewWidth)
            : (viewWidth, viewHeight);
    }

    private (double X, double Y) MapDisplayDeltaToImageDelta(double deltaPixelsX, double deltaPixelsY)
    {
        double mappedX = State.FlipHorizontal ? -deltaPixelsX : deltaPixelsX;
        double mappedY = State.FlipVertical ? -deltaPixelsY : deltaPixelsY;

        return State.RotationDegrees switch
        {
            90 => (-mappedY, mappedX),
            180 => (-mappedX, -mappedY),
            270 => (mappedY, -mappedX),
            _ => (mappedX, mappedY)
        };
    }
}
