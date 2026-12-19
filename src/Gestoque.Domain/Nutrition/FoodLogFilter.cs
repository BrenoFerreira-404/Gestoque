namespace Gestoque.Domain.Nutrition;

/// <summary>Nutriente que pode ser usado em um filtro.</summary>
public enum NutrientKind
{
    EnergyKcal = 1,
    Protein = 2,
    Carbohydrate = 3,
    Fat = 4,
    SaturatedFat = 5,
    Fiber = 6,
    Sodium = 7,
    Cholesterol = 8,
    Calcium = 9,
    Iron = 10,
    Potassium = 11,
    VitaminC = 12
}

public enum ComparisonOperator
{
    GreaterThan = 1,
    GreaterOrEqual = 2,
    LessThan = 3,
    LessOrEqual = 4
}

/// <summary>Sobre o que a condição de nutriente é avaliada.</summary>
public enum FilterScope
{
    /// <summary>Cada registro (alimento) individualmente.</summary>
    PerEntry = 1,

    /// <summary>A soma de todos os registros do dia (os registros dos dias que passam são mantidos).</summary>
    PerDay = 2
}

public static class NutrientKindExtensions
{
    public static decimal ValueIn(this NutrientProfile profile, NutrientKind kind)
    {
        return kind switch
        {
            NutrientKind.EnergyKcal => profile.EnergyKcal,
            NutrientKind.Protein => profile.ProteinG,
            NutrientKind.Carbohydrate => profile.CarbohydrateG,
            NutrientKind.Fat => profile.FatG,
            NutrientKind.SaturatedFat => profile.SaturatedFatG,
            NutrientKind.Fiber => profile.FiberG,
            NutrientKind.Sodium => profile.SodiumMg,
            NutrientKind.Cholesterol => profile.CholesterolMg,
            NutrientKind.Calcium => profile.CalciumMg,
            NutrientKind.Iron => profile.IronMg,
            NutrientKind.Potassium => profile.PotassiumMg,
            NutrientKind.VitaminC => profile.VitaminCMg,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Nutriente desconhecido.")
        };
    }
}

/// <summary>Condição "nutriente [operador] valor", ex.: proteína &gt; 100 (g).</summary>
public readonly record struct NutrientCondition(NutrientKind Nutrient, ComparisonOperator Operator, decimal Value)
{
    public bool IsMet(NutrientProfile profile)
    {
        decimal actual = profile.ValueIn(Nutrient);

        return Operator switch
        {
            ComparisonOperator.GreaterThan => actual > Value,
            ComparisonOperator.GreaterOrEqual => actual >= Value,
            ComparisonOperator.LessThan => actual < Value,
            ComparisonOperator.LessOrEqual => actual <= Value,
            _ => throw new ArgumentOutOfRangeException(nameof(Operator), Operator, "Operador desconhecido.")
        };
    }
}

/// <summary>Regras de filtragem do diário alimentar (puras, sem acesso a banco).</summary>
public static class FoodLogFilter
{
    /// <summary>
    /// Aplica, nesta ordem: (1) filtro de refeições (vazio = todas) e (2) condições de nutrientes (todas devem valer).
    /// Com <see cref="FilterScope.PerDay"/> a soma do dia considera apenas as refeições já filtradas.
    /// </summary>
    public static List<FoodLogEntry> Apply(
        IEnumerable<FoodLogEntry> entries,
        IReadOnlyCollection<MealType>? meals,
        IReadOnlyCollection<NutrientCondition>? conditions,
        FilterScope scope)
    {
        IEnumerable<FoodLogEntry> filtered = entries;

        if (meals is { Count: > 0 })
            filtered = filtered.Where(entry => meals.Contains(entry.Meal));

        List<FoodLogEntry> byMeal = filtered.ToList();

        if (conditions is not { Count: > 0 })
            return byMeal;

        if (scope == FilterScope.PerEntry)
        {
            return byMeal
                .Where(entry => AllMet(conditions, entry.GetNutrients()))
                .ToList();
        }

        return byMeal
            .GroupBy(entry => entry.Date)
            .Where(day => AllMet(conditions, NutrientProfile.Sum(day.Select(entry => entry.GetNutrients()))))
            .SelectMany(day => day)
            .ToList();
    }

    private static bool AllMet(IReadOnlyCollection<NutrientCondition> conditions, NutrientProfile profile)
    {
        foreach (NutrientCondition condition in conditions)
        {
            if (!condition.IsMet(profile))
                return false;
        }

        return true;
    }
}
