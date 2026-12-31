using System;
using System.Collections.Generic;
using System.Linq;
using AIBookstore.Application;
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

public class OutboundDbWriteTests
{
    // Issue #15
    [Fact]
    public void Writes_AddUpdateDelete_LogInsertUpdateDelete()
    {
        var sink = new CollectingSink();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["Logging:Mode"]="Low"}).Build();
        using var sp = new ServiceCollection().AddAppLogging(config, sink).AddOutboundLogging().BuildServiceProvider();
        using var conn = new SqliteConnection("Data Source=:memory:"); conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).AddInterceptors(sp.GetRequiredService<OutboundDbInterceptor>()).Options;
        using var db = new AppDbContext(options); 
        db.Database.EnsureCreated(); 
        sink.Events.Clear();
        
        // Add new story
        var story = new Story{Id=1,Title="SECRET-MARKER",AgeGroup="preschool"};
        db.Stories.Add(story);
        db.SaveChanges();
        
        // Update story
        story.Title = "Updated Title";
        db.SaveChanges();
        
        // Delete story
        db.Stories.Remove(story);
        db.SaveChanges();
        
        // Collect the events
        var outboundEvents = sink.Events
            .Where(e => e.Properties.TryGetValue("SourceContext", out var s) && s.ToString() == "\"AIBookstore.Outbound\"")
            .ToList();
        
        var operations = outboundEvents.Select(e => e.Properties["Operation"].ToString()).ToList();
        
        // Assert the list contains "INSERT", "UPDATE" and "DELETE"
        Assert.Contains("\"INSERT\"", operations);
        Assert.Contains("\"UPDATE\"", operations);
        Assert.Contains("\"DELETE\"", operations);
        
        // Assert no event's RenderMessage() contains "SECRET-MARKER"
        foreach (var evt in outboundEvents)
        {
            Assert.DoesNotContain("SECRET-MARKER", evt.RenderMessage());
        }
    }
}