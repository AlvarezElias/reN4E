using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace ReN4.Storage;

/// <summary>Per-user preferences stored as JSON text. Typed access uses source-generated metadata (AOT safe).</summary>
public sealed class PreferenceRepository
{
    private readonly Ren4Database _db;

    internal PreferenceRepository(Ren4Database db) => _db = db;

    public void Set<T>(string userId, string key, T value, JsonTypeInfo<T> typeInfo) =>
        SetRaw(userId, key, JsonSerializer.Serialize(value, typeInfo));

    /// <summary>Returns default when the key is missing or its stored JSON does not fit <typeparamref name="T"/>.</summary>
    public T? Get<T>(string userId, string key, JsonTypeInfo<T> typeInfo)
    {
        if (GetRaw(userId, key) is not { } json)
        {
            return default;
        }

        try
        {
            return JsonSerializer.Deserialize(json, typeInfo);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    public void SetString(string userId, string key, string value) => Set(userId, key, value, PrimitiveJson.Default.String);

    public void SetInt32(string userId, string key, int value) => Set(userId, key, value, PrimitiveJson.Default.Int32);

    public void SetBoolean(string userId, string key, bool value) => Set(userId, key, value, PrimitiveJson.Default.Boolean);

    public void SetDouble(string userId, string key, double value) => Set(userId, key, value, PrimitiveJson.Default.Double);

    public string? GetString(string userId, string key) => Get(userId, key, PrimitiveJson.Default.String);

    public int? GetInt32(string userId, string key) => Get(userId, key, PrimitiveJson.Default.NullableInt32);

    public bool? GetBoolean(string userId, string key) => Get(userId, key, PrimitiveJson.Default.NullableBoolean);

    public double? GetDouble(string userId, string key) => Get(userId, key, PrimitiveJson.Default.NullableDouble);

    public string? GetRaw(string userId, string key)
    {
        using var connection = _db.OpenConnection();
        return Sql.Scalar<string>(connection, null,
            "SELECT value_json FROM preferences WHERE user_id = $u AND key = $k;", ("$u", userId), ("$k", key));
    }

    public bool Delete(string userId, string key)
    {
        using var connection = _db.OpenConnection();
        return Sql.Execute(connection, null, "DELETE FROM preferences WHERE user_id = $u AND key = $k;",
            ("$u", userId), ("$k", key)) > 0;
    }

    public IReadOnlyList<string> Keys(string userId)
    {
        using var connection = _db.OpenConnection();
        using var command = Sql.Command(connection, null,
            "SELECT key FROM preferences WHERE user_id = $u ORDER BY key;", ("$u", userId));
        using var reader = command.ExecuteReader();
        var keys = new List<string>();
        while (reader.Read())
        {
            keys.Add(reader.GetString(0));
        }

        return keys;
    }

    private void SetRaw(string userId, string key, string json)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("La clave de la preferencia no puede estar vacía.", nameof(key));
        }

        using var connection = _db.OpenConnection();
        Sql.Execute(connection, null,
            "INSERT INTO preferences (user_id, key, value_json) VALUES ($u, $k, $v) " +
            "ON CONFLICT(user_id, key) DO UPDATE SET value_json = excluded.value_json;",
            ("$u", userId), ("$k", key), ("$v", json));
    }
}

[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(int?))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(bool?))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(double?))]
internal sealed partial class PrimitiveJson : JsonSerializerContext;
