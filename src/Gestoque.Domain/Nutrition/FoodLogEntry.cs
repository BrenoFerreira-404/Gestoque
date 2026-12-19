using Gestoque.Domain.Common;

namespace Gestoque.Domain.Nutrition;

/// <summary>
/// Registro do diário alimentar: um alimento consumido em um dia e refeição.
/// <para>
/// Guarda um "retrato" (snapshot) dos nutrientes no momento do registro. Assim o histórico não muda quando uma
/// tabela nutricional importada é substituída ou removida.
/// </para>
/// </summary>
public class FoodLogEntry : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }

    /// <summary>Dia do consumo (sem hora, para não depender de fuso horário).</summary>
    public DateOnly Date { get; set; }

    public MealType Meal { get; set; }
    public NutritionSource Source { get; set; }

    /// <summary>Identificador do alimento na tabela de origem (ex.: "taco-1").</summary>
    public string FoodId { get; set; } = string.Empty;

    public string FoodName { get; set; } = string.Empty;

    /// <summary>Número de medidas caseiras ou, sem medida, gramas.</summary>
    public decimal Quantity { get; set; }

    public string? MeasureName { get; set; }
    public decimal Grams { get; set; }

    /// <summary>Falso quando a tabela não traz macronutrientes para o alimento (totais subestimados).</summary>
    public bool HasMacronutrientData { get; set; } = true;

    // Nutrientes consumidos (snapshot). Colunas planas para permitir filtros e relatórios no banco.
    public decimal EnergyKcal { get; set; }
    public decimal ProteinG { get; set; }
    public decimal FatG { get; set; }
    public decimal SaturatedFatG { get; set; }
    public decimal CarbohydrateG { get; set; }
    public decimal FiberG { get; set; }
    public decimal SodiumMg { get; set; }
    public decimal CholesterolMg { get; set; }
    public decimal CalciumMg { get; set; }
    public decimal IronMg { get; set; }
    public decimal PotassiumMg { get; set; }
    public decimal VitaminCMg { get; set; }

    public NutrientProfile GetNutrients()
    {
        return new NutrientProfile(
            EnergyKcal, ProteinG, FatG, SaturatedFatG, CarbohydrateG, FiberG,
            SodiumMg, CholesterolMg, CalciumMg, IronMg, PotassiumMg, VitaminCMg);
    }

    public void SetNutrients(NutrientProfile nutrients)
    {
        EnergyKcal = nutrients.EnergyKcal;
        ProteinG = nutrients.ProteinG;
        FatG = nutrients.FatG;
        SaturatedFatG = nutrients.SaturatedFatG;
        CarbohydrateG = nutrients.CarbohydrateG;
        FiberG = nutrients.FiberG;
        SodiumMg = nutrients.SodiumMg;
        CholesterolMg = nutrients.CholesterolMg;
        CalciumMg = nutrients.CalciumMg;
        IronMg = nutrients.IronMg;
        PotassiumMg = nutrients.PotassiumMg;
        VitaminCMg = nutrients.VitaminCMg;
    }
}
