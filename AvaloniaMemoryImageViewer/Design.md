# AvaloniaMemoryImageViewer Design

## Goal

`AvaloniaMemoryImageViewer` is the cross-platform grayscale image viewer in `ImageViewerDemos`.

The current goal is to keep a stable viewer core:

- open `RAW + sibling JSON`
- open grayscale `PNG`
- open grayscale `TIFF`
- display single-channel grayscale images
- support pseudo color when needed
- support viewport interaction and display transforms
- leave room for later `Window/Level`, histogram, ROI, and measurement features

## Project Layout

- `AvaloniaMemoryImageViewer`: UI, menu actions, viewer state, render orchestration, Avalonia bitmap output
- `Common`: DTOs, crop, resize, brightness/contrast, pseudo color, rotate/flip, analysis helpers

## Current User Features

- open `.raw`, `.png`, `.tif`, `.tiff`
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

## Display Pipeline

The grayscale display pipeline is:

1. extract/crop viewport source
2. scale
3. normalize when enabled
4. brightness / contrast
5. convert to 8-bit display gray
6. rotate
7. flip
8. pseudo color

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

Logged events include startup, unhandled exceptions, task exceptions, binding failures, RAW open failures, render failures, and optional debug PNG output.
