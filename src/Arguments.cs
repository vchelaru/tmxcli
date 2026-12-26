namespace TmxCli;

/// <summary>A command's arguments, checked against the options it takes.</summary>
class Arguments
{
    readonly Dictionary<string, List<string>> options = [];

    public List<string> Positional { get; } = [];

    /// <param name="withValue">Options that take a value, separated by spaces.</param>
    /// <param name="switches">Options that don't, separated by spaces.</param>
    /// <param name="least">The fewest positionals, if not all are required.</param>
    public Arguments(string command, string[] args, int positionals, string withValue = "", string switches = "", int? least = null)
    {
        var syntax = Help.Find(command)!.Usage;
        // A batch line leaves the paths out.
        if (positionals == 0) syntax = syntax.Replace("tmxcli ", "").Replace(" <in.tmx> <out.tmx>", "").Replace(" <out.tmx>", "");
        var usage = $"\nUsage: {syntax}\nRun \"tmxcli {command} --help\" for details.";
        var output = "";
        for (var i = 0; i < args.Length; i++)
        {
            // Where the output's path goes last, it can be an option too.
            if (args[i] is "--out" or "-o" && syntax.Contains(" <out."))
            {
                if (output != "") throw new CliError($"{args[i]} was given more than once");
                if (i + 1 == args.Length) throw new CliError($"{args[i]} needs a value{usage}");
                output = args[++i];
                continue;
            }
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) { Positional.Add(args[i]); continue; }
            var name = args[i][2..];
            var takesValue = withValue.Split(' ').Contains(name);
            if (name == "" || (!takesValue && !switches.Split(' ').Contains(name))) throw new CliError($"unknown option {args[i]}{usage}");
            if (takesValue && i + 1 == args.Length) throw new CliError($"{args[i]} needs a value{usage}");
            if (!options.TryGetValue(name, out var values)) options[name] = values = [];
            values.Add(takesValue ? args[++i] : "");
        }
        if (output != "") Positional.Add(output);
        if (Positional.Count > positionals || Positional.Count < (least ?? positionals)) throw new CliError($"expected {positionals} argument(s), got {Positional.Count}{usage}");
    }

    public bool Has(string option) => options.ContainsKey(option);

    public List<string>? GetAll(string option) => options.GetValueOrDefault(option);

    public string? Get(string option) => GetAll(option) switch
    {
        null => null,
        [var only] => only,
        var many => throw new CliError($"--{option} was given {many.Count} times"),
    };

    public string Require(string option) => Get(option) ?? throw new CliError($"--{option} is required");

    /// <summary>Which of these options was given; an error unless it is exactly one.</summary>
    public string OneOf(params string[] names) => names.Where(Has).ToArray() is [var only]
        ? only
        : throw new CliError($"give exactly one of {string.Join(", ", names.Select(n => "--" + n))}");
}
