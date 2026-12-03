namespace ReN4.Host.Cli;

/// <summary>Result of parsing the arguments of one command. <see cref="Error"/> is a Spanish usage message.</summary>
public sealed class ParsedArgs
{
    public List<string> Positionals { get; } = [];
    public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Flags { get; } = new(StringComparer.Ordinal);
    public string? Error { get; private set; }

    public string? Value(string name) => Values.GetValueOrDefault(name);

    public bool Flag(string name) => Flags.Contains(name);

    /// <summary>
    /// Simple parser: <c>--name value</c>, <c>--name=value</c> and <c>--flag</c>; everything else is positional.
    /// A bare <c>--</c> ends the options.
    /// </summary>
    public static ParsedArgs Parse(IReadOnlyList<string> args, IReadOnlySet<string> valueOptions, IReadOnlySet<string> flagOptions)
    {
        var parsed = new ParsedArgs();
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg == "--")
            {
                parsed.Positionals.AddRange(args.Skip(i + 1));
                break;
            }

            if (arg is "-h" or "--help")
            {
                parsed.Flags.Add("help");
                continue;
            }

            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                parsed.Positionals.Add(arg);
                continue;
            }

            var body = arg[2..];
            var equals = body.IndexOf('=');
            var name = equals >= 0 ? body[..equals] : body;
            if (valueOptions.Contains(name))
            {
                if (equals >= 0)
                {
                    parsed.Values[name] = body[(equals + 1)..];
                }
                else if (i + 1 < args.Count)
                {
                    parsed.Values[name] = args[++i];
                }
                else
                {
                    parsed.Error ??= $"La opción --{name} necesita un valor.";
                }
            }
            else if (flagOptions.Contains(name))
            {
                if (equals >= 0)
                {
                    parsed.Error ??= $"La opción --{name} no lleva valor.";
                }
                else
                {
                    parsed.Flags.Add(name);
                }
            }
            else
            {
                parsed.Error ??= $"Opción desconocida: --{name}.";
            }
        }

        return parsed;
    }
}
