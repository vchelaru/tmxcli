namespace TmxCli;

/// <param name="Gids">The cells, row by row from the top left.</param>
record Layer(string Name, XmlElement Element, uint[] Gids)
{
    public bool Visible => Element["visible"] != "0";
}
