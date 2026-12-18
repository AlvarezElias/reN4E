using System.Runtime.InteropServices;
using System.Text;

namespace ReN4.Host;

internal interface IGiphyKeys
{
    string? Read(string user);
    bool Save(string user, string? value);
}

// Keep the secret out of process arguments, preferences, profiles and API responses.
internal sealed class GiphyKeychain : IGiphyKeys
{
    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private static readonly byte[] Service = "reN4.GIPHY"u8.ToArray();

    [DllImport(Security)]
    private static extern int SecKeychainFindGenericPassword(nint chain, int sl, byte[] service, int al, byte[] account,
        out int length, out nint data, out nint item);
    [DllImport(Security)]
    private static extern int SecKeychainAddGenericPassword(nint chain, int sl, byte[] service, int al, byte[] account,
        int length, byte[] data, nint item);
    [DllImport(Security)]
    private static extern int SecKeychainItemModifyAttributesAndData(nint item, nint attributes, int length, byte[] data);
    [DllImport(Security)]
    private static extern int SecKeychainItemDelete(nint item);
    [DllImport(Security)]
    private static extern int SecKeychainItemFreeContent(nint attributes, nint data);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(nint item);

    public string? Read(string user) => Access(user, false, null);
    public bool Save(string user, string? value) => Access(user, true, value) is not null;

    private static string? Access(string user, bool write, string? value)
    {
        if (!OperatingSystem.IsMacOS()) return null;
        var account = Encoding.UTF8.GetBytes(user);
        var status = SecKeychainFindGenericPassword(0, Service.Length, Service, account.Length, account,
            out var length, out var data, out var item);
        if (status != 0 && (status != -25300 || !write)) return null;
        try
        {
            if (!write) return Marshal.PtrToStringUTF8(data, length);
            if (value is null) return status != 0 || SecKeychainItemDelete(item) == 0 ? "" : null;
            var bytes = Encoding.UTF8.GetBytes(value);
            var result = status == 0 ? SecKeychainItemModifyAttributesAndData(item, 0, bytes.Length, bytes)
                : SecKeychainAddGenericPassword(0, Service.Length, Service, account.Length, account, bytes.Length, bytes, 0);
            return result == 0 ? "" : null;
        }
        finally
        {
            if (status == 0)
            {
                SecKeychainItemFreeContent(0, data);
                CFRelease(item);
            }
        }
    }
}
