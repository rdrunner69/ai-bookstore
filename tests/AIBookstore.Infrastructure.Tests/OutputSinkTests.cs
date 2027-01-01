using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using AIBookstore.Infrastructure.Logging;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

public class OutputSinkTests
{
    // Issue #12
    [Fact]
    public void CreateOutputSink_FileEnabled_WritesJsonToPath()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(tempDir);
        
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:File:Enabled"] = "true",
                ["Logging:File:Path"] = Path.Combine(tempDir, "app-.log")
            })
            .Build();

        // Act
        var sink = LoggingSetup.CreateOutputSink(config);
        var logger = new LoggerConfiguration()
            .WriteTo.Sink(sink)
            .CreateLogger();
        
        logger.Information("hello-marker");
        logger.Dispose();
        
        if (sink is IDisposable disposable)
            disposable.Dispose();

        // Assert
        var files = Directory.GetFiles(tempDir);
        Assert.Single(files);
        var content = File.ReadAllText(files[0]);
        Assert.Contains("hello-marker", content);
        using var json = JsonDocument.Parse(content.Split('\n')[0]);
    }

    // Issue #12
    [Fact]
    public void CreateOutputSink_FileDisabled_CreatesNoFile()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(tempDir);
        
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:File:Enabled"] = "false",
                ["Logging:File:Path"] = Path.Combine(tempDir, "app-.log")
            })
            .Build();

        // Act
        var sink = LoggingSetup.CreateOutputSink(config);
        var logger = new LoggerConfiguration()
            .WriteTo.Sink(sink)
            .CreateLogger();
        
        logger.Information("hello-marker");
        logger.Dispose();
        
        if (sink is IDisposable disposable)
            disposable.Dispose();

        // Assert
        var files = Directory.GetFiles(tempDir);
        Assert.Empty(files);
    }
}