using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AIBookstore.Infrastructure.Logging;

// Stub (#15): EF Core's default interface methods pass every result through unchanged.
public class OutboundDbInterceptor : IDbCommandInterceptor, IDbConnectionInterceptor, IDbTransactionInterceptor
{
    private readonly IOutboundCallLogger _logger;

    public OutboundDbInterceptor(IOutboundCallLogger logger)
    {
        _logger = logger;
    }
}
