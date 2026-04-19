//// 1. InRange：保留 [100, 200] 范围内的像素，输出掩码
//using Ruifei.ImageDtoOps;

//ImageDataDto mask = ImageRangeOps.InRange(src, 100, 200);

//// 2. 原地 InRange
//ImageRangeOps.InRangeInplace(src, 100, 200);

//// 3. 位与
//ImageDataDto andResult = ImageBitwiseOps.And(src1, src2);

//// 4. 原地位或
//ImageBitwiseOps.OrInplace(src1, src2);

//// 5. 位非
//ImageDataDto notResult = ImageBitwiseOps.Not(src);


//// Threshold
//var th1 = ImageThresholdOps.Threshold(src, 127, 255, ThresholdType.Binary);
//ImageThresholdOps.ThresholdInplace(src, 127, 255, ThresholdType.ToZero);

//// Binary
//var bin = ImageBinaryOps.Binarize(src, 100, 0, 255);
//ImageBinaryOps.BinarizeInplace(src, 2000, 0, 65535);

//// Compare
//var cmpEq = ImageCompareOps.Compare(src1, src2, CompareType.Equal);
//var cmpGt = ImageCompareOps.Compare(src1, src2, CompareType.Greater);
//ImageCompareOps.CompareInplace(src1, src2, CompareType.NotEqual);

//// Stat
//var (min, max) = ImageStatOps.MinMax(src);
//var (min2, max2, minX, minY, maxX, maxY) = ImageStatOps.MinMaxLoc(src);
//double mean = ImageStatOps.Mean(src);


////AdjustBrightnessContrast 8bit
//int brightnessSlider = 20;
//int contrastSlider = 35;

//double brightness = ImageToneParameterHelper.MapBrightnessSlider(
//    brightnessSlider,
//    src.ImageDepth,
//    src.RealDepth);

//double contrast = ImageToneParameterHelper.MapContrastSlider(contrastSlider);

//var result = ImageToneOps.AdjustBrightnessContrast(src, brightness, contrast);

//// Display auto range -> Gray8
//var display8 = ImageDisplayOps.ToDisplayGray8(src);

//// Display custom range -> Gray8
//var display8Custom = ImageDisplayOps.ToDisplayGray8(src, minValue: 100, maxValue: 2000);

//// Window / Level -> Gray8
//var wl = ImageWindowLevelOps.Apply(src, windowCenter: 2048, windowWidth: 1024);

//// Window / Level inplace on 8bit Gray8 image
//ImageWindowLevelOps.ApplyInplace(display8, windowCenter: 128, windowWidth: 64);

////AdjustBrightnessContrast 16bit
//int brightnessSlider = -15;
//int contrastSlider = 40;

//double brightness = ImageToneParameterHelper.MapBrightnessSlider(
//    brightnessSlider,
//    src.ImageDepth,
//    src.RealDepth);

//double contrast = ImageToneParameterHelper.MapContrastSlider(contrastSlider);

//var result = ImageToneOps.AdjustBrightnessContrast(src, brightness, contrast);
