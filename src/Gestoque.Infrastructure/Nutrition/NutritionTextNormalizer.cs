using System.Text;

namespace Gestoque.Infrastructure.Nutrition;

/// <summary>
/// Normalização de texto para busca: minúsculas e sem acentos. Mapa explícito (pt-BR) em vez de
/// <c>string.Normalize</c>, para não depender de ICU/globalização do ambiente de execução.
/// </summary>
internal static class NutritionTextNormalizer
{
    private const string Accented = "áàâãäéèêëíìîïóòôõöúùûüçñ";
    private const string Plain = "aaaaaeeeeiiiiooooouuuucn";

    // Grafias comuns que diferem do nome usado nas tabelas (ex.: a TACO escreve "mozarela").
    private static readonly (string From, string To)[] Synonyms =
    {
        ("mussarela", "mozarela"),
        ("mucarela", "mozarela"),
        ("muzzarela", "mozarela"),
        ("mozzarela", "mozarela"),
        ("mozarella", "mozarela"),
    };

    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        StringBuilder builder = new(text.Length);
        foreach (char character in text.Trim().ToLowerInvariant())
        {
            int index = Accented.IndexOf(character);
            builder.Append(index >= 0 ? Plain[index] : character);
        }

        return builder.ToString();
    }

    /// <summary>Normaliza e aplica sinônimos. Usado igualmente no índice e na consulta, para casarem.</summary>
    public static string NormalizeForSearch(string? text)
    {
        string normalized = Normalize(text);
        foreach ((string from, string to) in Synonyms)
            normalized = normalized.Replace(from, to, StringComparison.Ordinal);
        return normalized;
    }

    /// <summary>Normaliza o termo digitado e aplica sinônimos, retornando os tokens da busca.</summary>
    public static string[] TokenizeQuery(string? term)
    {
        string normalized = NormalizeForSearch(term);
        if (normalized.Length == 0)
            return Array.Empty<string>();

        return normalized.Split(
            new[] { ' ', ',', ';', '-', '/' },
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}

