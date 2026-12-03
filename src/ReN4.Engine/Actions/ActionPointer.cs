using System.Diagnostics.CodeAnalysis;
using ReN4.Core.Actions;
using ReN4.Core.Model;

namespace ReN4.Engine.Actions;

/// <summary>
/// Finds the action a JSON Pointer names, such as <c>/pages/0/keys/1,2/onPress</c> or <c>/pages/0/keys/1,2/onPress/steps/1</c>.
/// </summary>
internal static class ActionPointer
{
    public static bool TryResolve(Profile profile, string pointer, [NotNullWhen(true)] out ProfileAction? action, [NotNullWhen(false)] out string? error)
    {
        action = null;
        error = null;
        if (string.IsNullOrEmpty(pointer) || pointer[0] != '/')
        {
            error = "La ruta de la acción debe empezar con \"/\", por ejemplo /pages/0/keys/1,2/onPress.";
            return false;
        }

        var parts = pointer[1..].Split('/').Select(p => p.Replace("~1", "/").Replace("~0", "~")).ToArray();
        var cursor = 0;

        bool Take(out string segment)
        {
            if (cursor < parts.Length)
            {
                segment = parts[cursor++];
                return true;
            }

            segment = "";
            return false;
        }

        if (!Take(out var first) || first != "pages" || !Take(out var pageText)
            || !int.TryParse(pageText, out var pageIndex) || pageIndex < 0 || pageIndex >= profile.Pages.Count)
        {
            error = "La ruta no apunta a una página del perfil.";
            return false;
        }

        var page = profile.Pages[pageIndex];
        ProfileAction? found = null;
        if (!Take(out var area))
        {
            error = "La ruta está incompleta.";
            return false;
        }

        switch (area)
        {
            case "keys" when Take(out var coordinate) && page.Keys?.GetValueOrDefault(coordinate) is { } key && Take(out var slot):
                found = slot switch
                {
                    "onPress" => key.OnPress,
                    "onRelease" => key.OnRelease,
                    "onLongPress" => key.OnLongPress,
                    _ => null,
                };
                break;
            case "knobs" when Take(out var knobId) && page.Knobs?.GetValueOrDefault(knobId) is { } knob && Take(out var knobSlot):
                found = knobSlot switch
                {
                    "onRotateLeft" => knob.OnRotateLeft,
                    "onRotateRight" => knob.OnRotateRight,
                    "onPress" => knob.OnPress,
                    _ => null,
                };
                break;
            case "strip" when page.Strip is { } strip && Take(out var stripSlot):
                if (stripSlot == "zones")
                {
                    found = Take(out var zoneId) && strip.Zones?.GetValueOrDefault(zoneId) is { } zone && Take(out var zoneSlot) && zoneSlot == "onTap"
                        ? zone.OnTap
                        : null;
                }
                else
                {
                    found = stripSlot switch
                    {
                        "onSwipeLeft" => strip.OnSwipeLeft,
                        "onSwipeRight" => strip.OnSwipeRight,
                        _ => null,
                    };
                }

                break;
        }

        while (found is SequenceAction sequence && cursor < parts.Length)
        {
            if (!Take(out var steps) || steps != "steps" || !Take(out var indexText)
                || !int.TryParse(indexText, out var index) || sequence.Steps is not { } list || index < 0 || index >= list.Count)
            {
                found = null;
                break;
            }

            found = list[index];
        }

        if (found is null || cursor < parts.Length)
        {
            error = "No hay ninguna acción en esa ruta.";
            return false;
        }

        action = found;
        return true;
    }
}
