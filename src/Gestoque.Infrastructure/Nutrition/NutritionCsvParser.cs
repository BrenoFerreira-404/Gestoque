using System.Globalization;
using System.Text;
using Gestoque.Application.Common.Interfaces;
using Gestoque.Domain.Nutrition;

namespace Gestoque.Infrastructure.Nutrition;

internal sealed record ParsedTable(List<FoodItem> Foods, NutritionImportResult Report);

/// <summary>
/// Lê e VALIDA tabelas nutricionais em CSV (valores por 100 g).
/// <para>
/// Formato: separador ';', ',' ou TAB (detectado); decimais com vírgula ou ponto; cabeçalhos em português ou inglês.
/// Colunas: <c>nome</c> (obrigatória), <c>id</c>, <c>categoria</c>, <c>kcal</c>, <c>proteina</c>, <c>lipidios</c>,
/// <c>gordura_saturada</c>, <c>carboidrato</c>, <c>fibra</c>, <c>sodio</c>, <c>colesterol</c>, <c>calcio</c>, <c>ferro</c>,
/// <c>potassio</c>, <c>vitamina_c</c> e <c>medidas</c> (<c>fatia:15|colher de sopa:12,5</c>).
/// </para>
/// <para>
/// Confiabilidade: "NA", "Tr", "*", "-" e células vazias significam "não informado" (valem 0). Texto numérico
/// inválido, linha sem nome, id repetido ou valor impossível (energia &gt; 950 kcal/100 g, macros &gt; 110 g/100 g)
/// ELIMINAM a linha e aparecem no relatório; inconsistências suspeitas (energia x macros) geram apenas aviso.
/// </para>
/// </summary>
internal static class NutritionCsvParser
{
    public const int MaxRows = 50_000;
    private const int MaxListedIssues = 50;
    private const decimal MaxKcalPer100g = 950m;
    private const decimal MaxMacroGramsPer100g = 110m;
    private const decimal EnergyToleranceRatio = 0.40m;
    private const decimal EnergyToleranceFloorKcal = 30m;

    private static readonly Dictionary<string, string> HeaderAliases = BuildAliases();

    /// <summary>
    /// Decodifica bytes de CSV: UTF-8 (com ou sem BOM) e, se inválido, ISO-8859-1 — o "CSV" padrão do Excel
    /// em português do Brasil, que preserva os acentos.
    /// </summary>
    public static string DecodeText(byte[] content)
    {
        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(content)
                .TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(content);
        }
    }

    public static ParsedTable Parse(string text, NutritionSource source, string idPrefix)
    {
        List<FoodItem> foods = new();
        IssueLog skipped = new();
        IssueLog warnings = new();

        string[] lines = text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
        int firstLine = Array.FindIndex(lines, line => !string.IsNullOrWhiteSpace(line));
        if (firstLine < 0 || lines.Length - firstLine < 2)
            return Failed("O arquivo está vazio ou só tem o cabeçalho.");

        char delimiter = DetectDelimiter(lines[firstLine]);
        Dictionary<string, int> columns = MapColumns(SplitLine(lines[firstLine], delimiter));

        if (!columns.ContainsKey("name"))
        {
            return Failed("Coluna obrigatória 'nome' (ou 'alimento'/'descricao') não encontrada no cabeçalho. " +
                          "Colunas lidas: " + string.Join(", ", SplitLine(lines[firstLine], delimiter).Select(h => h.Trim())) + ".");
        }

        if (!columns.Keys.Any(key => key is "kcal" or "protein" or "fat" or "carb"))
        {
            return Failed("O cabeçalho não tem nenhuma coluna de macronutriente " +
                          "(kcal, proteina, lipidios ou carboidrato).");
        }

        HashSet<string> usedIds = new(StringComparer.Ordinal);
        int totalRows = 0;

        for (int index = firstLine + 1; index < lines.Length; index++)
        {
            if (string.IsNullOrWhiteSpace(lines[index]))
                continue;

            int lineNumber = index + 1;
            totalRows++;
            if (totalRows > MaxRows)
                return Failed($"O arquivo tem mais de {MaxRows:N0} linhas.");

            List<string> cells = SplitLine(lines[index], delimiter);
            string name = Cell(cells, columns, "name").Trim();
            if (name.Length == 0)
            {
                skipped.Add(lineNumber, "alimento sem nome.");
                continue;
            }

            if (!TryReadNumbers(cells, columns, lineNumber, skipped, out Dictionary<string, decimal?> values))
                continue;

            decimal? kcal = values["kcal"], protein = values["protein"], fat = values["fat"], carb = values["carb"];

            if ((kcal ?? 0m) > MaxKcalPer100g)
            {
                skipped.Add(lineNumber, $"'{name}': energia de {kcal:0.##} kcal/100 g é impossível (máx. {MaxKcalPer100g:0}). Valores estão por 100 g?");
                continue;
            }

            decimal macroGrams = (protein ?? 0m) + (fat ?? 0m) + (carb ?? 0m);
            if (macroGrams > MaxMacroGramsPer100g)
            {
                skipped.Add(lineNumber, $"'{name}': proteína + lipídios + carboidrato somam {macroGrams:0.#} g em 100 g (impossível). Valores estão por 100 g?");
                continue;
            }

            string rawId = Cell(cells, columns, "id").Trim();
            string id = $"{idPrefix}-{(rawId.Length == 0 ? (index - firstLine).ToString(CultureInfo.InvariantCulture) : rawId)}";
            if (!usedIds.Add(id))
            {
                skipped.Add(lineNumber, $"'{name}': id '{rawId}' repetido.");
                continue;
            }

            NutrientProfile per100g = new(
                kcal ?? 0m,
                protein ?? 0m,
                fat ?? 0m,
                values["satfat"] ?? 0m,
                carb ?? 0m,
                values["fiber"] ?? 0m,
                values["sodium"] ?? 0m,
                values["cholesterol"] ?? 0m,
                values["calcium"] ?? 0m,
                values["iron"] ?? 0m,
                values["potassium"] ?? 0m,
                values["vitaminc"] ?? 0m);

            bool hasMacros = kcal.HasValue || protein.HasValue || fat.HasValue || carb.HasValue;

            if (kcal is > 0m && hasMacros && (protein.HasValue || fat.HasValue || carb.HasValue))
            {
                decimal expected = (per100g.ProteinG * 4m) + (per100g.CarbohydrateG * 4m) + (per100g.FatG * 9m);
                decimal tolerance = Math.Max(EnergyToleranceFloorKcal, expected * EnergyToleranceRatio);
                if (Math.Abs(kcal.Value - expected) > tolerance && expected > 0m)
                {
                    warnings.Add(lineNumber,
                        $"'{name}': energia {kcal:0.#} kcal não bate com os macros (≈ {expected:0.#} kcal). Confira os valores.");
                }
            }

            List<HouseholdMeasure> measures = ParseMeasures(Cell(cells, columns, "measures"), name, lineNumber, warnings);

            foods.Add(new FoodItem(
                id,
                source,
                name,
                Cell(cells, columns, "category").Trim(),
                per100g,
                hasMacros,
                measures));
        }

        NutritionImportResult report = new(
            totalRows,
            foods.Count,
            foods.Count(food => food.Measures.Count > 0),
            skipped.Count,
            warnings.Count,
            skipped.Items,
            warnings.Items,
            foods.Count == 0 ? "Nenhuma linha válida foi encontrada. Veja os motivos abaixo." : null);

        return new ParsedTable(foods, report);
    }

    private static ParsedTable Failed(string error) => new(
        new List<FoodItem>(),
        new NutritionImportResult(0, 0, 0, 0, 0,
            Array.Empty<NutritionImportIssue>(), Array.Empty<NutritionImportIssue>(), error));

    /// <summary>Lê um número; null = "não informado". Texto inválido elimina a linha.</summary>
    private static bool TryReadNumbers(
        List<string> cells,
        Dictionary<string, int> columns,
        int lineNumber,
        IssueLog skipped,
        out Dictionary<string, decimal?> values)
    {
        values = new Dictionary<string, decimal?>();
        foreach (string key in NumericKeys)
        {
            string cell = Cell(cells, columns, key);
            if (!TryParseNumber(cell, out decimal? parsed))
            {
                skipped.Add(lineNumber, $"valor inválido '{cell.Trim()}' na coluna '{key}'.");
                return false;
            }

            values[key] = parsed;
        }

        return true;
    }

    private static readonly string[] NumericKeys =
    {
        "kcal", "protein", "fat", "satfat", "carb", "fiber", "sodium",
        "cholesterol", "calcium", "iron", "potassium", "vitaminc"
    };

    /// <summary>
    /// Retorna false somente para texto não numérico. Marcadores de "não informado" retornam true com null.
    /// Negativos viram 0 (ruído analítico).
    /// </summary>
    internal static bool TryParseNumber(string? text, out decimal? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
            return true;

        string trimmed = text.Trim();
        if (trimmed is "NA" or "na" or "N/A" or "n/a" or "Tr" or "tr" or "TR" or "*" or "-" or "--")
            return true;

        // "1.234,5" -> "1234.5"; "12,5" -> "12.5"; "12.5" permanece; "<0,1" vira 0,1.
        string normalized = trimmed.TrimStart('<', '>', '~');
        if (normalized.Contains(',') && normalized.Contains('.'))
            normalized = normalized.Replace(".", string.Empty, StringComparison.Ordinal);
        normalized = normalized.Replace(',', '.');

        if (!decimal.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal parsed))
            return false;

        value = Math.Max(0m, parsed);
        return true;
    }

    private static List<HouseholdMeasure> ParseMeasures(string text, string foodName, int lineNumber, IssueLog warnings)
    {
        List<HouseholdMeasure> measures = new();
        if (string.IsNullOrWhiteSpace(text))
            return measures;

        foreach (string part in text.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int separator = part.LastIndexOf(':');
            string measureName = separator > 0 ? part[..separator].Trim() : string.Empty;

            if (separator <= 0
                || !TryParseNumber(part[(separator + 1)..], out decimal? grams)
                || grams is not > 0m
                || measureName.Length == 0)
            {
                warnings.Add(lineNumber, $"'{foodName}': medida caseira '{part}' ignorada (use nome:gramas, ex.: fatia:15).");
                continue;
            }

            if (measures.Any(m => string.Equals(m.Name, measureName, StringComparison.OrdinalIgnoreCase)))
            {
                warnings.Add(lineNumber, $"'{foodName}': medida '{measureName}' repetida, mantido o primeiro valor.");
                continue;
            }

            measures.Add(new HouseholdMeasure(measureName, grams.Value));
        }

        return measures;
    }

    private static string Cell(List<string> cells, Dictionary<string, int> columns, string key)
    {
        return columns.TryGetValue(key, out int index) && index < cells.Count ? cells[index] : string.Empty;
    }

    private static Dictionary<string, int> MapColumns(List<string> headers)
    {
        Dictionary<string, int> columns = new(StringComparer.Ordinal);
        for (int index = 0; index < headers.Count; index++)
        {
            string normalized = NormalizeHeader(headers[index]);
            if (HeaderAliases.TryGetValue(normalized, out string? key) && !columns.ContainsKey(key))
                columns[key] = index;
        }

        return columns;
    }

    private static string NormalizeHeader(string header)
    {
        string normalized = NutritionTextNormalizer.Normalize(header);
        return new string(normalized.Where(char.IsLetterOrDigit).ToArray());
    }

    private static char DetectDelimiter(string headerLine)
    {
        char[] candidates = { ';', '\t', ',' };
        return candidates.OrderByDescending(candidate => headerLine.Count(character => character == candidate)).First();
    }

    private static List<string> SplitLine(string line, char delimiter)
    {
        List<string> cells = new();
        StringBuilder current = new();
        bool inQuotes = false;

        for (int index = 0; index < line.Length; index++)
        {
            char character = line[index];

            if (character == '"')
            {
                if (inQuotes && index + 1 < line.Length && line[index + 1] == '"')
                {
                    current.Append('"');
                    index++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (character == delimiter && !inQuotes)
            {
                cells.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(character);
            }
        }

        cells.Add(current.ToString());
        return cells;
    }

    private static Dictionary<string, string> BuildAliases()
    {
        Dictionary<string, string> aliases = new(StringComparer.Ordinal);

        void Add(string key, params string[] names)
        {
            foreach (string name in names)
                aliases[name] = key;
        }

        Add("id", "id", "codigo", "code");
        Add("name", "nome", "alimento", "descricao", "description", "name", "food", "descricaodoalimento");
        Add("category", "categoria", "grupo", "category", "group");
        Add("kcal", "kcal", "energia", "energiakcal", "energykcal", "calorias", "valorenergetico");
        Add("protein", "proteina", "proteinag", "protein", "proteing", "proteinas");
        Add("fat", "lipidios", "lipidiosg", "lipideos", "lipidiostotais", "gordura", "gorduratotal", "gorduras", "fat", "fatg", "lipid", "lipidg");
        Add("satfat", "gordurasaturada", "gordurassaturadas", "saturadas", "saturados", "satfat", "saturated", "saturatedg", "gordurasaturadag", "acidosgraxossaturados");
        Add("carb", "carboidrato", "carboidratos", "carboidratog", "carboidratototal", "carb", "carbohydrate", "carbohydrateg");
        Add("fiber", "fibra", "fibras", "fibraalimentar", "fibraalimentartotal", "fiber", "fiberg", "fibrag");
        Add("sodium", "sodio", "sodiomg", "sodium", "sodiummg");
        Add("cholesterol", "colesterol", "colesterolmg", "cholesterol", "cholesterolmg");
        Add("calcium", "calcio", "calciomg", "calcium", "calciummg");
        Add("iron", "ferro", "ferromg", "iron", "ironmg");
        Add("potassium", "potassio", "potassiomg", "potassium", "potassiummg");
        Add("vitaminc", "vitaminac", "vitaminacmg", "vitaminc", "vitamincmg");
        Add("measures", "medidas", "medidascaseiras", "measures", "householdmeasures");

        return aliases;
    }

    /// <summary>Acumula problemas guardando só os primeiros para não inflar o relatório.</summary>
    private sealed class IssueLog
    {
        private readonly List<NutritionImportIssue> _items = new();

        public int Count { get; private set; }
        public IReadOnlyList<NutritionImportIssue> Items => _items;

        public void Add(int line, string message)
        {
            Count++;
            if (_items.Count < MaxListedIssues)
                _items.Add(new NutritionImportIssue(line, message));
        }
    }
}


