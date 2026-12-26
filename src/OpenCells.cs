namespace TmxCli;

/// <summary>Tells where terrain has nothing beside it. An example is read and a shape is painted with this one rule, so ground that is painted again as it was stays the same.</summary>
/// <param name="shapes">The map's collision by cell, from all of its layers.</param>
class OpenCells(IReadOnlyList<IReadOnlyList<CollisionShape>> shapes)
{
    public OpenCells(TmxMap map) : this(ShapesOf(map)) { }

    /// <summary>What painting needs to know is only where something solid is, so a coin with a circle fills its cell here and stops nothing.</summary>
    public static CollisionShape[][] ShapesOf(TmxMap map) => new Collision(map, CollisionRule.For(map.File, null).Engine, [], fillsUnsupported: true).Of(map.Layers.Select(l => new CollisionLayer(l, false)));

    /// <summary>Whether a cell has no art on the terrain's layer and nothing solid on any layer.</summary>
    public bool IsOpen(uint[] art, int cell) => art[cell] == 0 && IsClear(cell);

    public bool IsClear(int cell) => shapes[cell].Count == 0;
}
