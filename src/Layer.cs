namespace TmxCli;

/// <param name="Gids">The cells, row by row from the top left.</param>
record Layer(string Name, XmlElement Element, uint[] Gids)
{
    /// <summary>Whether the cells are stored as CSV. If not, they are base64+gzip.</summary>
    public bool IsCsv => Element.First("data")!["encoding"] == "csv";

    public bool Visible => Element["visible"] != "0";
}
