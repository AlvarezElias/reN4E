using System.Text.Json;
using System.Text.Json.Nodes;

namespace ReN4.Core.Assistant;

/// <param name="Profiles">The profile objects found, as written (nothing is checked yet).</param>
/// <param name="Error">Why nothing was found, in Spanish; null when there are profiles.</param>
public sealed record AssistantExtraction(IReadOnlyList<JsonObject> Profiles, string? Error)
{
    public bool Success => Error is null && Profiles.Count > 0;
}

/// <summary>
/// Reads what a chat assistant answered: bare JSON, or a Markdown code block with text around it, holding one
/// profile, a list of profiles or <c>{ "profiles": [...] }</c>. Comments and trailing commas are accepted.
/// </summary>
public static class AssistantResponse
{
    /// <summary>Most profiles one answer may carry.</summary>
    public const int MaxProfiles = 50;

    // Prose can hold stray braces; each failed opener is retried from the next one, up to this many times.
    private const int MaxScanRestarts = 200;

    private static readonly JsonDocumentOptions Lenient = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        AllowDuplicateProperties = false,
    };

    public static AssistantExtraction Extract(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Fail("No hay nada que revisar: pega la respuesta del asistente.");
        }

        text = text.Trim().TrimStart('﻿');
        string? lastParseError = null;

        // 1. The whole text is JSON.
        if (TryParse(text, out var whole, out var wholeError))
        {
            return FromNode(whole!) ?? Fail(NotProfilesMessage);
        }

        if (text.Length > 0 && text[0] is '{' or '[')
        {
            lastParseError = wholeError;
        }

        // 2. Code blocks, the last one that holds profiles winning; 3. JSON written between the text.
        var best = LastProfiles(FencedBlocks(text), ref lastParseError);
        // A truncated array can contain a complete first profile. Never silently import just that part.
        if (best is null && lastParseError is null)
        {
            best = LastProfiles(BalancedRegions(text), ref lastParseError);
        }
        if (best is not null)
        {
            return best;
        }

        return Fail(lastParseError is null
            ? "No encontré JSON en el texto pegado. Pide al asistente que responda con un único bloque de código JSON."
            : $"Encontré JSON pero no es válido: {lastParseError} Pide al asistente que lo corrija y pega la respuesta de nuevo.");
    }

    private const string NotProfilesMessage =
        "El JSON no es un perfil: debe ser un objeto con \"id\", \"name\" y \"pages\", una lista de perfiles o { \"profiles\": [...] }.";

    private static AssistantExtraction Fail(string message) => new([], message);

    /// <summary>Takes the last candidate that parses, preferring the ones that look like profiles over small snippets.</summary>
    private static AssistantExtraction? LastProfiles(IEnumerable<string> candidates, ref string? lastParseError)
    {
        AssistantExtraction? looksLikeProfile = null;
        AssistantExtraction? anyObject = null;
        foreach (var candidate in candidates)
        {
            if (!TryParse(candidate, out var node, out var error))
            {
                // A block in another language (a shell command, say) is not a broken JSON.
                if (error is not null && candidate.AsSpan().TrimStart() is ['{' or '[', ..])
                {
                    lastParseError = error;
                }

                continue;
            }

            if (FromNode(node!) is not { } found)
            {
                continue;
            }

            if (LooksLikeProfiles(node!))
            {
                looksLikeProfile = found;
            }
            else
            {
                anyObject = found;
            }
        }

        return looksLikeProfile ?? anyObject;
    }

    private static bool LooksLikeProfiles(JsonNode node) => node switch
    {
        JsonObject o => o.ContainsKey("pages") || o["profiles"] is JsonArray,
        JsonArray a => a.Count > 0 && a.All(e => e is JsonObject eo && eo.ContainsKey("pages")),
        _ => false,
    };

    private static AssistantExtraction? FromNode(JsonNode node)
    {
        switch (node)
        {
            case JsonObject { } obj when obj["profiles"] is JsonArray listed:
                return FromArray(listed);
            case JsonObject single:
                return new([single], null);
            case JsonArray array:
                return FromArray(array);
            default:
                return null;
        }
    }

    private static AssistantExtraction FromArray(JsonArray array)
    {
        if (array.Count == 0)
        {
            return Fail("La lista de perfiles está vacía.");
        }

        if (array.Count > MaxProfiles)
        {
            return Fail($"Hay demasiados perfiles ({array.Count}); el máximo por respuesta es {MaxProfiles}.");
        }

        var profiles = new List<JsonObject>(array.Count);
        for (var i = 0; i < array.Count; i++)
        {
            if (array[i] is not JsonObject profile)
            {
                return Fail($"El elemento {i + 1} de la lista no es un perfil (debe ser un objeto JSON).");
            }

            profiles.Add(profile);
        }

        return new(profiles, null);
    }

    private static bool TryParse(string text, out JsonNode? node, out string? error)
    {
        try
        {
            node = JsonNode.Parse(text, documentOptions: Lenient);
            error = null;
            return node is JsonObject or JsonArray;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            node = null;
            error = ex is JsonException { LineNumber: { } line } ? $"error en la línea {line + 1}." : "formato incorrecto.";
            return false;
        }
    }

    /// <summary>The inside of each Markdown code fence (with or without a language), in order.</summary>
    private static IEnumerable<string> FencedBlocks(string text)
    {
        var position = 0;
        while (true)
        {
            var open = text.IndexOf("```", position, StringComparison.Ordinal);
            if (open < 0)
            {
                yield break;
            }

            var lineEnd = text.IndexOf('\n', open);
            if (lineEnd < 0)
            {
                yield break;
            }

            var close = text.IndexOf("```", lineEnd, StringComparison.Ordinal);
            if (close < 0)
            {
                yield break;
            }

            yield return text[(lineEnd + 1)..close];
            position = close + 3;
        }
    }

    /// <summary>Balanced <c>{...}</c> and <c>[...]</c> regions, aware of strings, from the top level of the text.</summary>
    private static IEnumerable<string> BalancedRegions(string text)
    {
        var i = 0;
        var restarts = 0;
        while (i < text.Length)
        {
            if (text[i] is not ('{' or '['))
            {
                i++;
                continue;
            }

            var end = FindClose(text, i);
            if (end > 0)
            {
                yield return text[i..(end + 1)];
                i = end + 1;
            }
            else if (++restarts <= MaxScanRestarts)
            {
                i++;
            }
            else
            {
                yield break;
            }
        }
    }

    /// <summary>Index of the bracket that closes the one at <paramref name="start"/>, or -1.</summary>
    private static int FindClose(string text, int start)
    {
        var stack = new Stack<char>();
        var inString = false;
        for (var i = start; i < text.Length; i++)
        {
            var c = text[i];
            if (inString)
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == '"')
                {
                    inString = false;
                }

                continue;
            }

            switch (c)
            {
                case '"':
                    inString = true;
                    break;
                case '{':
                    stack.Push('}');
                    break;
                case '[':
                    stack.Push(']');
                    break;
                case '}' or ']':
                    if (stack.Count == 0 || stack.Pop() != c)
                    {
                        return -1;
                    }

                    if (stack.Count == 0)
                    {
                        return i;
                    }

                    break;
            }
        }

        return -1;
    }
}
