using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ReN4.Probe.Imaging;

/// <summary>JPEG encoding with the system's CoreGraphics and ImageIO, so the probe needs no image package.</summary>
[SupportedOSPlatform("macos")]
public static unsafe partial class MacJpeg
{
    private const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string IIO = "/System/Library/Frameworks/ImageIO.framework/ImageIO";
    private const uint AlphaNoneSkipLast = 5;
    private const uint Utf8 = 0x08000100;

    private static readonly nint QualityKey = *(nint*)NativeLibrary.GetExport(NativeLibrary.Load(IIO), "kCGImageDestinationLossyCompressionQuality");
    private static readonly nint CfHandle = NativeLibrary.Load(CF);
    private static readonly nint KeyCallBacks = NativeLibrary.GetExport(CfHandle, "kCFTypeDictionaryKeyCallBacks");
    private static readonly nint ValueCallBacks = NativeLibrary.GetExport(CfHandle, "kCFTypeDictionaryValueCallBacks");
    private static readonly nint JpegType = CreateString("public.jpeg");
    private static readonly nint ColorSpace = CGColorSpaceCreateDeviceRGB();

    [LibraryImport(CF)] private static partial void CFRelease(nint cf);
    [LibraryImport(CF)] private static partial nint CFDataCreateMutable(nint allocator, nint capacity);
    [LibraryImport(CF)] private static partial nint CFDataGetLength(nint data);
    [LibraryImport(CF)] private static partial byte* CFDataGetBytePtr(nint data);
    [LibraryImport(CF)] private static partial nint CFNumberCreate(nint allocator, nint type, void* value);
    [LibraryImport(CF)] private static partial nint CFDictionaryCreateMutable(nint allocator, nint capacity, nint keys, nint values);
    [LibraryImport(CF)] private static partial void CFDictionarySetValue(nint dictionary, nint key, nint value);
    [LibraryImport(CF)] private static partial nint CFStringCreateWithBytes(nint allocator, byte* bytes, nint length, uint encoding, byte external);
    [LibraryImport(CG)] private static partial nint CGColorSpaceCreateDeviceRGB();
    [LibraryImport(CG)] private static partial nint CGBitmapContextCreate(void* data, nuint width, nuint height, nuint bitsPerComponent, nuint bytesPerRow, nint space, uint bitmapInfo);
    [LibraryImport(CG)] private static partial nint CGBitmapContextCreateImage(nint context);
    [LibraryImport(IIO)] private static partial nint CGImageDestinationCreateWithData(nint data, nint type, nuint count, nint options);
    [LibraryImport(IIO)] private static partial void CGImageDestinationAddImage(nint destination, nint image, nint properties);

    [LibraryImport(IIO)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CGImageDestinationFinalize(nint destination);

    private static nint CreateString(string value)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(value);
        fixed (byte* p = bytes)
            return CFStringCreateWithBytes(0, p, bytes.Length, Utf8, 0);
    }

    public static byte[] Encode(Canvas canvas, double quality = 0.85)
    {
        nint context = 0, image = 0, data = 0, destination = 0, properties = 0, qualityValue = 0;
        try
        {
            fixed (byte* pixels = canvas.Pixels)
            {
                context = CGBitmapContextCreate(pixels, (nuint)canvas.Width, (nuint)canvas.Height, 8, (nuint)(canvas.Width * 4), ColorSpace, AlphaNoneSkipLast);
                if (context == 0)
                    throw new InvalidOperationException("CoreGraphics could not create a bitmap context.");
                image = CGBitmapContextCreateImage(context);
            }

            data = CFDataCreateMutable(0, 0);
            destination = CGImageDestinationCreateWithData(data, JpegType, 1, 0);
            properties = CFDictionaryCreateMutable(0, 1, KeyCallBacks, ValueCallBacks);
            qualityValue = CFNumberCreate(0, 6, &quality);
            CFDictionarySetValue(properties, QualityKey, qualityValue);
            CGImageDestinationAddImage(destination, image, properties);
            if (!CGImageDestinationFinalize(destination))
                throw new InvalidOperationException("ImageIO could not encode the JPEG.");

            return new ReadOnlySpan<byte>(CFDataGetBytePtr(data), (int)CFDataGetLength(data)).ToArray();
        }
        finally
        {
            foreach (var cf in new[] { qualityValue, properties, destination, data, image, context })
            {
                if (cf != 0)
                    CFRelease(cf);
            }
        }
    }
}
