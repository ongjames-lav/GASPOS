namespace IlawAtbp.Api;

/// <summary>
/// Generic product attributes and options, plus the conversion from the old lighting-only columns
/// (used once by the data migration and by the legacy CSV import).
/// </summary>
public static class Catalogue
{
    /// <summary>The old spec columns, in the order the compare matrix showed them.</summary>
    static readonly (string Name, Func<Product, string> Value)[] LegacySpecs =
    [
        ("Typology", p => p.Typology), ("Materials", p => p.Materials), ("Dimensions", p => p.Dimensions),
        ("Wattage", p => p.Wattage), ("Lumens", p => p.Lumens), ("CCT", p => p.CctLabel), ("CRI", p => p.Cri),
        ("Dimming", p => p.Dimming), ("Voltage", p => p.Voltage), ("IP rating", p => p.IpRating),
        // LeadTime is left out: it carried stock counts ("14 units in depot") that customers must not see.
    ];

    public const string FinishOption = "Finish";
    public const string SizeOption = "Size";
    public const string ColourTemperatureOption = "Colour temperature";

    /// <summary>Attributes from the old columns; "ExtraSpecs" pairs become attributes kept off the compare sheet.</summary>
    public static IEnumerable<ProductAttribute> LegacyAttributes(Product p)
    {
        var sort = 0;
        foreach (var (name, value) in LegacySpecs)
            if (!string.IsNullOrWhiteSpace(value(p)))
                yield return new ProductAttribute { Name = name, Value = value(p).Trim(), Sort = sort++, InCompare = true };

        foreach (var spec in p.ExtraSpecList())
        {
            var colon = spec.IndexOf(':');
            if (colon <= 0) continue;
            yield return new ProductAttribute
            {
                Name = spec[..colon].Trim(), Value = spec[(colon + 1)..].Trim(), Sort = sort++, InCompare = false,
            };
        }
    }

    /// <summary>Options from the old lists, in the order line details were printed (finish, size, colour temperature).</summary>
    public static IEnumerable<ProductOption> LegacyOptions(Product p)
    {
        var sort = 0;
        foreach (var (name, values) in new[] { (FinishOption, p.Finishes), (SizeOption, p.Sizes), (ColourTemperatureOption, p.ColorTemps) })
            if (!string.IsNullOrWhiteSpace(values))
                yield return new ProductOption { Name = name, Values = values, Sort = sort++ };
    }

    /// <summary>What an old offline-outbox line or old order line chose, under the new option names.</summary>
    public static Dictionary<string, string> LegacyChoice(string? finish, string? colorTemp, string? size)
    {
        var chosen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(finish)) chosen[FinishOption] = finish;
        if (!string.IsNullOrWhiteSpace(size)) chosen[SizeOption] = size;
        if (!string.IsNullOrWhiteSpace(colorTemp)) chosen[ColourTemperatureOption] = colorTemp;
        return chosen;
    }

    /// <summary>A submitted line's choices: the named options, over any old-shape fields.</summary>
    public static Dictionary<string, string> Choice(CartLineInput line)
    {
        var chosen = LegacyChoice(line.Finish, line.ColorTemp, line.Size);
        foreach (var (name, value) in line.Options ?? new Dictionary<string, string>())
            chosen[name] = value;
        return chosen;
    }

    /// <summary>Decoded back into a lookup, for re-checking a stored line against today's catalogue.</summary>
    public static Dictionary<string, string> ChoiceOf(string encoded) =>
        Decode(encoded).Where(p => p.Name != "")
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Checks a line's chosen options against the product's: every name must be one of its options and
    /// every value one of that option's values; a blank or missing choice takes the option's first value.
    /// Returns the canonical "Name: Value|Name: Value" encoding, or an error sentence.
    /// </summary>
    public static (string Encoded, string? Error) Resolve(Product product, IReadOnlyDictionary<string, string>? chosen)
    {
        var options = product.Options.OrderBy(o => o.Sort).ToList();
        chosen ??= new Dictionary<string, string>();

        foreach (var name in chosen.Keys)
            if (!options.Any(o => o.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                return ("", $"{product.Name} has no option '{name}'.");

        var picked = new List<(string Name, string Value)>();
        foreach (var option in options)
        {
            var values = option.ValueList().ToList();
            var supplied = chosen.FirstOrDefault(c => c.Key.Equals(option.Name, StringComparison.OrdinalIgnoreCase)).Value;

            string? value = string.IsNullOrWhiteSpace(supplied)
                ? values.FirstOrDefault()
                : values.FirstOrDefault(v => v.Equals(supplied.Trim(), StringComparison.OrdinalIgnoreCase));
            if (value is null)
                return ("", $"'{supplied}' is not an available {option.Name.ToLowerInvariant()} for {product.Name}.");

            picked.Add((option.Name, value));
        }

        return (Encode(picked), null);
    }

    /// <summary>
    /// The stock row a line with these options draws on, from one product's rows at one branch.
    /// Once any row there names a variant, stock is counted per variant and a combination without
    /// a row has none (<c>Tracked</c> but <c>Row</c> null). Otherwise the product's "" row counts,
    /// and no row at all means the branch does not track it.
    /// </summary>
    public static (Inventory? Row, bool Tracked, bool PerVariant) StockRow(IEnumerable<Inventory> rows, string options)
    {
        var list = rows.ToList();
        if (list.Any(r => r.Variant != ""))
            return (list.FirstOrDefault(r => r.Variant == options), true, true);
        var whole = list.FirstOrDefault(r => r.Variant == "");
        return (whole, whole is not null, false);
    }

    /// <summary>"Plain tee (M • Red)": a product name with the chosen values, for messages.</summary>
    public static string NameWith(string name, string options) =>
        options == "" ? name : $"{name} ({string.Join(" • ", Decode(options).Select(c => c.Value))})";

    public static string Encode(IEnumerable<(string Name, string Value)> pairs) =>
        string.Join("|", pairs.Where(p => p.Value != "").Select(p => $"{p.Name}: {p.Value}"));

    public static IReadOnlyList<(string Name, string Value)> Decode(string encoded) =>
        string.IsNullOrWhiteSpace(encoded)
            ? []
            : encoded.Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Select(pair =>
                {
                    var colon = pair.IndexOf(':');
                    return colon <= 0 ? ("", pair.Trim()) : (pair[..colon].Trim(), pair[(colon + 1)..].Trim());
                })
                .ToList();
}
