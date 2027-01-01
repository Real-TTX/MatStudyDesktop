namespace MatStudyDesktop.Tests;

/// <summary>Photos nobody has taken: a worksheet with lines, a little different for every number.</summary>
internal static class TestPictures
{
    public static byte[] Make(long number, int width = 900, int height = 1200)
    {
        using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(width, height));
        surface.Canvas.Clear(new SkiaSharp.SKColor(0xF7, 0xF5, 0xEF));
        using var ink = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColor.FromHsl(number * 47 % 360, 45, 40), IsAntialias = true };
        surface.Canvas.DrawRect(width * 0.08f, height * 0.08f, width * 0.45f, height * 0.05f, ink);
        ink.Color = new SkiaSharp.SKColor(0x8C, 0x8C, 0x8C);
        for (var line = 0; line < 12; line++) surface.Canvas.DrawRect(width * 0.08f, height * (0.2f + line * 0.06f), width * (0.84f - (number * 37 + line * 91) % 40 / 100f), height * 0.012f, ink);
        using var image = surface.Snapshot();
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 85);
        return data.ToArray();
    }
}
