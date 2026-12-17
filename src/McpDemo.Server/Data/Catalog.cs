namespace McpDemo.Server.Data;

/// <summary>One item in the demo's tiny in-memory catalog.</summary>
public sealed record CatalogItem(int Id, string Name, string Category, decimal Price, string Description);

/// <summary>
/// Sample data shared by the MCP catalog tools and the plain HTTP API,
/// so both surfaces answer from exactly the same source.
/// </summary>
public static class Catalog
{
    public static IReadOnlyList<CatalogItem> Items { get; } =
    [
        new(1, "Aurora Desk Lamp", "Lighting", 49.99m, "Dimmable LED desk lamp with warm/cool temperature control."),
        new(2, "Breeze Standing Fan", "Climate", 89.50m, "Quiet three-speed standing fan with a remote control."),
        new(3, "Cobalt Water Bottle", "Kitchen", 24.00m, "Insulated 750 ml steel bottle; keeps drinks cold for 24 hours."),
        new(4, "Drift Office Chair", "Furniture", 229.00m, "Ergonomic chair with adjustable lumbar support."),
        new(5, "Ember Coffee Mug", "Kitchen", 14.75m, "Hand-glazed 350 ml stoneware mug."),
        new(6, "Fable Notebook Set", "Stationery", 12.99m, "Three pocket notebooks with dotted pages."),
        new(7, "Glacier Cooler Box", "Outdoors", 119.95m, "25 L hard cooler rated for three days of ice retention."),
        new(8, "Harbor Wall Clock", "Decor", 39.25m, "Silent-sweep analog wall clock, 30 cm face."),
    ];

    public static IEnumerable<CatalogItem> Search(string query) =>
        Items.Where(i =>
            i.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            i.Category.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            i.Description.Contains(query, StringComparison.OrdinalIgnoreCase));

    public static CatalogItem? Find(int id) => Items.FirstOrDefault(i => i.Id == id);
}
