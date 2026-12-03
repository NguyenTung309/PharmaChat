namespace PharmaChat.Api.Services.Sales;

public sealed record ProductFact(string ProductCode, string Name, string Unit, long PriceVnd, int StockQuantity);

public static class ProductFactValidator
{
    public static ProductFact ParseRow(string sourceRow)
    {
        var cells = Cells(sourceRow);
        if (cells.Length != 5 || cells.Any(string.IsNullOrWhiteSpace) || cells.Any(c => c.Any(char.IsControl)) ||
            cells[0].Length > 128 || cells[1].Length > 512 || cells[2].Length > 128 ||
            !Digits(cells[3]) || !long.TryParse(cells[3], out var price) || price <= 0 ||
            !Digits(cells[4]) || !int.TryParse(cells[4], out var stock))
            throw new ArgumentException("invalid_product_row");
        return new(cells[0], cells[1], cells[2], price, stock);
    }

    public static long Subtotal(ProductFact fact, int quantity)
    {
        if (quantity <= 0 || quantity > fact.StockQuantity) throw new ArgumentException("stock_unavailable");
        return checked(fact.PriceVnd * quantity);
    }

    internal static string[] Cells(string row)
    {
        row = row.Trim();
        if (row.StartsWith('|')) row = row[1..];
        if (row.EndsWith('|')) row = row[..^1];
        return row.Split('|').Select(c => c.Trim()).ToArray();
    }
    private static bool Digits(string value) => value.Length > 0 && value.All(c => c is >= '0' and <= '9');
}
