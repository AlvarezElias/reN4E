using System.Runtime.Versioning;
using ReN4.Device.Models;

namespace ReN4.Probe.Imaging;

[SupportedOSPlatform("macos")]
public static class Patterns
{
    /// <summary>
    /// Keys show 1–10 row by row from the top left on dark blue; strip zones show 1–4 on dark green.
    /// Every image has a white square in its top-left corner and coloured borders, so a wrong rotation,
    /// order or size is visible at once.
    /// </summary>
    public static List<(byte ImageId, byte[] Jpeg)> Calibration(DeviceModel model, bool rotate = true)
    {
        var images = new List<(byte, byte[])>();
        for (var key = 0; key < model.KeyCount; key++)
            images.Add((model.KeyImageIds[key], Render(model.KeySize, key + 1, new Rgb(20, 30, 90), model, rotate)));
        for (var zone = 0; zone < model.ZoneCount; zone++)
            images.Add((model.ZoneImageIds[zone], Render(model.ZoneSize, zone + 1, new Rgb(15, 70, 35), model, rotate)));
        return images;
    }

    private static byte[] Render(PixelSize size, int number, Rgb background, DeviceModel model, bool rotate)
    {
        var canvas = new Canvas(size.Width, size.Height);
        canvas.Fill(background);
        canvas.Border(4);
        canvas.FillRect(8, 8, 14, 14, Rgb.White);
        canvas.DrawNumber(number, size.Width / 2, size.Height / 2, Math.Min(size.Height, size.Width) / 2, Rgb.White);
        return MacJpeg.Encode(rotate ? canvas.Rotated(model.Rotation) : canvas);
    }

    /// <summary>A key image for animation frame <paramref name="frame"/>: a hue that cycles plus a moving bar.</summary>
    public static byte[] AnimationFrame(DeviceModel model, int key, int frame, int frameCount)
    {
        var size = model.KeySize;
        var canvas = new Canvas(size.Width, size.Height);
        canvas.Fill(Rgb.FromHue(frame * 360.0 / frameCount + key * 36));
        var barX = frame * (size.Width - 16) / Math.Max(1, frameCount - 1);
        canvas.FillRect(barX, size.Height - 22, 16, 14, Rgb.White);
        canvas.DrawNumber(key + 1, size.Width / 2, size.Height / 2 - 8, 48, Rgb.Black);
        return MacJpeg.Encode(canvas.Rotated(model.Rotation));
    }
}
