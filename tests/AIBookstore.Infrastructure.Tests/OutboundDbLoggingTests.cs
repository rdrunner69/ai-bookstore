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

public class OutboundDbLoggingTests
{
    // Issue #15
    [Fact]
    public void CountQuery_LowMode_LogsOneOutboundEvent()
    {
        var sink = new CollectingSink();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["Logging:Mode"]="Low"}).Build();
        using var sp = new ServiceCollection().AddAppLogging(config, sink).AddOutboundLogging().BuildServiceProvider();
        using var conn = new SqliteConnection("Data Source=:memory:"); conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).AddInterceptors(sp.GetRequiredService<OutboundDbInterceptor>()).Options;
        using var db = new AppDbContext(options); db.Database.EnsureCreated(); sink.Events.Clear();
        _ = db.Stories.Count();
        var outbound = sink.Events.Where(e => e.Properties.TryGetValue("SourceContext", out var s) && s.ToString() == "\"AIBookstore.Outbound\"").ToList();
        var only = Assert.Single(outbound);
        Assert.Equal("\"SELECT\"", only.Properties["Operation"].ToString());
        Assert.Equal("Success", only.Properties["Outcome"].ToString());
    }
}