# TiffDecoder

`TiffDecoder` is a grayscale TIFF decoder with a two-stage strategy:

1. try a native pure-C# decoder for common TIFF layouts
2. if the native path hits an unsupported or invalid case, fall back to `ImageSharp`

The goal is to cover the common grayscale TIFF cases without depending on `ImageSharp` for every file, while still keeping a compatibility fallback for more complex variants.

## Native Decoder Scope

The native decoder currently supports these cases:

- classic TIFF only
- byte order:
  - little-endian (`II`)
  - big-endian (`MM`)
- grayscale only:
  - `SamplesPerPixel = 1`
- bit depth:
  - `BitsPerSample = 8`
  - `BitsPerSample = 16`
- photometric interpretation:
  - `BlackIsZero`
  - `WhiteIsZero`
- planar layout:
  - `PlanarConfiguration = Chunky`
- strip layout:
  - single-strip TIFF
  - multi-strip TIFF
- compression:
  - `None`
  - `PackBits`
  - `AdobeDeflate` (`Compression = 8`)
  - `Deflate` (`Compression = 32946`)
- predictor:
  - `None`
  - `Horizontal` (`Predictor = 2`)

Native decode output is an unmanaged `ImageDataDto` with:

- `ImageChannel = 1`
- `ImageDepth = 8` or `16`
- `RealDepth = ImageDepth`

## Native Decode Flow

The native path does this:

1. read TIFF header and byte order
2. read the first IFD
3. parse required grayscale tags
4. read strip offsets and strip byte counts
5. decode each strip according to compression
6. apply horizontal predictor reversal when required
7. apply `WhiteIsZero` inversion when required
8. convert big-endian 16-bit samples to little-endian host order
9. assemble final grayscale buffer into `ImageDataDto`

## When It Falls Back To ImageSharp

If the native decoder throws `NotSupportedException` or `InvalidDataException`, `TiffDecoder` resets the stream position and tries `ImageSharp`.

Typical fallback cases include:

- unsupported TIFF variant:
  - BigTIFF
  - tiled TIFF
  - unsupported field types needed by a file
- unsupported image model:
  - RGB / RGBA / palette TIFF
  - `SamplesPerPixel != 1`
- unsupported bit depth:
  - anything other than `8` or `16`
- unsupported planar layout:
  - `PlanarConfiguration != Chunky`
- unsupported photometric interpretation:
  - anything other than `BlackIsZero` or `WhiteIsZero`
- unsupported compression:
  - for example LZW, CCITT, JPEG-in-TIFF, etc.
- unsupported predictor:
  - anything other than `1` or `2`
- invalid strip metadata:
  - missing strip tags
  - inconsistent strip counts
  - strip ranges outside the file
- malformed compressed strip payload

## When It Still Fails

If the native decoder fails and `ImageSharp` also cannot decode the file, `TiffDecoder` throws a final `InvalidOperationException` that includes both failure reasons:

- native decode error
- `ImageSharp` fallback error

This is intentional so callers can see whether the file was:

- outside the native support scope
- malformed
- unsupported even by the fallback path

## Current Limits

The native path does not currently support:

- BigTIFF
- tiled TIFF
- multi-channel TIFF
- palette/color TIFF
- LZW compression
- CCITT fax compression
- JPEG compression inside TIFF
- floating-point TIFF sample formats
- non-standard sample packing beyond the current `8/16-bit grayscale` path
- multiple IFD/frame selection logic beyond the first image

These files may still work if `ImageSharp` supports them.

## Design Intent

The decoder is intentionally biased toward:

- fast support for common grayscale scientific / industrial TIFF files
- predictable behavior for the supported path
- explicit fallback instead of partial silent decoding
- preserving `ImageSharp` as a compatibility escape hatch
