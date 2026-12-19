using System.Reflection;
using System.Text;
using Gestoque.Application.Common.Interfaces;
using Gestoque.Domain.Nutrition;
using Microsoft.Extensions.Logging;

namespace Gestoque.Infrastructure.Nutrition;

/// <summary>
/// Catálogo em memória das tabelas de composição de alimentos.
/// <list type="bullet">
/// <item>TACO (597 alimentos) e IBGE/POF 2008-2009 (1.971 alimentos e preparações, com medidas caseiras oficiais)
/// acompanham o sistema como recursos embutidos.</item>
/// <item>Sônia Tucunduva, Dietbox e TBCA são importadas pelo usuário em CSV (tela da calculadora ou arquivo em
/// <see cref="NutritionCatalogOptions.ResolveExternalTablesPath"/>): são obras protegidas por direitos autorais/licença
/// (TBCA é CC BY-NC-ND) e não podem ser redistribuídas junto com o código.</item>
/// </list>
/// Registrado como singleton. O conjunto de tabelas é um "snapshot" imutável trocado atomicamente, então leituras
/// concorrentes nunca veem uma importação pela metade.
/// </summary>
public sealed class NutritionCatalog : INutritionCatalog
{
    private const int MaxResults = 100;
    private const int MaxImportBytes = 10 * 1024 * 1024;

    private readonly NutritionCatalogOptions _options;
    private readonly ILogger<NutritionCatalog> _logger;
    private readonly object _gate = new();
    private IReadOnlyDictionary<NutritionSource, TableData>? _tables;

    public NutritionCatalog(NutritionCatalogOptions options, ILogger<NutritionCatalog> logger)
    {
        _options = options;
        _logger = logger;
    }

    private IReadOnlyDictionary<NutritionSource, TableData> Tables
    {
        get
        {
            IReadOnlyDictionary<NutritionSource, TableData>? tables = Volatile.Read(ref _tables);
            if (tables is not null)
                return tables;

            lock (_gate)
            {
                _tables ??= LoadTables();
                return _tables;
            }
        }
    }

    public IReadOnlyList<NutritionTableInfo> GetTables()
    {
        string externalPath = _options.ResolveExternalTablesPath();

        return NutritionSourceCatalog.All
            .Select(descriptor =>
            {
                TableData table = Tables[descriptor.Source];
                int foodCount = table.Foods.Count;

                string? notice;
                if (foodCount == 0)
                {
                    notice = $"Esta tabela não acompanha o sistema ({descriptor.LicenseReason}). " +
                             "Importe um arquivo CSV com os dados a que você tem acesso " +
                             $"(ou salve '{descriptor.FileName}' em '{externalPath}' e reinicie a aplicação).";
                }
                else if (!descriptor.IsBundled)
                {
                    notice = table.LoadedAt is { } loadedAt
                        ? $"Tabela importada de CSV em {loadedAt.ToLocalTime():dd/MM/yyyy HH:mm}."
                        : "Tabela importada de CSV.";
                }
                else
                {
                    notice = descriptor.LoadedNotice;
                }

                return new NutritionTableInfo(
                    descriptor.Source,
                    descriptor.Name,
                    descriptor.FullName,
                    descriptor.Description,
                    foodCount,
                    notice,
                    descriptor.IsBundled);
            })
            .ToList();
    }

    public IReadOnlyList<FoodItem> SearchFoods(NutritionSource source, string? term, int take)
    {
        int limit = Math.Clamp(take, 1, MaxResults);
        IReadOnlyList<IndexedFood> foods = Tables[source].Foods;
        string[] tokens = NutritionTextNormalizer.TokenizeQuery(term);

        if (tokens.Length == 0)
        {
            return foods
                .OrderBy(item => item.Food.Name, StringComparer.OrdinalIgnoreCase)
                .Take(limit)
                .Select(item => item.Food)
                .ToList();
        }

        return foods
            .Where(item => tokens.All(token => item.SearchText.Contains(token, StringComparison.Ordinal)))
            .Select(item => (item.Food, Rank: Rank(item, tokens)))
            .OrderBy(match => match.Rank)
            .ThenBy(match => match.Food.Name.Length)
            .ThenBy(match => match.Food.Name, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select(match => match.Food)
            .ToList();
    }

    public FoodItem? FindFood(NutritionSource source, string foodId)
    {
        return Tables[source].ById.TryGetValue(foodId, out FoodItem? food) ? food : null;
    }

    public NutritionImportResult Import(NutritionSource source, byte[] csvContent)
    {
        NutritionSourceDescriptor descriptor = GetImportableDescriptor(source);

        if (csvContent.Length == 0)
            return FailedImport("O arquivo está vazio.");
        if (csvContent.Length > MaxImportBytes)
            return FailedImport($"O arquivo excede {MaxImportBytes / (1024 * 1024)} MB.");

        // 1) Valida tudo em memória. Se o arquivo for inválido, a tabela atual NÃO é tocada.
        string text = NutritionCsvParser.DecodeText(csvContent);
        ParsedTable parsed = NutritionCsvParser.Parse(text, source, descriptor.FileCode);
        if (!parsed.Report.Succeeded)
            return parsed.Report;

        // 2) Persiste (para sobreviver a reinício) de forma atômica: grava em temporário e troca.
        string directory = _options.ResolveExternalTablesPath();
        string target = Path.Combine(directory, descriptor.FileName);
        string temp = target + ".tmp";
        DateTimeOffset now = DateTimeOffset.UtcNow;

        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            File.Move(temp, target, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(exception, "Falha ao gravar a tabela nutricional {Path}.", target);
            TryDelete(temp);
            return parsed.Report with
            {
                Error = $"A tabela é válida, mas não foi possível salvá-la em '{directory}': {exception.Message}"
            };
        }

        // 3) Publica o novo snapshot.
        lock (_gate)
        {
            Dictionary<NutritionSource, TableData> next = new(Tables) { [source] = new TableData(parsed.Foods, now) };
            _tables = next;
        }

        _logger.LogInformation(
            "Tabela nutricional {Table} importada: {Count} alimentos, {Skipped} linhas ignoradas.",
            descriptor.Name, parsed.Foods.Count, parsed.Report.SkippedCount);

        return parsed.Report;
    }

    public void RemoveImported(NutritionSource source)
    {
        NutritionSourceDescriptor descriptor = GetImportableDescriptor(source);
        string target = Path.Combine(_options.ResolveExternalTablesPath(), descriptor.FileName);

        if (File.Exists(target))
            File.Delete(target);

        lock (_gate)
        {
            Dictionary<NutritionSource, TableData> next = new(Tables) { [source] = new TableData(new List<FoodItem>(), null) };
            _tables = next;
        }

        _logger.LogInformation("Tabela nutricional {Table} removida.", descriptor.Name);
    }

    private static NutritionImportResult FailedImport(string error) =>
        new(0, 0, 0, 0, 0, Array.Empty<NutritionImportIssue>(), Array.Empty<NutritionImportIssue>(), error);

    private static NutritionSourceDescriptor GetImportableDescriptor(NutritionSource source)
    {
        NutritionSourceDescriptor descriptor = NutritionSourceCatalog.All.First(item => item.Source == source);
        if (descriptor.IsBundled)
            throw new InvalidOperationException($"A tabela {descriptor.Name} acompanha o sistema e não aceita importação.");

        return descriptor;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // melhor esforço: o temporário será sobrescrito na próxima importação.
        }
    }

    // 0 = nome começa com o primeiro termo; 1 = algum termo começa uma palavra; 2 = casa no meio.
    private static int Rank(IndexedFood item, string[] tokens)
    {
        if (item.NormalizedName.StartsWith(tokens[0], StringComparison.Ordinal))
            return 0;

        bool wordStart = tokens.Any(token => item.NormalizedWords.Any(word => word.StartsWith(token, StringComparison.Ordinal)));
        return wordStart ? 1 : 2;
    }

    private IReadOnlyDictionary<NutritionSource, TableData> LoadTables()
    {
        Dictionary<NutritionSource, TableData> tables = new();

        foreach (NutritionSourceDescriptor descriptor in NutritionSourceCatalog.All)
        {
            TableData table = descriptor.Source switch
            {
                NutritionSource.Taco => new TableData(TacoLoader.Load(), null),
                NutritionSource.Ibge => new TableData(LoadEmbeddedCsv(descriptor), null),
                _ => LoadExternal(descriptor)
            };

            tables[descriptor.Source] = table;
            _logger.LogInformation(
                "Tabela nutricional {Table} carregada com {Count} alimentos.", descriptor.Name, table.Foods.Count);
        }

        return tables;
    }

    private static List<FoodItem> LoadEmbeddedCsv(NutritionSourceDescriptor descriptor)
    {
        string resource = $"Gestoque.Nutrition.{descriptor.FileName}";
        using Stream stream = typeof(NutritionCatalog).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Recurso embutido '{resource}' não encontrado.");

        using MemoryStream buffer = new();
        stream.CopyTo(buffer);

        ParsedTable parsed = NutritionCsvParser.Parse(
            NutritionCsvParser.DecodeText(buffer.ToArray()), descriptor.Source, descriptor.FileCode);

        // Dado embutido inválido é bug de build/dados: falha cedo em vez de servir números errados.
        if (!parsed.Report.Succeeded || parsed.Report.SkippedCount > 0)
        {
            throw new InvalidOperationException(
                $"A tabela embutida {descriptor.Name} é inválida: {parsed.Report.Error ?? $"{parsed.Report.SkippedCount} linhas rejeitadas"}.");
        }

        return parsed.Foods;
    }

    private TableData LoadExternal(NutritionSourceDescriptor descriptor)
    {
        string path = Path.Combine(_options.ResolveExternalTablesPath(), descriptor.FileName);
        if (!File.Exists(path))
            return new TableData(new List<FoodItem>(), null);

        try
        {
            ParsedTable parsed = NutritionCsvParser.Parse(
                NutritionCsvParser.DecodeText(File.ReadAllBytes(path)), descriptor.Source, descriptor.FileCode);

            if (!parsed.Report.Succeeded)
            {
                _logger.LogWarning("Tabela nutricional {Path} ignorada: {Error}", path, parsed.Report.Error);
                return new TableData(new List<FoodItem>(), null);
            }

            if (parsed.Report.SkippedCount > 0)
            {
                _logger.LogWarning(
                    "Tabela nutricional {Path}: {Skipped} linhas ignoradas por erro de dados.", path, parsed.Report.SkippedCount);
            }

            return new TableData(parsed.Foods, new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(exception, "Não foi possível ler a tabela nutricional {Path}.", path);
            return new TableData(new List<FoodItem>(), null);
        }
    }

    private sealed record IndexedFood(FoodItem Food, string NormalizedName, string[] NormalizedWords, string SearchText);

    private sealed class TableData
    {
        public TableData(List<FoodItem> foods, DateTimeOffset? loadedAt)
        {
            LoadedAt = loadedAt;
            Foods = foods
                .Select(food =>
                {
                    string normalizedName = NutritionTextNormalizer.NormalizeForSearch(food.Name);
                    string[] words = NutritionTextNormalizer.TokenizeQuery(food.Name);
                    string searchText = $"{normalizedName} {NutritionTextNormalizer.NormalizeForSearch(food.Category)}";
                    return new IndexedFood(food, normalizedName, words, searchText);
                })
                .ToList();

            ById = foods.GroupBy(food => food.Id, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        }

        public DateTimeOffset? LoadedAt { get; }
        public IReadOnlyList<IndexedFood> Foods { get; }
        public IReadOnlyDictionary<string, FoodItem> ById { get; }
    }
}
