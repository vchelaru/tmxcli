using System.Text.RegularExpressions;
using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>Maps drawn with a letter per cell.</summary>
public abstract class LetterMaps
{
    // abc/def/ghi is a block with all its edges, pq a pillar, k another kind of terrain, ~ a background, X solid and J one-way collision.
    // The rest have no meaning of their own.
    protected const string Letters = ".abcdefghipqk~XJLstuvwxyz01234567";

    protected static readonly string Land = Path.GetFileNameWithoutExtension(Write("""
        <tileset name="x" tilewidth="2" tileheight="2" tilecount="32" columns="2"><image source="art.png" width="4" height="64"/>
        <tile id="13" type="SolidCollision"/><tile id="14" type="JumpThroughCollision"/><tile id="15" type="Ladder"/></tileset>
        """, ".tsx"));

    protected readonly string edited = NewSmallPath();
    protected string output = "";

    /// <summary>A map of layers given as rows of letters. Those named after collision are hidden.</summary>
    protected static string Map(params (string Name, string Rows)[] layers) => MapWith(Land, layers);

    /// <param name="tileset">The name of a tileset beside the map, whose tile 0 is the letter a.</param>
    protected static string MapWith(string tileset, params (string Name, string Rows)[] layers)
    {
        var size = layers[0].Rows.Split('/');
        var attributes = $"width=\"{size[0].Length}\" height=\"{size.Length}\"";
        return Write($"<?xml version=\"1.0\"?>\n<map orientation=\"orthogonal\" infinite=\"0\" {attributes} tilewidth=\"2\" tileheight=\"2\" nextlayerid=\"9\">\n <tileset firstgid=\"1\" source=\"{tileset}.tsx\"/>\n" +
            string.Concat(layers.Select((l, i) => $" <layer id=\"{i + 1}\" name=\"{l.Name}\" {attributes}{(l.Name.StartsWith("Coll") ? " visible=\"0\"" : "")}>\n  <data encoding=\"csv\">\n" +
                string.Join(",\n", l.Rows.Split('/').Select(r => string.Join(",", r.Select(c => Letters.IndexOf(c))))) + "\n</data>\n </layer>\n")) + "</map>\n");
    }

    protected string Edit(string command, string map, string options)
    {
        output = Cli.Run([command, map, edited, .. Text.SplitWords(options)]);
        return edited;
    }

    protected static string Rows(string map, string layer) => string.Join("/", Regex.Match(Bytes(map), $"name=\"{layer}\"[\\s\\S]*?<data[^>]*>\n([^<]*)\n<").Groups[1].Value
        .Split('\n').Select(r => string.Concat(r.TrimEnd(',').Split(',').Select(c => Letters[int.Parse(c)]))));

    protected static string Error(string command, string map, string options) => Assert.Throws<CliError>(() => Cli.Run([command, map, NewSmallPath(), .. Text.SplitWords(options)])).Message;
}
