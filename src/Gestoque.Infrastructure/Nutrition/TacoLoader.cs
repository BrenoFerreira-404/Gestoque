using System.Reflection;
using System.Text.Json;
using Gestoque.Domain.Nutrition;

namespace Gestoque.Infrastructure.Nutrition;

/// <summary>
/// Carrega a TACO (4ª ed.) embutida no assembly. Os dados são gerados por
/// <c>tools/nutrition/Convert-Taco.ps1</c> e as medidas caseiras ficam em <c>taco-measures.json</c>.
/// </summary>
internal static class TacoLoader
{
    private const string FoodsResource = "Gestoque.Nutrition.taco.json";
    private const string MeasuresResource = "Gestoque.Nutrition.taco-measures.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static List<FoodItem> Load()
    {
        Assembly assembly = typeof(TacoLoader).Assembly;

        TacoDocument document = ReadResource<TacoDocument>(assembly, FoodsResource);
        MeasuresDocument measuresDocument = ReadResource<MeasuresDocument>(assembly, MeasuresResource);

        Dictionary<string, List<HouseholdMeasure>> measuresByFood = new(StringComparer.Ordinal);
        foreach (MeasuresEntry entry in measuresDocument.Foods)
        {
            measuresByFood[entry.Food] = entry.Measures
                .Select(measure => new HouseholdMeasure(measure.Name, measure.Grams))
                .ToList();
        }

        return document.Foods
            .Select(food =>
            {
                measuresByFood.TryGetValue(food.Name, out List<HouseholdMeasure>? measures);

                NutrientProfile per100g = new(
                    food.Kcal,
                    food.Protein,
                    food.Fat,
                    food.SatFat,
                    food.Carb,
                    food.Fiber,
                    food.Sodium,
                    food.Cholesterol,
                    food.Calcium,
                    food.Iron,
                    food.Potassium,
                    food.VitaminC);

                return new FoodItem(
                    $"taco-{food.Id}",
                    NutritionSource.Taco,
                    food.Name,
                    food.Category,
                    per100g,
                    food.HasMacros,
                    measures);
            })
            .ToList();
    }

    private static T ReadResource<T>(Assembly assembly, string resourceName)
    {
        using Stream stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Recurso embutido '{resourceName}' não encontrado no assembly {assembly.GetName().Name}.");

        return JsonSerializer.Deserialize<T>(stream, JsonOptions)
            ?? throw new InvalidOperationException($"Recurso '{resourceName}' está vazio ou inválido.");
    }

    private sealed class TacoDocument
    {
        public List<TacoFood> Foods { get; set; } = new();
    }

    private sealed class TacoFood
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public bool HasMacros { get; set; } = true;
        public decimal Kcal { get; set; }
        public decimal Protein { get; set; }
        public decimal Fat { get; set; }
        public decimal SatFat { get; set; }
        public decimal Carb { get; set; }
        public decimal Fiber { get; set; }
        public decimal Sodium { get; set; }
        public decimal Cholesterol { get; set; }
        public decimal Calcium { get; set; }
        public decimal Iron { get; set; }
        public decimal Potassium { get; set; }
        public decimal VitaminC { get; set; }
    }

    private sealed class MeasuresDocument
    {
        public List<MeasuresEntry> Foods { get; set; } = new();
    }

    private sealed class MeasuresEntry
    {
        public string Food { get; set; } = string.Empty;
        public List<MeasureItem> Measures { get; set; } = new();
    }

    private sealed class MeasureItem
    {
        public string Name { get; set; } = string.Empty;
        public decimal Grams { get; set; }
    }
}
