namespace Gestoque.Domain.Nutrition;

/// <summary>
/// Medida caseira de um alimento (ex.: "fatia" = 15 g).
/// </summary>
public sealed record HouseholdMeasure(string Name, decimal Grams);

/// <summary>
/// Alimento de uma tabela de composição, com nutrientes por 100 g e medidas caseiras opcionais.
/// </summary>
public sealed class FoodItem
{
    private const decimal GramsPerReference = 100m;

    public FoodItem(
        string id,
        NutritionSource source,
        string name,
        string category,
        NutrientProfile per100g,
        bool hasMacronutrientData = true,
        IEnumerable<HouseholdMeasure>? measures = null)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("O identificador do alimento é obrigatório.", nameof(id));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("O nome do alimento é obrigatório.", nameof(name));

        Id = id;
        Source = source;
        Name = name;
        Category = category ?? string.Empty;
        Per100g = per100g;
        HasMacronutrientData = hasMacronutrientData;
        Measures = (measures ?? Enumerable.Empty<HouseholdMeasure>())
            .Where(measure => measure.Grams > 0m && !string.IsNullOrWhiteSpace(measure.Name))
            .ToList();
    }

    public string Id { get; }
    public NutritionSource Source { get; }
    public string Name { get; }
    public string Category { get; }

    /// <summary>Nutrientes por 100 g de parte comestível.</summary>
    public NutrientProfile Per100g { get; }

    /// <summary>
    /// Falso quando a tabela não traz dados de macronutrientes para o alimento
    /// (ex.: itens marcados como "em análise"), situação em que os totais ficam subestimados.
    /// </summary>
    public bool HasMacronutrientData { get; }

    public IReadOnlyList<HouseholdMeasure> Measures { get; }

    /// <summary>
    /// Converte uma quantidade em gramas. Sem medida caseira, a quantidade já é em gramas;
    /// com medida, a quantidade é multiplicada pelo peso da medida (3 fatias x 15 g = 45 g).
    /// </summary>
    public decimal ResolveGrams(decimal quantity, string? measureName)
    {
        if (quantity <= 0m)
            throw new ArgumentOutOfRangeException(nameof(quantity), "A quantidade deve ser maior que zero.");

        if (string.IsNullOrWhiteSpace(measureName))
            return quantity;

        HouseholdMeasure? measure = Measures.FirstOrDefault(item =>
            string.Equals(item.Name, measureName, StringComparison.OrdinalIgnoreCase));

        if (measure is null)
            throw new ArgumentException(
                $"A medida '{measureName}' não existe para o alimento '{Name}'.", nameof(measureName));

        return quantity * measure.Grams;
    }

    /// <summary>Nutrientes contidos em <paramref name="grams"/> gramas do alimento.</summary>
    public NutrientProfile ForGrams(decimal grams)
    {
        if (grams < 0m)
            throw new ArgumentOutOfRangeException(nameof(grams), "O peso não pode ser negativo.");

        return Per100g.Scale(grams / GramsPerReference);
    }
}
