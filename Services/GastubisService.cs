using System.Text.Json;
using Gastubis.Data;
using Gastubis.Models;
using Microsoft.EntityFrameworkCore;

namespace Gastubis.Services;

public class GastubisService
{
    private readonly IDbContextFactory<GastubisDbContext> _dbFactory;

    public GastubisService(IDbContextFactory<GastubisDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task EnsureInitializedAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await db.Database.EnsureCreatedAsync();

        // Ensure Savings tables exist even if gastubis.db was created in an earlier version
        await db.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS ""SavingsGoals"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_SavingsGoals"" PRIMARY KEY AUTOINCREMENT,
                ""Title"" TEXT NOT NULL,
                ""Category"" TEXT NOT NULL,
                ""Currency"" TEXT NOT NULL,
                ""TargetAmount"" TEXT NOT NULL,
                ""TargetDate"" TEXT NULL,
                ""SplitMode"" INTEGER NOT NULL,
                ""OwnerPersonId"" INTEGER NULL,
                ""LocationOrInstrument"" TEXT NOT NULL,
                ""AnnualYieldPercent"" TEXT NOT NULL,
                ""Notes"" TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS ""SavingsContributions"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_SavingsContributions"" PRIMARY KEY AUTOINCREMENT,
                ""SavingsGoalId"" INTEGER NOT NULL,
                ""PersonId"" INTEGER NULL,
                ""PersonName"" TEXT NOT NULL,
                ""Amount"" TEXT NOT NULL,
                ""Date"" TEXT NOT NULL,
                ""Note"" TEXT NOT NULL,
                CONSTRAINT ""FK_SavingsContributions_SavingsGoals_SavingsGoalId"" FOREIGN KEY (""SavingsGoalId"") REFERENCES ""SavingsGoals"" (""Id"") ON DELETE CASCADE
            );
        ");

        // Ensure IsRecurringMonthly and RecurringSourceId columns exist on Expenses table
        try
        {
            await db.Database.ExecuteSqlRawAsync(@"ALTER TABLE ""Expenses"" ADD COLUMN ""IsRecurringMonthly"" INTEGER NOT NULL DEFAULT 0;");
            await db.Database.ExecuteSqlRawAsync(@"ALTER TABLE ""Expenses"" ADD COLUMN ""RecurringSourceId"" INTEGER NULL;");
            // Mark Alquiler and Internet as recurring by default when upgrading existing DB
            await db.Database.ExecuteSqlRawAsync(@"UPDATE ""Expenses"" SET ""IsRecurringMonthly"" = 1 WHERE ""Title"" LIKE '%Alquiler%' OR ""Title"" LIKE '%Internet%';");
        }
        catch
        {
            // Columns already exist
        }

        // Ensure IsPaid column exists on Expenses table
        try
        {
            await db.Database.ExecuteSqlRawAsync(@"ALTER TABLE ""Expenses"" ADD COLUMN ""IsPaid"" INTEGER NOT NULL DEFAULT 0;");
            var firstOfThisMonthIso = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).ToString("yyyy-MM-dd");
            await db.Database.ExecuteSqlAsync($"UPDATE \"Expenses\" SET \"IsPaid\" = 1 WHERE \"Status\" = 0 AND \"Date\" < {firstOfThisMonthIso};");
        }
        catch
        {
            // Column already exists
        }

        // Ensure MonthlyPersonIncomes table exists for per-month salaries
        await db.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS ""MonthlyPersonIncomes"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_MonthlyPersonIncomes"" PRIMARY KEY AUTOINCREMENT,
                ""PersonId"" INTEGER NOT NULL,
                ""Year"" INTEGER NOT NULL,
                ""Month"" INTEGER NOT NULL,
                ""Income"" TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_MonthlyPersonIncomes_PersonId_Year_Month""
                ON ""MonthlyPersonIncomes"" (""PersonId"", ""Year"", ""Month"");
            CREATE TABLE IF NOT EXISTS ""SavedCategories"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_SavedCategories"" PRIMARY KEY AUTOINCREMENT,
                ""Name"" TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_SavedCategories_Name""
                ON ""SavedCategories"" (""Name"");
        ");

        // Backfill historical monthly incomes if upgrading an existing DB that already has People & Expenses
        if (await db.People.AnyAsync() && !await db.MonthlyPersonIncomes.AnyAsync())
        {
            var existingPeople = await db.People.ToListAsync();
            var existingExpenseMonths = await db.Expenses
                .Select(e => new { e.Date.Year, e.Date.Month })
                .Distinct()
                .ToListAsync();

            foreach (var ym in existingExpenseMonths)
            {
                foreach (var p in existingPeople)
                {
                    db.MonthlyPersonIncomes.Add(new MonthlyPersonIncome
                    {
                        PersonId = p.Id,
                        Year = ym.Year,
                        Month = ym.Month,
                        Income = p.MonthlyIncome
                    });
                }
            }

            if (existingExpenseMonths.Count > 0)
            {
                await db.SaveChangesAsync();
            }
        }

        if (!await db.People.AnyAsync())
        {
            var p1 = new PersonIncome
            {
                Name = "Mi Sueldo",
                MonthlyIncome = 1450000m,
                ColorHex = "#6366f1",
                IsActive = true
            };
            var p2 = new PersonIncome
            {
                Name = "Pareja",
                MonthlyIncome = 1050000m,
                ColorHex = "#ec4899",
                IsActive = true
            };
            db.People.AddRange(p1, p2);
            await db.SaveChangesAsync();

            var today = DateTime.Today;
            var firstDayCurrent = new DateTime(today.Year, today.Month, 1);

            db.MonthlyPersonIncomes.AddRange(
                new MonthlyPersonIncome { PersonId = p1.Id, Year = today.Year, Month = today.Month, Income = p1.MonthlyIncome },
                new MonthlyPersonIncome { PersonId = p2.Id, Year = today.Year, Month = today.Month, Income = p2.MonthlyIncome }
            );
            await db.SaveChangesAsync();

            var superExpense = new Expense
            {
                Title = "Compras del súper",
                Category = "Supermercado",
                Date = firstDayCurrent.AddDays(Math.Min(today.Day - 1, 5)),
                Status = ExpenseStatus.Paid,
                IsPaid = true,
                SplitMode = SplitMode.ProportionalToIncome,
                Notes = "Compra grande del mes en mayorista y supermercado",
                Items = new List<ExpenseItem>
                {
                    new() { Name = "Carnicería y Pollo", Amount = 48500m, Quantity = 1, Note = "Freezer para el mes" },
                    new() { Name = "Verdulería y Frutas", Amount = 22300m, Quantity = 1, Note = "Feria barrial" },
                    new() { Name = "Lácteos, Quesos y Fiambres", Amount = 31200m, Quantity = 1 },
                    new() { Name = "Artículos de Limpieza y Café", Amount = 27800m, Quantity = 1 }
                }
            };

            var alquilerExpense = new Expense
            {
                Title = "Alquiler y Expensas",
                Category = "Hogar",
                Date = firstDayCurrent.AddDays(2),
                BaseAmount = 520000m,
                Status = ExpenseStatus.Paid,
                IsPaid = false,
                SplitMode = SplitMode.ProportionalToIncome,
                IsRecurringMonthly = true,
                Notes = "Dividido proporcionalmente según cada ingreso"
            };

            var internetExpense = new Expense
            {
                Title = "Internet Fibra + Streaming",
                Category = "Servicios",
                Date = firstDayCurrent.AddDays(4),
                BaseAmount = 42000m,
                Status = ExpenseStatus.Paid,
                IsPaid = false,
                SplitMode = SplitMode.EqualParts,
                IsRecurringMonthly = true,
                Notes = "Dividido 50/50 en partes iguales",
                Items = new List<ExpenseItem>
                {
                    new() { Name = "Fibra Óptica 300MB", Amount = 28500m, Quantity = 1 },
                    new() { Name = "Spotify Duo + Netflix", Amount = 13500m, Quantity = 1 }
                }
            };

            var salidaExpense = new Expense
            {
                Title = "Salidas y Cena Fin de Semana",
                Category = "Ocio",
                Date = today,
                BaseAmount = 56000m,
                Status = ExpenseStatus.Paid,
                IsPaid = true,
                SplitMode = SplitMode.EqualParts,
                Notes = "Pizzería y helado"
            };

            var futuroService = new Expense
            {
                Title = "Service y Seguro Anual Auto",
                Category = "Vehículo",
                Date = firstDayCurrent.AddMonths(1).AddDays(9),
                BaseAmount = 185000m,
                Status = ExpenseStatus.ReservedFuture,
                SplitMode = SplitMode.ProportionalToIncome,
                Notes = "Reserva para el mes próximo",
                Items = new List<ExpenseItem>
                {
                    new() { Name = "Cambio de aceite y filtros", Amount = 95000m, Quantity = 1 },
                    new() { Name = "Cuota seguro automotor", Amount = 90000m, Quantity = 1 }
                }
            };

            var futuroVacaciones = new Expense
            {
                Title = "Reserva Escapada Vacaciones",
                Category = "Viajes",
                Date = firstDayCurrent.AddMonths(1).AddDays(19),
                BaseAmount = 320000m,
                Status = ExpenseStatus.ReservedFuture,
                SplitMode = SplitMode.ProportionalToIncome,
                Notes = "Seña cabaña y combustible"
            };

            db.Expenses.AddRange(superExpense, alquilerExpense, internetExpense, salidaExpense, futuroService, futuroVacaciones);
            await db.SaveChangesAsync();

            // Crear un Shoot histórico del mes anterior para mostrar cómo queda en el calendario
            var prevMonth = firstDayCurrent.AddMonths(-1);
            var sampleSnap = new ShootSnapshotData
            {
                Participants = new List<PersonShareSummary>
                {
                    new() { Name = "Mi Sueldo", ColorHex = "#6366f1", Income = 1400000m, IncomePercentage = 58.33m, AssignedExpense = 420000m },
                    new() { Name = "Pareja", ColorHex = "#ec4899", Income = 1000000m, IncomePercentage = 41.67m, AssignedExpense = 300000m }
                },
                Expenses = new List<ShootExpenseRecord>
                {
                    new() { Title = "Alquiler y Expensas", Category = "Hogar", Date = prevMonth.AddDays(2), Amount = 500000m, SplitDescription = "Equitativo (% Sueldo)", SubItemsCount = 0 },
                    new() { Title = "Compras del súper", Category = "Supermercado", Date = prevMonth.AddDays(8), Amount = 160000m, SplitDescription = "Equitativo (% Sueldo)", SubItemsCount = 5 },
                    new() { Title = "Servicios (Luz, Gas, Internet)", Category = "Servicios", Date = prevMonth.AddDays(12), Amount = 60000m, SplitDescription = "Partes Iguales (50/50)", SubItemsCount = 3 }
                }
            };

            db.MonthlyShoots.Add(new MonthlyShoot
            {
                Year = prevMonth.Year,
                Month = prevMonth.Month,
                Label = $"Cierre Mensual {prevMonth:MMMM yyyy}",
                CreatedAt = prevMonth.AddMonths(1).AddDays(-1),
                TotalPaid = 720000m,
                TotalReserved = 0m,
                TotalIncome = 2400000m,
                SnapshotJson = JsonSerializer.Serialize(sampleSnap)
            });

            var goalEmergencia = new SavingsGoal
            {
                Title = "Fondo de Emergencia e Imprevistos",
                Category = "🛟 Emergencia",
                Currency = "ARS",
                TargetAmount = 1500000m,
                TargetDate = DateTime.Today.AddMonths(6),
                SplitMode = SplitMode.ProportionalToIncome,
                LocationOrInstrument = "Billetera Remunerada / FCI",
                AnnualYieldPercent = 35m,
                Notes = "Colchón de tranquilidad compartido según % de sueldo",
                Contributions = new List<SavingsContribution>
                {
                    new() { PersonId = p1.Id, PersonName = p1.Name, Amount = 348000m, Date = DateTime.Today.AddDays(-10), Note = "Aporte inicial (58%)" },
                    new() { PersonId = p2.Id, PersonName = p2.Name, Amount = 252000m, Date = DateTime.Today.AddDays(-10), Note = "Aporte inicial (42%)" }
                }
            };

            var goalViaje = new SavingsGoal
            {
                Title = "Vacaciones Grandes / Viaje",
                Category = "✈️ Viajes",
                Currency = "USD",
                TargetAmount = 2000m,
                TargetDate = DateTime.Today.AddMonths(5),
                SplitMode = SplitMode.EqualParts,
                LocationOrInstrument = "Dólar MEP / Caja de Ahorro USD",
                AnnualYieldPercent = 0m,
                Notes = "Ahorro en dólares mitad y mitad (50/50)",
                Contributions = new List<SavingsContribution>
                {
                    new() { PersonId = p1.Id, PersonName = p1.Name, Amount = 450m, Date = DateTime.Today.AddDays(-5), Note = "Compra USD Octubre" },
                    new() { PersonId = p2.Id, PersonName = p2.Name, Amount = 450m, Date = DateTime.Today.AddDays(-5), Note = "Compra USD Octubre" }
                }
            };

            var goalPersonal = new SavingsGoal
            {
                Title = "Upgrade PC / Gusto Personal",
                Category = "💻 Personal",
                Currency = "ARS",
                TargetAmount = 850000m,
                TargetDate = DateTime.Today.AddMonths(4),
                SplitMode = SplitMode.Individual,
                OwnerPersonId = p1.Id,
                LocationOrInstrument = "FCI / Plazo Fijo",
                AnnualYieldPercent = 37m,
                Notes = "Objetivo 100% individual",
                Contributions = new List<SavingsContribution>
                {
                    new() { PersonId = p1.Id, PersonName = p1.Name, Amount = 320000m, Date = DateTime.Today.AddDays(-2), Note = "Separado del sueldo" }
                }
            };

            db.SavingsGoals.AddRange(goalEmergencia, goalViaje, goalPersonal);
            await db.SaveChangesAsync();
        }

        // Sync any previously used categories from Expenses into SavedCategories
        var existingCats = await db.SavedCategories.Select(c => c.Name).ToListAsync();
        var existingCatSet = new HashSet<string>(existingCats, StringComparer.OrdinalIgnoreCase);

        var usedExpenseCats = await db.Expenses
            .Select(e => e.Category)
            .Distinct()
            .ToListAsync();

        bool addedCategories = false;
        foreach (var cat in usedExpenseCats)
        {
            var trimmed = cat?.Trim();
            if (!string.IsNullOrWhiteSpace(trimmed) && existingCatSet.Add(trimmed))
            {
                db.SavedCategories.Add(new SavedCategory { Name = trimmed });
                addedCategories = true;
            }
        }

        if (existingCatSet.Count == 0)
        {
            foreach (var starter in new[] { "Supermercado", "Hogar", "Servicios", "Ocio", "Vehículo", "Viajes", "Salud", "General" })
            {
                db.SavedCategories.Add(new SavedCategory { Name = starter });
            }
            addedCategories = true;
        }

        if (addedCategories)
        {
            await db.SaveChangesAsync();
        }
    }

    public async Task<List<string>> GetSavedCategoriesAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.SavedCategories
            .OrderBy(c => c.Name)
            .Select(c => c.Name)
            .ToListAsync();
    }

    public async Task EnsureCategorySavedAsync(string? category)
    {
        var trimmed = category?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return;

        await using var db = await _dbFactory.CreateDbContextAsync();
        var allNames = await db.SavedCategories.Select(c => c.Name).ToListAsync();
        if (!allNames.Any(n => string.Equals(n, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            db.SavedCategories.Add(new SavedCategory { Name = trimmed });
            await db.SaveChangesAsync();
        }
    }

    public async Task<List<PersonIncome>> GetPeopleAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.People.OrderBy(p => p.Id).ToListAsync();
    }

    public async Task<MonthIncomeLoadResult> GetPeopleForMonthAsync(int year, int month)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var people = await db.People.OrderBy(p => p.Id).ToListAsync();
        var monthEntries = await db.MonthlyPersonIncomes
            .Where(m => m.Year == year && m.Month == month)
            .ToListAsync();

        var previousEntries = await db.MonthlyPersonIncomes
            .Where(m => m.Year < year || (m.Year == year && m.Month < month))
            .OrderByDescending(m => m.Year)
            .ThenByDescending(m => m.Month)
            .ToListAsync();

        var prevByPerson = new Dictionary<int, decimal>();
        foreach (var p in people)
        {
            var latestPrev = previousEntries.FirstOrDefault(m => m.PersonId == p.Id);
            prevByPerson[p.Id] = latestPrev != null ? latestPrev.Income : p.MonthlyIncome;
        }

        var resultPeople = new List<PersonIncome>();
        foreach (var p in people)
        {
            var entry = monthEntries.FirstOrDefault(m => m.PersonId == p.Id);
            resultPeople.Add(new PersonIncome
            {
                Id = p.Id,
                Name = p.Name,
                ColorHex = p.ColorHex,
                IsActive = p.IsActive,
                MonthlyIncome = entry != null ? entry.Income : 0m
            });
        }

        return new MonthIncomeLoadResult
        {
            People = resultPeople,
            HasConfiguredIncomes = monthEntries.Count > 0,
            PreviousMonthIncomes = prevByPerson
        };
    }

    public async Task SaveMonthlyIncomesAsync(int year, int month, Dictionary<int, decimal> incomesByPersonId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existingEntries = await db.MonthlyPersonIncomes
            .Where(m => m.Year == year && m.Month == month)
            .ToListAsync();
        var people = await db.People.ToListAsync();

        foreach (var kv in incomesByPersonId)
        {
            var incomeVal = Math.Max(0m, kv.Value);
            var existing = existingEntries.FirstOrDefault(m => m.PersonId == kv.Key);
            if (existing != null)
            {
                existing.Income = incomeVal;
            }
            else
            {
                db.MonthlyPersonIncomes.Add(new MonthlyPersonIncome
                {
                    PersonId = kv.Key,
                    Year = year,
                    Month = month,
                    Income = incomeVal
                });
            }

            var person = people.FirstOrDefault(p => p.Id == kv.Key);
            if (person != null)
            {
                person.MonthlyIncome = incomeVal;
            }
        }

        await db.SaveChangesAsync();
    }

    public async Task SavePersonForMonthAsync(PersonIncome person, int year, int month)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (person.Id == 0)
        {
            db.People.Add(person);
            await db.SaveChangesAsync();
        }
        else
        {
            var existingPerson = await db.People.FindAsync(person.Id);
            if (existingPerson != null)
            {
                existingPerson.Name = person.Name;
                existingPerson.ColorHex = person.ColorHex;
                existingPerson.IsActive = person.IsActive;
                existingPerson.MonthlyIncome = person.MonthlyIncome;
            }
        }

        var monthEntry = await db.MonthlyPersonIncomes
            .FirstOrDefaultAsync(m => m.PersonId == person.Id && m.Year == year && m.Month == month);

        if (monthEntry != null)
        {
            monthEntry.Income = Math.Max(0m, person.MonthlyIncome);
        }
        else
        {
            db.MonthlyPersonIncomes.Add(new MonthlyPersonIncome
            {
                PersonId = person.Id,
                Year = year,
                Month = month,
                Income = Math.Max(0m, person.MonthlyIncome)
            });
        }

        await db.SaveChangesAsync();
    }

    public async Task SavePersonAsync(PersonIncome person)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (person.Id == 0)
        {
            db.People.Add(person);
        }
        else
        {
            db.People.Update(person);
        }
        await db.SaveChangesAsync();
    }

    public async Task DeletePersonAsync(int personId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var monthlyRows = await db.MonthlyPersonIncomes
            .Where(m => m.PersonId == personId)
            .ToListAsync();
        if (monthlyRows.Count > 0)
        {
            db.MonthlyPersonIncomes.RemoveRange(monthlyRows);
        }

        var person = await db.People.FindAsync(personId);
        if (person != null)
        {
            db.People.Remove(person);
            await db.SaveChangesAsync();
        }
    }

    public async Task<List<Expense>> GetExpensesForMonthAsync(int year, int month)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var start = new DateTime(year, month, 1);
        var end = start.AddMonths(1);

        // Materializar gastos mensuales fijos que hayan iniciado en meses anteriores
        var recurringCandidates = await db.Expenses
            .Include(e => e.Items)
            .Where(e => e.IsRecurringMonthly && e.Date < start)
            .OrderByDescending(e => e.Date)
            .ToListAsync();

        if (recurringCandidates.Count > 0)
        {
            var existingInMonth = await db.Expenses
                .Where(e => e.Date >= start && e.Date < end)
                .ToListAsync();

            var groupedBySeries = recurringCandidates
                .GroupBy(e => e.RecurringSourceId ?? e.Id);

            bool addedAny = false;
            foreach (var series in groupedBySeries)
            {
                var rootId = series.Key;
                var latestTemplate = series.First();

                bool alreadyExists = existingInMonth.Any(e =>
                    e.Id == rootId ||
                    e.RecurringSourceId == rootId ||
                    string.Equals(e.Title, latestTemplate.Title, StringComparison.OrdinalIgnoreCase));

                if (!alreadyExists)
                {
                    int targetDay = Math.Min(latestTemplate.Date.Day, DateTime.DaysInMonth(year, month));
                    var clonedExpense = new Expense
                    {
                        Title = latestTemplate.Title,
                        Category = latestTemplate.Category,
                        Date = new DateTime(year, month, targetDay),
                        BaseAmount = latestTemplate.BaseAmount,
                        Status = ExpenseStatus.Paid,
                        IsPaid = false,
                        SplitMode = latestTemplate.SplitMode,
                        OwnerPersonId = latestTemplate.OwnerPersonId,
                        IsRecurringMonthly = true,
                        RecurringSourceId = rootId,
                        Notes = latestTemplate.Notes,
                        Items = latestTemplate.Items.Select(i => new ExpenseItem
                        {
                            Name = i.Name,
                            Amount = i.Amount,
                            Quantity = i.Quantity,
                            Note = i.Note,
                            CreatedAt = DateTime.Now
                        }).ToList()
                    };

                    db.Expenses.Add(clonedExpense);
                    existingInMonth.Add(clonedExpense);
                    addedAny = true;
                }
            }

            if (addedAny)
            {
                await db.SaveChangesAsync();
            }
        }

        return await db.Expenses
            .Include(e => e.Items.OrderBy(i => i.Id))
            .Where(e => e.Date >= start && e.Date < end)
            .OrderByDescending(e => e.IsRecurringMonthly)
            .ThenByDescending(e => e.Date)
            .ThenByDescending(e => e.Id)
            .ToListAsync();
    }

    public async Task<List<Expense>> GetAllReservedFutureExpensesAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.Expenses
            .Include(e => e.Items.OrderBy(i => i.Id))
            .Where(e => e.Status == ExpenseStatus.ReservedFuture)
            .OrderBy(e => e.Date)
            .ToListAsync();
    }

    public async Task<Expense?> GetExpenseByIdAsync(int id)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.Expenses
            .Include(e => e.Items.OrderBy(i => i.Id))
            .FirstOrDefaultAsync(e => e.Id == id);
    }

    public async Task<Expense> SaveExpenseAsync(Expense expense)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (expense.Id == 0)
        {
            db.Expenses.Add(expense);
        }
        else
        {
            var existing = await db.Expenses.FindAsync(expense.Id);
            if (existing != null)
            {
                existing.Title = expense.Title;
                existing.Category = expense.Category;
                existing.Date = expense.Date;
                existing.BaseAmount = expense.BaseAmount;
                existing.Status = expense.Status;
                existing.IsPaid = expense.IsPaid;
                existing.SplitMode = expense.SplitMode;
                existing.OwnerPersonId = expense.OwnerPersonId;
                existing.IsRecurringMonthly = expense.IsRecurringMonthly;
                existing.Notes = expense.Notes;
            }
        }
        await db.SaveChangesAsync();
        await EnsureCategorySavedAsync(expense.Category);
        return expense;
    }

    public async Task ToggleExpenseRecurringAsync(int expenseId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.Expenses.FindAsync(expenseId);
        if (existing != null)
        {
            bool newState = !existing.IsRecurringMonthly;
            existing.IsRecurringMonthly = newState;

            // Si se desmarca como mensual, desmarcar también la cadena origen para que no se regenere en meses futuros
            if (!newState)
            {
                var rootId = existing.RecurringSourceId ?? existing.Id;
                var related = await db.Expenses
                    .Where(e => e.Id == rootId || e.RecurringSourceId == rootId)
                    .ToListAsync();
                foreach (var rel in related)
                {
                    rel.IsRecurringMonthly = false;
                }
            }

            await db.SaveChangesAsync();
        }
    }

    public async Task DeleteExpenseAsync(int expenseId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.Expenses.FindAsync(expenseId);
        if (existing != null)
        {
            db.Expenses.Remove(existing);
            await db.SaveChangesAsync();
        }
    }

    public async Task ToggleExpenseStatusAsync(int expenseId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.Expenses.FindAsync(expenseId);
        if (existing != null)
        {
            if (existing.Status == ExpenseStatus.ReservedFuture)
            {
                existing.Status = ExpenseStatus.Paid;
                existing.IsPaid = true;
            }
            else
            {
                existing.Status = ExpenseStatus.ReservedFuture;
                existing.IsPaid = false;
            }
            await db.SaveChangesAsync();
        }
    }

    public async Task ToggleExpensePaidAsync(int expenseId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.Expenses.FindAsync(expenseId);
        if (existing != null)
        {
            existing.IsPaid = !existing.IsPaid;
            if (existing.IsPaid && existing.Status == ExpenseStatus.ReservedFuture)
            {
                existing.Status = ExpenseStatus.Paid;
            }
            await db.SaveChangesAsync();
        }
    }

    public async Task<ExpenseItem> AddExpenseItemAsync(int expenseId, ExpenseItem item)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        item.ExpenseId = expenseId;
        item.CreatedAt = DateTime.Now;
        db.ExpenseItems.Add(item);
        await db.SaveChangesAsync();
        return item;
    }

    public async Task UpdateExpenseItemAsync(ExpenseItem item)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.ExpenseItems.FindAsync(item.Id);
        if (existing != null)
        {
            existing.Name = item.Name;
            existing.Amount = item.Amount;
            existing.Quantity = Math.Max(1, item.Quantity);
            existing.Note = item.Note;
            await db.SaveChangesAsync();
        }
    }

    public async Task DeleteExpenseItemAsync(int itemId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.ExpenseItems.FindAsync(itemId);
        if (existing != null)
        {
            db.ExpenseItems.Remove(existing);
            await db.SaveChangesAsync();
        }
    }

    public async Task<List<MonthlyShoot>> GetShootsAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.MonthlyShoots
            .OrderByDescending(s => s.Year)
            .ThenByDescending(s => s.Month)
            .ThenByDescending(s => s.CreatedAt)
            .ToListAsync();
    }

    public async Task<MonthlyShoot> CreateMonthlyShootAsync(int year, int month, string label, bool includeReservedInSplit)
    {
        var monthIncomes = await GetPeopleForMonthAsync(year, month);
        var activePeople = monthIncomes.People.Where(p => p.IsActive).ToList();
        var expenses = await GetExpensesForMonthAsync(year, month);

        var summaries = CalculatePersonShares(activePeople, expenses, includeReservedInSplit);

        var snap = new ShootSnapshotData
        {
            Participants = summaries,
            Expenses = expenses.Select(e => new ShootExpenseRecord
            {
                Title = e.Title,
                Category = e.Category,
                Date = e.Date,
                Amount = e.TotalAmount,
                IsReserved = e.Status == ExpenseStatus.ReservedFuture,
                IsPaid = e.IsPaid,
                SubItemsCount = e.Items?.Count ?? 0,
                SplitDescription = GetSplitModeLabel(e.SplitMode, activePeople, e.OwnerPersonId)
            }).ToList()
        };

        var shoot = new MonthlyShoot
        {
            Year = year,
            Month = month,
            Label = string.IsNullOrWhiteSpace(label) ? $"Shoot {new DateTime(year, month, 1):MMMM yyyy}" : label.Trim(),
            CreatedAt = DateTime.Now,
            TotalPaid = expenses.Where(e => e.Status == ExpenseStatus.Paid).Sum(e => e.TotalAmount),
            TotalReserved = expenses.Where(e => e.Status == ExpenseStatus.ReservedFuture).Sum(e => e.TotalAmount),
            TotalIncome = activePeople.Sum(p => p.MonthlyIncome),
            SnapshotJson = JsonSerializer.Serialize(snap)
        };

        await using var db = await _dbFactory.CreateDbContextAsync();
        db.MonthlyShoots.Add(shoot);
        await db.SaveChangesAsync();
        return shoot;
    }

    public async Task DeleteShootAsync(int shootId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.MonthlyShoots.FindAsync(shootId);
        if (existing != null)
        {
            db.MonthlyShoots.Remove(existing);
            await db.SaveChangesAsync();
        }
    }

    public List<PersonShareSummary> CalculatePersonShares(
        List<PersonIncome> activePeople,
        List<Expense> expenses,
        bool includeReserved)
    {
        var totalIncome = activePeople.Sum(p => p.MonthlyIncome);
        var count = activePeople.Count;

        var filteredExpenses = includeReserved
            ? expenses
            : expenses.Where(e => e.Status == ExpenseStatus.Paid).ToList();

        var result = activePeople.Select(p => new PersonShareSummary
        {
            Name = p.Name,
            ColorHex = p.ColorHex,
            Income = p.MonthlyIncome,
            IncomePercentage = totalIncome > 0
                ? Math.Round((p.MonthlyIncome / totalIncome) * 100m, 2)
                : (count > 0 ? Math.Round(100m / count, 2) : 0m),
            AssignedExpense = 0m,
            PaidAssignedExpense = 0m,
            PendingAssignedExpense = 0m
        }).ToList();

        if (count == 0) return result;

        foreach (var exp in filteredExpenses)
        {
            var amount = exp.TotalAmount;
            if (exp.SplitMode == SplitMode.EqualParts)
            {
                var share = amount / count;
                foreach (var r in result)
                {
                    r.AssignedExpense += share;
                    if (exp.IsPaid) r.PaidAssignedExpense += share;
                    else r.PendingAssignedExpense += share;
                }
            }
            else if (exp.SplitMode == SplitMode.ProportionalToIncome)
            {
                if (totalIncome > 0)
                {
                    foreach (var r in result)
                    {
                        var share = amount * (r.Income / totalIncome);
                        r.AssignedExpense += share;
                        if (exp.IsPaid) r.PaidAssignedExpense += share;
                        else r.PendingAssignedExpense += share;
                    }
                }
                else
                {
                    var share = amount / count;
                    foreach (var r in result)
                    {
                        r.AssignedExpense += share;
                        if (exp.IsPaid) r.PaidAssignedExpense += share;
                        else r.PendingAssignedExpense += share;
                    }
                }
            }
            else if (exp.SplitMode == SplitMode.Individual)
            {
                var owner = activePeople.FirstOrDefault(p => p.Id == exp.OwnerPersonId) ?? activePeople.First();
                var target = result.FirstOrDefault(r => r.Name == owner.Name);
                if (target != null)
                {
                    target.AssignedExpense += amount;
                    if (exp.IsPaid) target.PaidAssignedExpense += amount;
                    else target.PendingAssignedExpense += amount;
                }
            }
        }

        return result;
    }

    public List<ExpensePersonSplit> CalculateSingleExpenseSplit(Expense expense, List<PersonIncome> activePeople)
    {
        return CalculateAmountSplit(expense.TotalAmount, expense.SplitMode, expense.OwnerPersonId, activePeople);
    }

    public List<ExpensePersonSplit> CalculateAmountSplit(
        decimal amount,
        SplitMode splitMode,
        int? ownerPersonId,
        List<PersonIncome> activePeople)
    {
        var list = new List<ExpensePersonSplit>();
        if (activePeople.Count == 0) return list;

        var totalIncome = activePeople.Sum(p => p.MonthlyIncome);
        var count = activePeople.Count;

        foreach (var p in activePeople)
        {
            decimal pct;
            decimal shareAmount;

            if (splitMode == SplitMode.EqualParts)
            {
                pct = Math.Round(100m / count, 1);
                shareAmount = amount / count;
            }
            else if (splitMode == SplitMode.ProportionalToIncome)
            {
                if (totalIncome > 0)
                {
                    pct = Math.Round((p.MonthlyIncome / totalIncome) * 100m, 1);
                    shareAmount = amount * (p.MonthlyIncome / totalIncome);
                }
                else
                {
                    pct = Math.Round(100m / count, 1);
                    shareAmount = amount / count;
                }
            }
            else
            {
                var ownerId = ownerPersonId ?? activePeople.First().Id;
                pct = p.Id == ownerId ? 100m : 0m;
                shareAmount = p.Id == ownerId ? amount : 0m;
            }

            list.Add(new ExpensePersonSplit
            {
                Name = p.Name,
                ColorHex = p.ColorHex,
                Percentage = pct,
                Amount = shareAmount
            });
        }

        return list;
    }

    public static string GetSplitModeLabel(SplitMode mode, List<PersonIncome> people, int? ownerId)
    {
        return mode switch
        {
            SplitMode.ProportionalToIncome => "Equitativo (% Sueldo)",
            SplitMode.EqualParts => "Partes Iguales (50/50)",
            SplitMode.Individual => $"Individual ({people.FirstOrDefault(p => p.Id == ownerId)?.Name ?? "1 persona"})",
            _ => "Equitativo"
        };
    }

    public async Task<List<SavingsGoal>> GetSavingsGoalsAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.SavingsGoals
            .Include(g => g.Contributions.OrderByDescending(c => c.Date).ThenByDescending(c => c.Id))
            .OrderBy(g => g.Id)
            .ToListAsync();
    }

    public async Task<SavingsGoal?> GetSavingsGoalByIdAsync(int id)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.SavingsGoals
            .Include(g => g.Contributions.OrderByDescending(c => c.Date).ThenByDescending(c => c.Id))
            .FirstOrDefaultAsync(g => g.Id == id);
    }

    public async Task<SavingsGoal> SaveSavingsGoalAsync(SavingsGoal goal)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (goal.Id == 0)
        {
            db.SavingsGoals.Add(goal);
        }
        else
        {
            var existing = await db.SavingsGoals.FindAsync(goal.Id);
            if (existing != null)
            {
                existing.Title = goal.Title;
                existing.Category = goal.Category;
                existing.Currency = goal.Currency;
                existing.TargetAmount = goal.TargetAmount;
                existing.TargetDate = goal.TargetDate;
                existing.SplitMode = goal.SplitMode;
                existing.OwnerPersonId = goal.OwnerPersonId;
                existing.LocationOrInstrument = goal.LocationOrInstrument;
                existing.AnnualYieldPercent = goal.AnnualYieldPercent;
                existing.Notes = goal.Notes;
            }
        }
        await db.SaveChangesAsync();
        return goal;
    }

    public async Task DeleteSavingsGoalAsync(int goalId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.SavingsGoals.FindAsync(goalId);
        if (existing != null)
        {
            db.SavingsGoals.Remove(existing);
            await db.SaveChangesAsync();
        }
    }

    public async Task AddSavingsContributionAsync(int goalId, SavingsContribution contribution)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        contribution.SavingsGoalId = goalId;
        db.SavingsContributions.Add(contribution);
        await db.SaveChangesAsync();
    }

    public async Task DeleteSavingsContributionAsync(int contributionId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.SavingsContributions.FindAsync(contributionId);
        if (existing != null)
        {
            db.SavingsContributions.Remove(existing);
            await db.SaveChangesAsync();
        }
    }

    public List<PersonSavingsSummary> CalculatePersonSavingsSummaries(
        List<PersonIncome> activePeople,
        List<SavingsGoal> goals)
    {
        var summaries = activePeople.Select(p => new PersonSavingsSummary
        {
            PersonId = p.Id,
            Name = p.Name,
            ColorHex = p.ColorHex,
            Income = p.MonthlyIncome
        }).ToList();

        foreach (var goal in goals)
        {
            var targetSplits = CalculateAmountSplit(goal.TargetAmount, goal.SplitMode, goal.OwnerPersonId, activePeople);
            foreach (var s in summaries)
            {
                var share = targetSplits.FirstOrDefault(x => x.Name == s.Name)?.Amount ?? 0m;
                var contributed = goal.Contributions
                    .Where(c => c.PersonId == s.PersonId || string.Equals(c.PersonName, s.Name, StringComparison.OrdinalIgnoreCase))
                    .Sum(c => c.Amount);

                if (goal.Currency == "USD")
                {
                    s.TotalTargetShareUsd += share;
                    s.TotalSavedUsd += Math.Max(0m, contributed);
                }
                else
                {
                    s.TotalTargetShareArs += share;
                    s.TotalSavedArs += Math.Max(0m, contributed);
                }
            }
        }

        return summaries;
    }
}
