using Gestoque.Application.Common.Interfaces;
using Gestoque.Application.Features.Nutrition;
using Gestoque.Domain.Nutrition;
using Gestoque.Infrastructure.Nutrition;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gestoque.Tests;

public class NutritionDomainTests
{
    private static FoodItem CreateCheese()
    {
        // 25 g de carboidrato por 100 g; fatia de 20 g => 5 g de carboidrato por fatia.
        return new FoodItem(
            "test-queijo",
            NutritionSource.Taco,
            "Queijo teste",
            "Leite e derivados",
            new NutrientProfile(300m, 20m, 25m, 15m, 25m, 0m, 600m, 80m, 700m, 0.5m, 90m, 0m),
            hasMacronutrientData: true,
            measures: new[] { new HouseholdMeasure("fatia", 20m) });
    }

    [Fact]
    public void ThreeSlicesOfCheese_ShouldSumCarbohydratesPerPortion()
    {
        FoodItem cheese = CreateCheese();

        decimal grams = cheese.ResolveGrams(3m, "fatia");
        NutrientProfile intake = cheese.ForGrams(grams);

        Assert.Equal(60m, grams);
        Assert.Equal(15m, intake.CarbohydrateG); // 3 fatias x 5 g
        Assert.Equal(180m, intake.EnergyKcal);
        Assert.Equal(12m, intake.ProteinG);
    }

    [Fact]
    public void ResolveGrams_WithoutMeasure_ShouldTreatQuantityAsGrams()
    {
        Assert.Equal(150m, CreateCheese().ResolveGrams(150m, null));
        Assert.Equal(150m, CreateCheese().ResolveGrams(150m, "  "));
    }

    [Fact]
    public void ResolveGrams_ShouldMatchMeasureIgnoringCase()
    {
        Assert.Equal(40m, CreateCheese().ResolveGrams(2m, "FATIA"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ResolveGrams_WithNonPositiveQuantity_ShouldThrow(int quantity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateCheese().ResolveGrams(quantity, "fatia"));
    }

    [Fact]
    public void ResolveGrams_WithUnknownMeasure_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() => CreateCheese().ResolveGrams(1m, "xícara"));
    }

    [Fact]
    public void NutrientProfile_Sum_ShouldAddAllNutrients()
    {
        NutrientProfile a = new(100m, 1m, 2m, 3m, 4m, 5m, 6m, 7m, 8m, 9m, 10m, 11m);
        NutrientProfile b = new(10m, 1m, 1m, 1m, 1m, 1m, 1m, 1m, 1m, 1m, 1m, 1m);

        NutrientProfile total = NutrientProfile.Sum(new[] { a, b });

        Assert.Equal(new NutrientProfile(110m, 2m, 3m, 4m, 5m, 6m, 7m, 8m, 9m, 10m, 11m, 12m), total);
    }

    [Fact]
    public void MacroEnergyDistribution_ShouldUseAtwaterFactors()
    {
        // 10 g P (40 kcal) + 10 g C (40 kcal) + 20/9 g G (20 kcal) => 40% / 40% / 20%.
        NutrientProfile profile = new(0m, 10m, 20m / 9m, 0m, 10m, 0m, 0m, 0m, 0m, 0m, 0m, 0m);

        (decimal protein, decimal carbohydrate, decimal fat) = profile.MacroEnergyDistribution();

        Assert.Equal(40m, Math.Round(protein, 6));
        Assert.Equal(40m, Math.Round(carbohydrate, 6));
        Assert.Equal(20m, Math.Round(fat, 6));
        Assert.Equal((0m, 0m, 0m), NutrientProfile.Zero.MacroEnergyDistribution());
    }
}

public class NutritionCatalogTests : IDisposable
{
    private readonly string _externalPath = Path.Combine(Path.GetTempPath(), "gestoque-nutrition-" + Guid.NewGuid().ToString("N"));

    public NutritionCatalogTests()
    {
        Directory.CreateDirectory(_externalPath);
    }

    public void Dispose()
    {
        if (Directory.Exists(_externalPath))
            Directory.Delete(_externalPath, recursive: true);
    }

    private NutritionCatalog CreateCatalog()
    {
        return new NutritionCatalog(
            new NutritionCatalogOptions { ExternalTablesPath = _externalPath },
            NullLogger<NutritionCatalog>.Instance);
    }

    [Fact]
    public void GetTables_ShouldExposeFiveSources_TacoAndIbgeBundled()
    {
        IReadOnlyList<NutritionTableInfo> tables = CreateCatalog().GetTables();

        Assert.Equal(5, tables.Count);

        NutritionTableInfo taco = tables.Single(t => t.Source == NutritionSource.Taco);
        Assert.True(taco.IsAvailable);
        Assert.True(taco.IsBundled);
        Assert.Equal(597, taco.FoodCount);

        NutritionTableInfo ibge = tables.Single(t => t.Source == NutritionSource.Ibge);
        Assert.True(ibge.IsAvailable);
        Assert.True(ibge.IsBundled);
        Assert.Equal(1970, ibge.FoodCount);

        foreach (NutritionTableInfo external in tables.Where(t => t.Source is NutritionSource.SoniaTucunduva or NutritionSource.Dietbox or NutritionSource.Tbca))
        {
            Assert.False(external.IsAvailable);
            Assert.True(external.CanImport);
            Assert.Contains(_externalPath, external.Notice);
        }
    }
    [Fact]
    public void Taco_ShouldContainOfficialValues()
    {
        FoodItem? rice = CreateCatalog().FindFood(NutritionSource.Taco, "taco-1");

        Assert.NotNull(rice);
        Assert.Equal("Arroz, integral, cozido", rice!.Name);
        Assert.Equal(123.5m, rice.Per100g.EnergyKcal);
        Assert.Equal(2.59m, rice.Per100g.ProteinG);
        Assert.Equal(25.81m, rice.Per100g.CarbohydrateG);
    }

    [Fact]
    public void Taco_FoodIds_ShouldBeUnique()
    {
        IReadOnlyList<FoodItem> all = CreateCatalog().SearchFoods(NutritionSource.Taco, null, 100);
        Assert.Equal(100, all.Select(f => f.Id).Distinct().Count());
    }

    [Fact]
    public void Taco_HouseholdMeasures_ShouldAllResolveToExistingFoods()
    {
        NutritionCatalog catalog = CreateCatalog();

        // Garante que nenhuma entrada de taco-measures.json ficou órfã por erro de digitação.
        string json = File.ReadAllText(FindMeasuresFile());
        System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(json);
        List<string> names = document.RootElement.GetProperty("foods").EnumerateArray()
            .Select(item => item.GetProperty("food").GetString()!)
            .ToList();

        Assert.NotEmpty(names);
        foreach (string name in names)
        {
            FoodItem? food = catalog.SearchFoods(NutritionSource.Taco, name, 100)
                .FirstOrDefault(item => item.Name == name);

            Assert.True(food is not null, $"Medida caseira órfã: '{name}' não existe na TACO.");
            Assert.NotEmpty(food!.Measures);
        }
    }

    [Theory]
    [InlineData("feijao carioca")]
    [InlineData("FEIJÃO CARIOCA")]
    [InlineData("carioca feijão")]
    public void Search_ShouldIgnoreAccentsCaseAndTermOrder(string term)
    {
        IReadOnlyList<FoodItem> results = CreateCatalog().SearchFoods(NutritionSource.Taco, term, 10);

        Assert.Contains(results, food => food.Name == "Feijão, carioca, cozido");
    }

    [Theory]
    [InlineData("mussarela")]
    [InlineData("muçarela")]
    [InlineData("mozarela")]
    public void Search_ShouldResolveMozzarellaSpellings(string term)
    {
        IReadOnlyList<FoodItem> results = CreateCatalog().SearchFoods(NutritionSource.Taco, term, 5);

        Assert.Equal("Queijo, mozarela", results.First().Name);
    }

    [Fact]
    public void Search_ShouldRankNamePrefixFirstAndRespectLimit()
    {
        IReadOnlyList<FoodItem> results = CreateCatalog().SearchFoods(NutritionSource.Taco, "queijo", 3);

        Assert.Equal(3, results.Count);
        Assert.All(results, food => Assert.StartsWith("Queijo", food.Name));
    }

    [Fact]
    public void Search_WithNoMatch_ShouldReturnEmpty()
    {
        Assert.Empty(CreateCatalog().SearchFoods(NutritionSource.Taco, "zzzxxyy", 10));
    }

    [Fact]
    public void Taco_FoodsWithoutMacronutrients_ShouldBeFlagged()
    {
        FoodItem? milk = CreateCatalog().SearchFoods(NutritionSource.Taco, "leite de vaca integral", 20)
            .FirstOrDefault(food => food.Name == "Leite, de vaca, integral");

        Assert.NotNull(milk);
        Assert.False(milk!.HasMacronutrientData);
    }

    [Fact]
    public void ExternalCsv_ShouldLoadWithSemicolonDecimalCommaAndMeasures()
    {
        File.WriteAllText(
            Path.Combine(_externalPath, "tbca.csv"),
            "id;nome;categoria;kcal;proteína;lipídios;carboidrato;sódio;medidas\n" +
            "7;Queijo teste;Laticínios;330,5;22,6;25;3,1;\"600\";fatia:15|colher de sopa:12,5\n" +
            "8;Alimento em análise;Outros;*;*;*;*;*;\n" +
            ";;;;;;;;\n");

        NutritionCatalog catalog = CreateCatalog();
        NutritionTableInfo table = catalog.GetTables().Single(t => t.Source == NutritionSource.Tbca);

        Assert.True(table.IsAvailable);
        Assert.Equal(2, table.FoodCount);

        FoodItem cheese = catalog.FindFood(NutritionSource.Tbca, "tbca-7")!;
        Assert.Equal(330.5m, cheese.Per100g.EnergyKcal);
        Assert.Equal(22.6m, cheese.Per100g.ProteinG);
        Assert.Equal(600m, cheese.Per100g.SodiumMg);
        Assert.True(cheese.HasMacronutrientData);
        Assert.Equal(new[] { 15m, 12.5m }, cheese.Measures.Select(m => m.Grams).ToArray());

        FoodItem unknown = catalog.FindFood(NutritionSource.Tbca, "tbca-8")!;
        Assert.False(unknown.HasMacronutrientData);
    }

    [Fact]
    public void ExternalCsv_WithoutNameColumn_ShouldBeIgnored()
    {
        File.WriteAllText(Path.Combine(_externalPath, "tbca.csv"), "id,kcal\n1,100\n");

        Assert.False(CreateCatalog().GetTables().Single(t => t.Source == NutritionSource.Tbca).IsAvailable);
    }

    // ---------- IBGE embutida ----------

    [Fact]
    public void Ibge_ShouldContainOfficialValuesAndMeasures()
    {
        NutritionCatalog catalog = CreateCatalog();

        FoodItem rice = catalog.FindFood(NutritionSource.Ibge, "ibge-6300101-99")!;
        Assert.Equal("Arroz (polido, parboilizado)", rice.Name);
        Assert.Equal(135.6229m, rice.Per100g.EnergyKcal);
        Assert.Equal(2.4961m, rice.Per100g.ProteinG);
        Assert.Equal(27.7849m, rice.Per100g.CarbohydrateG);
        Assert.Equal(25m, rice.Measures.Single(m => m.Name == "colher de sopa").Grams);
        Assert.Equal("Cereais e leguminosas", rice.Category);
    }

    [Fact]
    public void Ibge_Search_ShouldFindMozzarellaBySpellingVariants()
    {
        NutritionCatalog catalog = CreateCatalog();

        foreach (string term in new[] { "mussarela", "muçarela", "mozarela" })
        {
            FoodItem first = catalog.SearchFoods(NutritionSource.Ibge, "queijo " + term, 5).First();
            Assert.Equal("Queijo muçarela", first.Name);
            Assert.Equal(20m, first.Measures.Single(m => m.Name == "fatia").Grams);
        }
    }

    [Fact]
    public void Ibge_AllFoods_ShouldHaveValidIdsAndPlausibleValues()
    {
        IReadOnlyList<FoodItem> all = CreateCatalog().SearchFoods(NutritionSource.Ibge, "a", 100);
        Assert.Equal(100, all.Count);

        // O catálogo recusa dados embutidos inválidos ao carregar; aqui reforça a faixa física dos valores.
        NutritionCatalog catalog = CreateCatalog();
        foreach (string letter in new[] { "a", "e", "o" })
        {
            foreach (FoodItem food in catalog.SearchFoods(NutritionSource.Ibge, letter, 100))
            {
                Assert.InRange(food.Per100g.EnergyKcal, 0m, 950m);
                Assert.InRange(food.Per100g.ProteinG + food.Per100g.FatG + food.Per100g.CarbohydrateG, 0m, 105m);
            }
        }
    }

    // ---------- Importação de CSV (Tucunduva, Dietbox, TBCA) ----------

    private const string ValidCsv =
        "nome;categoria;kcal;proteina;lipidios;carboidrato;medidas\n" +
        "Pão teste;Panificados;265;9;3,2;49;fatia:25|unidade:50\n" +
        "Queijo teste;Laticínios;330;22;25;3;fatia:15\n";

    [Fact]
    public void Import_ValidCsv_ShouldPublishTablePersistFileAndReloadAfterRestart()
    {
        NutritionCatalog catalog = CreateCatalog();

        NutritionImportResult result = catalog.Import(NutritionSource.Dietbox, System.Text.Encoding.UTF8.GetBytes(ValidCsv));

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.ImportedFoods);
        Assert.Equal(2, result.FoodsWithMeasures);
        Assert.Equal(0, result.SkippedCount);
        Assert.Equal(2, catalog.GetTables().Single(t => t.Source == NutritionSource.Dietbox).FoodCount);
        Assert.Equal("Pão teste", catalog.SearchFoods(NutritionSource.Dietbox, "pao", 5).Single().Name);
        Assert.True(File.Exists(Path.Combine(_externalPath, "dietbox.csv")));

        // "Reinício": um catálogo novo lê o arquivo gravado.
        NutritionCatalog restarted = CreateCatalog();
        Assert.Equal(2, restarted.GetTables().Single(t => t.Source == NutritionSource.Dietbox).FoodCount);
    }

    [Fact]
    public void Import_InvalidFile_ShouldKeepPreviousTableUntouched()
    {
        NutritionCatalog catalog = CreateCatalog();
        catalog.Import(NutritionSource.Tbca, System.Text.Encoding.UTF8.GetBytes(ValidCsv));

        NutritionImportResult bad = catalog.Import(NutritionSource.Tbca, System.Text.Encoding.UTF8.GetBytes("coluna;outra\n1;2\n"));

        Assert.False(bad.Succeeded);
        Assert.Contains("nome", bad.Error);
        Assert.Equal(2, catalog.GetTables().Single(t => t.Source == NutritionSource.Tbca).FoodCount);
        Assert.Equal(2, CreateCatalog().GetTables().Single(t => t.Source == NutritionSource.Tbca).FoodCount);
    }

    [Fact]
    public void Import_ShouldRejectBadRowsWithReasonsAndKeepGoodOnes()
    {
        string csv =
            "id;nome;kcal;proteina;lipidios;carboidrato\n" +
            "1;Bom;100;5;2;15\n" +                 // ok
            "2;Texto inválido;abc;1;1;1\n" +       // valor não numérico
            "3;Kcal impossível;5000;1;1;1\n" +     // > 950 kcal/100 g
            "4;Macros impossíveis;400;60;40;30\n" + // soma 130 g/100 g
            "5;;100;1;1;1\n" +                     // sem nome
            "1;Id repetido;100;1;1;1\n";           // id duplicado

        NutritionImportResult result = CreateCatalog().Import(NutritionSource.SoniaTucunduva, System.Text.Encoding.UTF8.GetBytes(csv));

        Assert.True(result.Succeeded);
        Assert.Equal(6, result.TotalRows);
        Assert.Equal(1, result.ImportedFoods);
        Assert.Equal(5, result.SkippedCount);
        Assert.Contains(result.Skipped, i => i.Line == 3 && i.Message.Contains("abc"));
        Assert.Contains(result.Skipped, i => i.Line == 4 && i.Message.Contains("impossível"));
        Assert.Contains(result.Skipped, i => i.Line == 5 && i.Message.Contains("impossível"));
        Assert.Contains(result.Skipped, i => i.Line == 6 && i.Message.Contains("sem nome"));
        Assert.Contains(result.Skipped, i => i.Line == 7 && i.Message.Contains("repetido"));
    }

    [Fact]
    public void Import_ShouldWarnWhenEnergyDoesNotMatchMacros()
    {
        string csv = "nome;kcal;proteina;lipidios;carboidrato\nSuspeito;50;30;20;40\nCoerente;300;10;10;40\n";

        NutritionImportResult result = CreateCatalog().Import(NutritionSource.Tbca, System.Text.Encoding.UTF8.GetBytes(csv));

        Assert.Equal(2, result.ImportedFoods);
        Assert.Equal(1, result.WarningCount);
        Assert.Contains("Suspeito", result.Warnings.Single().Message);
    }

    [Fact]
    public void Import_ShouldDecodeExcelLatin1Csv()
    {
        byte[] latin1 = System.Text.Encoding.Latin1.GetBytes("nome;kcal;proteina;lipidios;carboidrato\nPão de açúcar;250;8;3;48\n");

        NutritionCatalog catalog = CreateCatalog();
        NutritionImportResult result = catalog.Import(NutritionSource.Dietbox, latin1);

        Assert.True(result.Succeeded);
        Assert.Equal("Pão de açúcar", catalog.SearchFoods(NutritionSource.Dietbox, "acucar", 5).Single().Name);
    }

    [Fact]
    public void Import_ShouldAcceptCommaDelimitedFilesWithQuotes()
    {
        string csv = "nome,kcal,protein,fat,carbohydrate\n\"Arroz, cozido\",128,2.5,0.2,28.1\n";

        NutritionCatalog catalog = CreateCatalog();
        Assert.True(catalog.Import(NutritionSource.Tbca, System.Text.Encoding.UTF8.GetBytes(csv)).Succeeded);
        Assert.Equal("Arroz, cozido", catalog.SearchFoods(NutritionSource.Tbca, "arroz", 5).Single().Name);
    }

    [Fact]
    public void Import_EmptyOrHeaderOnly_ShouldFail()
    {
        NutritionCatalog catalog = CreateCatalog();

        Assert.False(catalog.Import(NutritionSource.Tbca, Array.Empty<byte>()).Succeeded);
        Assert.False(catalog.Import(NutritionSource.Tbca, System.Text.Encoding.UTF8.GetBytes("nome;kcal\n")).Succeeded);
    }

    [Theory]
    [InlineData(NutritionSource.Taco)]
    [InlineData(NutritionSource.Ibge)]
    public void Import_IntoBundledTable_ShouldThrow(NutritionSource source)
    {
        Assert.Throws<InvalidOperationException>(() =>
            CreateCatalog().Import(source, System.Text.Encoding.UTF8.GetBytes(ValidCsv)));
    }

    [Fact]
    public void RemoveImported_ShouldDeleteFileAndEmptyTable()
    {
        NutritionCatalog catalog = CreateCatalog();
        catalog.Import(NutritionSource.Dietbox, System.Text.Encoding.UTF8.GetBytes(ValidCsv));

        catalog.RemoveImported(NutritionSource.Dietbox);

        Assert.False(catalog.GetTables().Single(t => t.Source == NutritionSource.Dietbox).IsAvailable);
        Assert.False(File.Exists(Path.Combine(_externalPath, "dietbox.csv")));
    }

    [Fact]
    public void Import_ShouldBeSafeUnderConcurrentSearches()
    {
        NutritionCatalog catalog = CreateCatalog();
        byte[] content = System.Text.Encoding.UTF8.GetBytes(ValidCsv);

        Parallel.For(0, 40, i =>
        {
            if (i % 4 == 0)
                catalog.Import(NutritionSource.Tbca, content);
            else
                catalog.SearchFoods(NutritionSource.Taco, "queijo", 5);
        });

        Assert.Equal(2, catalog.GetTables().Single(t => t.Source == NutritionSource.Tbca).FoodCount);
    }
    private static string FindMeasuresFile()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "src", "Gestoque.Infrastructure", "Nutrition", "Data", "taco-measures.json");
            if (File.Exists(candidate))
                return candidate;
            directory = directory.Parent;
        }

        throw new FileNotFoundException("taco-measures.json não encontrado a partir de " + AppContext.BaseDirectory);
    }
}

public class NutritionHandlerTests
{
    private static NutritionCatalog CreateCatalog()
    {
        return new NutritionCatalog(
            new NutritionCatalogOptions { ExternalTablesPath = Path.Combine(Path.GetTempPath(), "gestoque-nutrition-none") },
            NullLogger<NutritionCatalog>.Instance);
    }

    [Fact]
    public async Task Calculate_ShouldMultiplyMeasuresAndSumPerMealAndDay()
    {
        NutritionCatalog catalog = CreateCatalog();
        FoodItem cheese = catalog.SearchFoods(NutritionSource.Taco, "queijo mozarela", 1).Single();
        FoodItem bread = catalog.SearchFoods(NutritionSource.Taco, "pao trigo frances", 1).Single();

        CalculateNutritionQueryHandler handler = new(catalog);
        NutritionResultDto result = await handler.Handle(
            new CalculateNutritionQuery(
                NutritionSource.Taco,
                new List<MealEntryInput>
                {
                    new(cheese.Id, 3m, "fatia", MealType.CafeDaManha),   // 3 x 20 g (IBGE) = 60 g de queijo
                    new(bread.Id, 1m, "unidade", MealType.CafeDaManha),  // 50 g de pão
                    new(bread.Id, 100m, null, MealType.Jantar)           // 100 g de pão
                }),
            CancellationToken.None);

        decimal expectedCheeseCarb = cheese.Per100g.CarbohydrateG * 0.60m;
        decimal expectedBreadCarb = bread.Per100g.CarbohydrateG * 1.5m; // 50 g + 100 g

        Assert.Equal(3, result.Entries.Count);
        Assert.Equal(60m, result.Entries[0].Grams);
        Assert.Equal(Math.Round(expectedCheeseCarb + expectedBreadCarb, 2, MidpointRounding.AwayFromZero), result.Total.CarbohydrateG);

        Assert.Equal(2, result.Meals.Count);
        Assert.Equal(MealType.CafeDaManha, result.Meals[0].Meal);
        Assert.Equal(MealType.Jantar, result.Meals[1].Meal);
        Assert.Equal(
            Math.Round(bread.Per100g.CarbohydrateG, 2, MidpointRounding.AwayFromZero),
            result.Meals[1].Nutrients.CarbohydrateG);
        Assert.Empty(result.Warnings);
        Assert.Equal(100m, Math.Round(result.Macros.ProteinPercent + result.Macros.CarbohydratePercent + result.Macros.FatPercent, 0));
    }

    [Fact]
    public async Task Calculate_WithNoEntries_ShouldReturnZeros()
    {
        CalculateNutritionQueryHandler handler = new(CreateCatalog());

        NutritionResultDto result = await handler.Handle(
            new CalculateNutritionQuery(NutritionSource.Taco, new List<MealEntryInput>()), CancellationToken.None);

        Assert.Empty(result.Entries);
        Assert.Equal(0m, result.Total.EnergyKcal);
        Assert.Equal(0m, result.Macros.ProteinPercent);
    }

    [Fact]
    public async Task Calculate_WithUnknownFood_ShouldThrowKeyNotFound()
    {
        CalculateNutritionQueryHandler handler = new(CreateCatalog());

        await Assert.ThrowsAsync<KeyNotFoundException>(() => handler.Handle(
            new CalculateNutritionQuery(
                NutritionSource.Taco,
                new List<MealEntryInput> { new("taco-99999", 100m, null, MealType.Almoco) }),
            CancellationToken.None));
    }

    [Fact]
    public async Task Calculate_WithFoodWithoutMacros_ShouldWarn()
    {
        NutritionCatalog catalog = CreateCatalog();
        FoodItem milk = catalog.SearchFoods(NutritionSource.Taco, "leite de vaca integral", 20)
            .First(food => food.Name == "Leite, de vaca, integral");

        NutritionResultDto result = await new CalculateNutritionQueryHandler(catalog).Handle(
            new CalculateNutritionQuery(
                NutritionSource.Taco,
                new List<MealEntryInput> { new(milk.Id, 200m, null, MealType.CafeDaManha) }),
            CancellationToken.None);

        string warning = Assert.Single(result.Warnings);
        Assert.Contains("Leite, de vaca, integral", warning);
        Assert.False(result.Entries[0].HasMacronutrientData);
    }

    [Fact]
    public async Task SearchFoods_ShouldReturnMeasuresInSummary()
    {
        NutritionCatalog catalog = CreateCatalog();

        List<FoodSummaryDto> foods = await new SearchFoodsQueryHandler(catalog).Handle(
            new SearchFoodsQuery(NutritionSource.Taco, "queijo mozarela", 5), CancellationToken.None);

        FoodSummaryDto cheese = foods.First();
        Assert.Equal("Queijo, mozarela", cheese.Name);
        Assert.Contains(cheese.Measures, measure => measure.Name == "fatia" && measure.Grams == 20m);
    }

    [Fact]
    public async Task GetTables_ShouldMapAllSources()
    {
        List<NutritionTableDto> tables = await new GetNutritionTablesQueryHandler(CreateCatalog()).Handle(
            new GetNutritionTablesQuery(), CancellationToken.None);

        Assert.Equal(
            new[] { "TACO", "IBGE", "Sônia Tucunduva", "Dietbox", "TBCA" },
            tables.Select(table => table.Name).ToArray());
    }

    [Fact]
    public async Task Calculate_WithIbgeTable_ShouldUseOfficialHouseholdMeasure()
    {
        NutritionCatalog catalog = CreateCatalog();
        FoodItem cheese = catalog.SearchFoods(NutritionSource.Ibge, "queijo mussarela", 1).Single();

        NutritionResultDto result = await new CalculateNutritionQueryHandler(catalog).Handle(
            new CalculateNutritionQuery(
                NutritionSource.Ibge,
                new List<MealEntryInput> { new(cheese.Id, 3m, "fatia", MealType.CafeDaManha) }), // 3 x 20 g = 60 g
            CancellationToken.None);

        Assert.Equal("IBGE", result.SourceName);
        Assert.Equal(60m, result.Entries.Single().Grams);
        Assert.Equal(190.8m, result.Total.EnergyKcal);       // 318 kcal x 0,6
        Assert.Equal(1.48m, result.Total.CarbohydrateG);     // 2,47 g x 0,6
    }

    [Fact]
    public async Task ImportAndRemoveHandlers_ShouldRoundTripThroughCatalog()
    {
        NutritionCatalog catalog = new(
            new NutritionCatalogOptions { ExternalTablesPath = Path.Combine(Path.GetTempPath(), "gestoque-nutrition-" + Guid.NewGuid().ToString("N")) },
            NullLogger<NutritionCatalog>.Instance);
        byte[] csv = System.Text.Encoding.UTF8.GetBytes("nome;kcal;proteina;lipidios;carboidrato;medidas\nQueijo X;330;22;25;3;fatia:15\n");

        NutritionImportResultDto imported = await new ImportNutritionTableCommandHandler(catalog)
            .Handle(new ImportNutritionTableCommand(NutritionSource.Tbca, csv), CancellationToken.None);

        Assert.True(imported.Succeeded);
        Assert.Equal(1, imported.ImportedFoods);

        List<NutritionTableDto> tables = await new GetNutritionTablesQueryHandler(catalog)
            .Handle(new GetNutritionTablesQuery(), CancellationToken.None);
        Assert.True(tables.Single(t => t.Source == NutritionSource.Tbca).IsAvailable);

        await new RemoveNutritionTableCommandHandler(catalog)
            .Handle(new RemoveNutritionTableCommand(NutritionSource.Tbca), CancellationToken.None);

        tables = await new GetNutritionTablesQueryHandler(catalog).Handle(new GetNutritionTablesQuery(), CancellationToken.None);
        Assert.False(tables.Single(t => t.Source == NutritionSource.Tbca).IsAvailable);
    }}




