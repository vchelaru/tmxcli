namespace TmxCli;

/// <param name="Gids">The cells, row by row from the top left.</param>
record Layer(string Name, XmlElement Element, uint[] Gids)
{
    /// <summary>Whether the cells are stored as CSV. If not, they are base64+gzip.</summary>
    public bool IsCsv => Element.First("data")!["encoding"] == "csv";

    public bool Visible => Element["visible"] != "0";

    /// <summary>Whether what is drawn at a cell is also seen there in the game. A layer with parallax moves at another speed.</summary>
    public bool MovesWithMap => Element["parallaxx"] is null or "1" && Element["parallaxy"] is null or "1";
}
