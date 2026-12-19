namespace Gestoque.Domain.Nutrition;

/// <summary>
/// Conjunto de nutrientes. Em <see cref="FoodItem.Per100g"/> representa os valores por 100 g do alimento;
/// nos cálculos representa a quantidade total ingerida. Imutável e sem dependências externas.
/// </summary>
public readonly record struct NutrientProfile(
    decimal EnergyKcal,
    decimal ProteinG,
    decimal FatG,
    decimal SaturatedFatG,
    decimal CarbohydrateG,
    decimal FiberG,
    decimal SodiumMg,
    decimal CholesterolMg,
    decimal CalciumMg,
    decimal IronMg,
    decimal PotassiumMg,
    decimal VitaminCMg)
{
    // Fatores de Atwater usados para a distribuição calórica dos macronutrientes.
    private const decimal KcalPerGramProtein = 4m;
    private const decimal KcalPerGramCarbohydrate = 4m;
    private const decimal KcalPerGramFat = 9m;

    public static NutrientProfile Zero => default;

    /// <summary>Multiplica todos os nutrientes por <paramref name="factor"/> (ex.: gramas / 100).</summary>
    public NutrientProfile Scale(decimal factor)
    {
        return new NutrientProfile(
            EnergyKcal * factor,
            ProteinG * factor,
            FatG * factor,
            SaturatedFatG * factor,
            CarbohydrateG * factor,
            FiberG * factor,
            SodiumMg * factor,
            CholesterolMg * factor,
            CalciumMg * factor,
            IronMg * factor,
            PotassiumMg * factor,
            VitaminCMg * factor);
    }

    public static NutrientProfile operator +(NutrientProfile left, NutrientProfile right)
    {
        return new NutrientProfile(
            left.EnergyKcal + right.EnergyKcal,
            left.ProteinG + right.ProteinG,
            left.FatG + right.FatG,
            left.SaturatedFatG + right.SaturatedFatG,
            left.CarbohydrateG + right.CarbohydrateG,
            left.FiberG + right.FiberG,
            left.SodiumMg + right.SodiumMg,
            left.CholesterolMg + right.CholesterolMg,
            left.CalciumMg + right.CalciumMg,
            left.IronMg + right.IronMg,
            left.PotassiumMg + right.PotassiumMg,
            left.VitaminCMg + right.VitaminCMg);
    }

    public static NutrientProfile Sum(IEnumerable<NutrientProfile> profiles)
    {
        NutrientProfile total = Zero;
        foreach (NutrientProfile profile in profiles)
            total += profile;
        return total;
    }

    /// <summary>Arredonda todos os nutrientes (usar somente na apresentação, nunca entre somas).</summary>
    public NutrientProfile Round(int decimals)
    {
        return new NutrientProfile(
            Math.Round(EnergyKcal, decimals, MidpointRounding.AwayFromZero),
            Math.Round(ProteinG, decimals, MidpointRounding.AwayFromZero),
            Math.Round(FatG, decimals, MidpointRounding.AwayFromZero),
            Math.Round(SaturatedFatG, decimals, MidpointRounding.AwayFromZero),
            Math.Round(CarbohydrateG, decimals, MidpointRounding.AwayFromZero),
            Math.Round(FiberG, decimals, MidpointRounding.AwayFromZero),
            Math.Round(SodiumMg, decimals, MidpointRounding.AwayFromZero),
            Math.Round(CholesterolMg, decimals, MidpointRounding.AwayFromZero),
            Math.Round(CalciumMg, decimals, MidpointRounding.AwayFromZero),
            Math.Round(IronMg, decimals, MidpointRounding.AwayFromZero),
            Math.Round(PotassiumMg, decimals, MidpointRounding.AwayFromZero),
            Math.Round(VitaminCMg, decimals, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Distribuição percentual das calorias entre proteína, carboidrato e gordura
    /// (4/4/9 kcal por grama). Retorna zeros quando não há macronutrientes.
    /// </summary>
    public (decimal ProteinPercent, decimal CarbohydratePercent, decimal FatPercent) MacroEnergyDistribution()
    {
        decimal proteinKcal = ProteinG * KcalPerGramProtein;
        decimal carbohydrateKcal = CarbohydrateG * KcalPerGramCarbohydrate;
        decimal fatKcal = FatG * KcalPerGramFat;
        decimal total = proteinKcal + carbohydrateKcal + fatKcal;

        if (total <= 0m)
            return (0m, 0m, 0m);

        return (
            proteinKcal / total * 100m,
            carbohydrateKcal / total * 100m,
            fatKcal / total * 100m);
    }
}
