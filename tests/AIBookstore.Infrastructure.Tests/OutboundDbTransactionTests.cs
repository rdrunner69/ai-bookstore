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

public class OutboundDbTransactionTests
{
    // Issue #15
    [Fact]
    public void CommitAndRollback_EachLogOneEvent()
    {
        var sink = new CollectingSink();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["Logging:Mode"]="Low"}).Build();
        using var sp = new ServiceCollection().AddAppLogging(config, sink).AddOutboundLogging().BuildServiceProvider();
        using var conn = new SqliteConnection("Data Source=:memory:"); conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).AddInterceptors(sp.GetRequiredService<OutboundDbInterceptor>()).Options;
        using var db = new AppDbContext(options); 
        db.Database.EnsureCreated(); 
        sink.Events.Clear();
        
        // Test commit
        using (var t = db.Database.BeginTransaction())
        {
            t.Commit();
        }
        
        // Test rollback
        using (var t = db.Database.BeginTransaction())
        {
            t.Rollback();
        }

        var outbound = sink.Events.Where(e => e.Properties.TryGetValue("SourceContext", out var s) && s.ToString() == "\"AIBookstore.Outbound\"").ToList();
        Assert.Equal(2, outbound.Count);
        
        // Verify that we have exactly one COMMIT and one ROLLBACK event
        var commitEvent = outbound.FirstOrDefault(e => e.Properties.TryGetValue("Operation", out var op) && op.ToString() == "\"COMMIT\"");
        var rollbackEvent = outbound.FirstOrDefault(e => e.Properties.TryGetValue("Operation", out var op) && op.ToString() == "\"ROLLBACK\"");
        
        Assert.NotNull(commitEvent);
        Assert.NotNull(rollbackEvent);
        
        // Verify both have Success outcome
        Assert.Equal("Success", commitEvent.Properties["Outcome"].ToString());
        Assert.Equal("Success", rollbackEvent.Properties["Outcome"].ToString());
    }
}