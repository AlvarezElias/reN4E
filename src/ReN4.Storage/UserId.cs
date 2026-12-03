namespace ReN4.Storage;

public static class UserId
{
    public const string Owner = "owner";
    public const int MaxLength = 32;

    /// <summary>Valid ids match <c>[a-z0-9-]{1,32}</c>. This also keeps them safe as folder names.</summary>
    public static bool IsValid(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > MaxLength)
        {
            return false;
        }

        foreach (var c in id)
        {
            if (!(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-'))
            {
                return false;
            }
        }

        return true;
    }
}
