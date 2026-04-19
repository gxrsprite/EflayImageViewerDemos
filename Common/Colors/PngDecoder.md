# 这版解码出来的格式说明
### 1）Gray PNG

输出：
```csharp
ImageDataDto
{
    ImageChannel = 1,
    ImageDepth = 8 或 16,
    Image = 灰度平面,
    Alpha = IntPtr.Zero
}
```
### 2）Gray+Alpha PNG

输出：
```csharp
ImageDataDto
{
    ImageChannel = 1,
    Image = 灰度平面,
    Alpha = 独立8bit alpha平面
}
```

注意：
如果 PNG 是 GrayAlpha16
我这里把 Gray 保留 16bit
Alpha16 压成 Alpha8
压法是取高字节
这和你之前的 DTO 设计是一致的。

### 3）RGB PNG

输出：
```csharp
ImageColorDto
{
    ColorSpace = RGB,
    StorageLayout = Interleaved,
    RgbOrder = RGB,
    ImageChannel = 3,
    Image = RGBRGBRGB...
}
```

### 4）RGBA PNG

输出：
```csharp
ImageColorDto
{
    ColorSpace = RGB,
    StorageLayout = Interleaved,
    RgbOrder = RGB,
    ImageChannel = 3,
    Image = RGBRGBRGB...,
    Alpha = 单独8bit Alpha平面
}
```

如果输入是 RGBA16：
RGB 保持 16bit
Alpha16 压成 Alpha8

# 解码能力
能解码PseudoColorHelper产生的ImageColorDto通过PngEncoder编码的Png
兼容一定第三方编码的Png