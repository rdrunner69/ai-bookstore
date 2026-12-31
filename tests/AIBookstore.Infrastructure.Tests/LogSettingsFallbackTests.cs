using System;
using System.IO;
using System.Text;
using AIBookstore.Infrastructure.Logging;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

[CollectionDefinition("LoggingFailSafe", DisableParallelization = true)]
public class LoggingFailSafeCollection { }

[Collection("LoggingFailSafe")]
public class LogSettingsFallbackTests
{
    public LogSettingsFallbackTests()
    {
        LoggingFailSafe.Reset();
    }

    // Issue #13
    [Theory]
    [InlineData("yes", "14")]
    [InlineData("true", "0")]
    [InlineData("true", "abc")]
    public void CreateOutputSink_InvalidFileSetting_ReportsAndCreatesNoFile(string enabled, string retained)
    {
        // Arrange
        var newTempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(newTempDir);
        
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new[]
            {
                new KeyValuePair<string, string?>("Logging:File:Enabled", enabled),
                new KeyValuePair<string, string?>("Logging:File:Path", Path.Combine(newTempDir, "app-.log")),
                new KeyValuePair<string, string?>("Logging:File:RetainedFileCount", retained)
            })
            .Build();

        var stringBuilder = new StringBuilder();
        var stringWriter = new StringWriter(stringBuilder);
        LoggingFailSafe.Enable(stringWriter);

        // Act
        var sink = LoggingSetup.CreateOutputSink(config);
        
        // Log once through the sink
        var logger = new Serilog.LoggerConfiguration()
            .WriteTo.Sink(sink)
            .CreateLogger();
        
        logger.Information("test message");
        logger.Dispose();
        
        if (sink is IDisposable disposable)
            disposable.Dispose();

        // Assert
        // Check that directory has no files created
        var files = Directory.GetFiles(newTempDir);
        Assert.Empty(files);
        
        // Check that the writer contains "LOGGING FAILURE"
        var output = stringBuilder.ToString();
        Assert.Contains("LOGGING FAILURE", output);
    }

    // Issue #13
    [Fact]
    public void CreateOutputSink_PathBelowAFile_DoesNotThrow()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(tempDir);
        
        var filePath = Path.Combine(tempDir, "file.txt");
        File.WriteAllText(filePath, "test content");

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new[]
            {
                new KeyValuePair<string, string?>("Logging:File:Enabled", "true"),
                new KeyValuePair<string, string?>("Logging:File:Path", Path.Combine(filePath, "app-.log"))
            })
            .Build();

        // Act & Assert
        // This should not throw despite the path being below a file
        var exception = Record.Exception(() =>
        {
            var sink = LoggingSetup.CreateOutputSink(config);
            using (var logger = new Serilog.LoggerConfiguration().WriteTo.Sink(sink).CreateLogger())
                logger.Information("test message");
            (sink as IDisposable)?.Dispose();
        });
        Assert.Null(exception);
    }
}