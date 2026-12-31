using System.IO;
using System.Text;
using AIBookstore.Infrastructure.Logging;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

[Collection("LoggingFailSafe")]
public class LoggingFailSafeTests
{
    public LoggingFailSafeTests()
    {
        LoggingFailSafe.Reset();
    }

    // Issue #13
    [Fact]
    public void Report_CalledManyTimes_WritesOneLinePerSource()
    {
        var stringBuilder = new StringBuilder();
        var stringWriter = new StringWriter(stringBuilder);
        LoggingFailSafe.Enable(stringWriter);

        // Call Report 1000 times with source "a" and once with source "b"
        for (int i = 0; i < 1000; i++)
        {
            LoggingFailSafe.Report("a", new InvalidOperationException("SECRET-MARKER"));
        }
        LoggingFailSafe.Report("b");

        string output = stringBuilder.ToString();
        var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                          .Where(l => !string.IsNullOrWhiteSpace(l))
                          .ToArray();

        // Should have exactly two non-empty lines
        Assert.Equal(2, lines.Length);

        // First line should contain "LOGGING FAILURE in a" and "InvalidOperationException"
        Assert.Contains("LOGGING FAILURE in a", lines[0]);
        Assert.Contains("InvalidOperationException", lines[0]);
        Assert.DoesNotContain("SECRET-MARKER", lines[0]);

        // Second line should contain "LOGGING FAILURE in b"
        Assert.Contains("LOGGING FAILURE in b", lines[1]);
        Assert.DoesNotContain("SECRET-MARKER", lines[1]);
    }

    // Issue #13
    [Fact]
    public void Report_WriterThrows_DoesNotThrow()
    {
        // Create a TextWriter that throws IOException on Write/WriteLine
        var throwingWriter = new ThrowingTextWriter();
        
        LoggingFailSafe.Enable(throwingWriter);
        
        // This should not throw despite the writer throwing
        var exception = Record.Exception(() => LoggingFailSafe.Report("a"));
        
        Assert.Null(exception);
    }

    private class ThrowingTextWriter : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value)
        {
            throw new IOException("Write failed");
        }

        public override void WriteLine()
        {
            throw new IOException("WriteLine failed");
        }

        public override void WriteLine(string? value)
        {
            throw new IOException("WriteLine failed");
        }
    }
}