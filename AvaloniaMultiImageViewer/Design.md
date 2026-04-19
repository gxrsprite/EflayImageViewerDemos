# AvaloniaMultiImageViewer Design

## Goal

`AvaloniaMultiImageViewer` is the multi-window Avalonia grayscale image viewer in `ImageViewerDemos`.

The current goal is to keep a stable viewer core:

- open `RAW + sibling JSON`
- open grayscale `PNG`
- open grayscale `TIFF`
- display single-channel grayscale images
- support pseudo color when needed
- support viewport interaction and display transforms
- support per-window math operations
- leave room for later `Window/Level`, histogram, ROI, and measurement features

## Project Layout

- `AvaloniaMultiImageViewer`: UI, document windows, workspace management, viewer state, render orchestration, Avalonia bitmap output
- `Common`: DTOs, crop, resize, brightness/contrast, pseudo color, rotate/flip, analysis helpers

## Current User Features

- open one or more `.raw`, `.png`, `.tif`, `.tiff` files
- `.raw` auto-loads sibling `.json`
- `.png` is decoded through `PngDecoder`
- `.tif/.tiff` is decoded through the grayscale `TiffDecoder`
- mouse wheel zoom
- left-drag pan
- reset view
- brightness / contrast
- normalize
- pseudo color on/off and color map selection
- rotate left / right
- flip horizontal / vertical
- line profile, ROI statistics, histogram, and pixel inspector
- before-tone and after-tone math operations

## Display Pipeline

The grayscale display pipeline is:

1. extract/crop viewport source
2. scale
3. normalize when enabled
4. before-tone math operations
5. brightness / contrast
6. after-tone math operations
7. convert to 8-bit display gray
8. rotate
9. flip
10. pseudo color

## Common Operators Reused

- `ImageDataDtoCropHelper`
- `ImageDisplayOps.ToDisplayGray8(...)`
- `ImageToneOps.AdjustBrightnessContrastInplace(...)`
- `ImageDataDtoTransform.Resize(...)`
- `ImageDataDtoTransform.Rotate90CW(...)`
- `ImageDataDtoTransform.Rotate90CCW(...)`
- `ImageDataDtoTransform.Rotate180(...)`
- `ImageDataDtoTransform.FlipHorizontal(...)`
- `ImageDataDtoTransform.FlipVertical(...)`
- `PseudoColorHelper.GrayToPseudoColor(...)`

## Avalonia Bitmap Output

The UI display converts the final grayscale or pseudo-color output into `BGRA8888` and constructs Avalonia bitmaps directly with `Bitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque, ...)`.

## Logging

Logging uses `Serilog`.

Logged events include startup, unhandled exceptions, task exceptions, binding failures, RAW open failures, render failures, workspace changes, and optional debug PNG output.
