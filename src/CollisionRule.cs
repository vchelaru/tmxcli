using System.Text.RegularExpressions;

namespace TmxCli;

enum Engine { Frb1, Frb2 }

/// <summary>
/// Which FlatRedBall's way of making collision applies to a map. They differ for a tile without a shape whose type has shapes on
/// other tiles, as StandardTileset's full block has next to its slopes: FlatRedBall 1 gives it none, FlatRedBall 2 a full cell.
/// </summary>
/// <param name="Source">What decided it, or null for the default.</param>
partial record CollisionRule(Engine Engine, string? Source)
{
    [GeneratedRegex("Include=\"[^\"]*FlatRedBall(2?)")]
    private static partial Regex Reference();

    /// <summary>The rule for a map: --engine, else the project the map is in, else FlatRedBall 2's, which never leaves out a tile that may be solid.</summary>
    public static CollisionRule For(string mapFile, string? engine) => Given(engine) ?? OfProject(mapFile) ?? new(Engine.Frb2, null);

    /// <summary>The rules for two maps that are compared. A map outside a project, such as an extracted old version, takes the other's.</summary>
    public static (CollisionRule A, CollisionRule B) ForBoth(string fileA, string fileB, string? engine)
    {
        if (Given(engine) is { } given) return (given, given);
        var (a, b) = (OfProject(fileA), OfProject(fileB));
        return (a ?? b ?? For(fileA, null), b ?? a ?? For(fileB, null));
    }

    static CollisionRule? Given(string? engine) => engine switch
    {
        null => null,
        "frb1" => new(Engine.Frb1, "--engine"),
        "frb2" => new(Engine.Frb2, "--engine"),
        _ => throw new CliError($"--engine takes frb1 or frb2: {engine}"),
    };

    /// <summary>
    /// From the closest .csproj above the map that references either engine. A map extracted to a temp folder can have an unrelated project
    /// above it, so the project must be in the map's repository, or have the map in its Content folder.
    /// </summary>
    static CollisionRule? OfProject(string mapFile)
    {
        CollisionRule? rule = null, ofContent = null;
        string? child = null;
        for (var folder = Directory.GetParent(Path.GetFullPath(mapFile)); folder != null; folder = folder.Parent)
        {
            if (rule == null)
            {
                rule = folder.EnumerateFiles("*.csproj").OrderBy(p => p.Name, StringComparer.Ordinal).Select(OfReferences).FirstOrDefault(r => r != null);
                if ("Content".Equals(child, StringComparison.OrdinalIgnoreCase)) ofContent = rule;
            }
            child = folder.Name;
            // A worktree has a .git file instead of a folder.
            if (Path.Exists(Path.Combine(folder.FullName, ".git"))) return rule;
        }
        return ofContent;
    }

    static CollisionRule? OfReferences(FileInfo project)
    {
        var references = Reference().Matches(File.ReadAllText(project.FullName));
        return references.Count == 0 ? null : new(references.Any(r => r.Groups[1].Value == "2") ? Engine.Frb2 : Engine.Frb1, project.Name);
    }

    public override string ToString() =>
        $"collision rule: {(Engine == Engine.Frb1 ? "frb1" : "frb2")} ({Source ?? "the default: found no project that references FlatRedBall and has this map in its repository or Content folder; --engine changes it"})";
}
