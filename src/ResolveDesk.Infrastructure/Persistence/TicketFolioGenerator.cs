using Microsoft.EntityFrameworkCore;
using ResolveDesk.Application.Interfaces;

namespace ResolveDesk.Infrastructure.Persistence;

public sealed class TicketFolioGenerator : ITicketFolioGenerator
{
    private readonly ResolveDeskDbContext _dbContext;

    public TicketFolioGenerator(ResolveDeskDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<string> GenerateNextFolioAsync(int year, CancellationToken cancellationToken = default)
    {
        if (year < 2000 || year > 9999)
        {
            throw new ArgumentOutOfRangeException(nameof(year), year, "El año del folio debe estar entre 2000 y 9999.");
        }

        // Usamos ToListAsync() para evitar que EF Core envuelva INSERT ... RETURNING en una subconsulta.
        var sequences = await _dbContext.Database
            .SqlQuery<int>(
                $"""
                INSERT INTO ticket_folio_counters ("Year", "LastSequence")
                VALUES ({year}, 1)
                ON CONFLICT ("Year")
                DO UPDATE SET "LastSequence" = ticket_folio_counters."LastSequence" + 1
                RETURNING "LastSequence" AS "Value"
                """)
            .ToListAsync(cancellationToken);

        var sequence = sequences.Single();
        return $"TCK-{year}-{sequence:D4}";
    }
}
