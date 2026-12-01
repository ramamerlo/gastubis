using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Gastubis.Models;

public enum SplitMode
{
    ProportionalToIncome = 0, // Equitativo según % de sueldo
    EqualParts = 1,           // Partes iguales (50/50, etc.)
    Individual = 2            // 100% una sola persona
}

public enum ExpenseStatus
{
    Paid = 0,           // Gasto realizado / actual
    ReservedFuture = 1  // Gasto futuro reservado
}

public class PersonIncome
{
    public int Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Último ingreso conocido / valor de referencia.
    /// El ingreso efectivo de cada mes se guarda en MonthlyPersonIncome.
    /// </summary>
    public decimal MonthlyIncome { get; set; }

    public string ColorHex { get; set; } = "#6366f1";

    public bool IsActive { get; set; } = true;
}

public class MonthlyPersonIncome
{
    public int Id { get; set; }

    public int PersonId { get; set; }

    public int Year { get; set; }

    public int Month { get; set; }

    public decimal Income { get; set; }
}

public class SavedCategory
{
    public int Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;
}

public class MonthIncomeLoadResult
{
    public List<PersonIncome> People { get; set; } = new();
    public bool HasConfiguredIncomes { get; set; }
    public Dictionary<int, decimal> PreviousMonthIncomes { get; set; } = new();
}

public class Expense
{
    public int Id { get; set; }

    [Required]
    public string Title { get; set; } = string.Empty;

    public string Category { get; set; } = "General";

    public DateTime Date { get; set; } = DateTime.Today;

    /// <summary>
    /// Monto directo si no tiene sub-gastos cargados.
    /// Si tiene Items adentro, TotalAmount calcula automáticamente la suma de sus Items.
    /// </summary>
    public decimal BaseAmount { get; set; }

    public ExpenseStatus Status { get; set; } = ExpenseStatus.Paid;

    /// <summary>
    /// Tilde que indica si el gasto ya está pagado (true) o falta pagarlo durante el mes (false).
    /// </summary>
    public bool IsPaid { get; set; }

    public SplitMode SplitMode { get; set; } = SplitMode.ProportionalToIncome;

    /// <summary>
    /// Usado cuando SplitMode == Individual
    /// </summary>
    public int? OwnerPersonId { get; set; }

    /// <summary>
    /// Indica si es un gasto fijo mensual que se repite mes a mes (ej: Alquiler, Internet)
    /// </summary>
    public bool IsRecurringMonthly { get; set; }

    /// <summary>
    /// Id del gasto mensual origen para vincular repeticiones entre meses sin duplicarlas
    /// </summary>
    public int? RecurringSourceId { get; set; }

    public string Notes { get; set; } = string.Empty;

    public List<ExpenseItem> Items { get; set; } = new();

    [NotMapped]
    public decimal TotalAmount => Items != null && Items.Count > 0
        ? Items.Sum(i => i.Amount * i.Quantity)
        : BaseAmount;
}

public class ExpenseItem
{
    public int Id { get; set; }

    public int ExpenseId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public int Quantity { get; set; } = 1;

    public string Note { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class MonthlyShoot
{
    public int Id { get; set; }

    public int Year { get; set; }

    public int Month { get; set; }

    public string Label { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public decimal TotalPaid { get; set; }

    public decimal TotalReserved { get; set; }

    public decimal TotalIncome { get; set; }

    /// <summary>
    /// JSON con la foto exacta de los participantes, sueldos y gastos al momento del Shoot.
    /// </summary>
    public string SnapshotJson { get; set; } = string.Empty;
}

public class ShootSnapshotData
{
    public List<PersonShareSummary> Participants { get; set; } = new();
    public List<ShootExpenseRecord> Expenses { get; set; } = new();
}

public class PersonShareSummary
{
    public string Name { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#6366f1";
    public decimal Income { get; set; }
    public decimal IncomePercentage { get; set; }
    public decimal AssignedExpense { get; set; }
    public decimal PaidAssignedExpense { get; set; }
    public decimal PendingAssignedExpense { get; set; }
    public decimal RemainingSalary => Income - AssignedExpense;
}

public class ShootExpenseRecord
{
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public decimal Amount { get; set; }
    public string SplitDescription { get; set; } = string.Empty;
    public bool IsReserved { get; set; }
    public bool IsPaid { get; set; }
    public int SubItemsCount { get; set; }
}

public class ExpensePersonSplit
{
    public string Name { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#6366f1";
    public decimal Percentage { get; set; }
    public decimal Amount { get; set; }
}

public class SavingsGoal
{
    public int Id { get; set; }

    [Required]
    public string Title { get; set; } = string.Empty;

    public string Category { get; set; } = "Proyecto";

    /// <summary>
    /// "ARS" o "USD"
    /// </summary>
    public string Currency { get; set; } = "ARS";

    public decimal TargetAmount { get; set; }

    public DateTime? TargetDate { get; set; }

    public SplitMode SplitMode { get; set; } = SplitMode.ProportionalToIncome;

    public int? OwnerPersonId { get; set; }

    /// <summary>
    /// Dónde está guardado/invertido (ej. MercadoPago, FCI, Plazo Fijo, Dólar MEP, Efectivo)
    /// </summary>
    public string LocationOrInstrument { get; set; } = "Billetera / FCI";

    /// <summary>
    /// Rendimiento anual estimado (TNA %) opcional
    /// </summary>
    public decimal AnnualYieldPercent { get; set; }

    public string Notes { get; set; } = string.Empty;

    public List<SavingsContribution> Contributions { get; set; } = new();

    [NotMapped]
    public bool HasTarget => TargetAmount > 0;

    [NotMapped]
    public decimal CurrentAmount => Contributions != null
        ? Math.Max(0m, Contributions.Sum(c => c.Amount))
        : 0m;

    [NotMapped]
    public decimal ProgressPercentage => TargetAmount > 0
        ? Math.Min(100m, Math.Round((CurrentAmount / TargetAmount) * 100m, 1))
        : 0m;

    [NotMapped]
    public decimal RemainingToGoal => TargetAmount > 0 ? Math.Max(0m, TargetAmount - CurrentAmount) : 0m;

    [NotMapped]
    public int MonthsRemaining
    {
        get
        {
            if (!TargetDate.HasValue) return 0;
            var months = ((TargetDate.Value.Year - DateTime.Today.Year) * 12) + TargetDate.Value.Month - DateTime.Today.Month;
            return Math.Max(1, months);
        }
    }

    [NotMapped]
    public decimal SuggestedMonthlySaving => HasTarget && TargetDate.HasValue && RemainingToGoal > 0
        ? Math.Round(RemainingToGoal / MonthsRemaining, 0)
        : 0m;
}

public class SavingsContribution
{
    public int Id { get; set; }

    public int SavingsGoalId { get; set; }

    public int? PersonId { get; set; }

    public string PersonName { get; set; } = string.Empty;

    /// <summary>
    /// Positivo = Aporte / Depósito. Negativo = Retiro / Uso de fondos.
    /// </summary>
    public decimal Amount { get; set; }

    public DateTime Date { get; set; } = DateTime.Today;

    public string Note { get; set; } = string.Empty;
}

public class PersonSavingsSummary
{
    public int PersonId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#6366f1";
    public decimal Income { get; set; }
    public decimal TotalSavedArs { get; set; }
    public decimal TotalSavedUsd { get; set; }
    public decimal TotalTargetShareArs { get; set; }
    public decimal TotalTargetShareUsd { get; set; }
}
