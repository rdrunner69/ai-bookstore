using System;
using System.Collections.Generic;
using System.Linq;
using AIBookstore.Application.Logging;
using AIBookstore.Infrastructure;
using AIBookstore.Infrastructure.Logging;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

public class OutboundDbFailureTests
{
    // Issue #15: same setup but do NOT call EnsureCreated
    [Fact]
    public void FailedQuery_NoSchema_LogsFailureWithoutMessage()
    {
        var sink = new CollectingSink();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["Logging:Mode"]="Low"}).Build();
        using var sp = new ServiceCollection().AddAppLogging(config, sink).AddOutboundLogging().BuildServiceProvider();
        using var conn = new SqliteConnection("Data Source=:memory:"); conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).AddInterceptors(sp.GetRequiredService<OutboundDbInterceptor>()).Options;
        using var db = new AppDbContext(options);
        
        // Do NOT call EnsureCreated to cause a failure
        var ex = Record.Exception(() => db.Stories.Count());
        Assert.NotNull(ex);

        // Find the outbound log event
        var outboundEvents = sink.Events.Where(e => e.Properties.TryGetValue("SourceContext", out var s) && s.ToString() == "\"AIBookstore.Outbound\"").ToList();
        var onlyEvent = Assert.Single(outboundEvents);
        
        // Assert the event properties
        Assert.Equal(LogEventLevel.Error, onlyEvent.Level);
        Assert.Equal("Failure", onlyEvent.Properties["Outcome"].ToString());
        Assert.True(onlyEvent.Properties["ErrorType"].ToString().Contains("SqliteException"));
        
        // The message should not contain "no such table"
        Assert.DoesNotContain("no such table", onlyEvent.RenderMessage());
    }
}