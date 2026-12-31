namespace AIBookstore.Application.Logging;

public interface ILogService<T>
{
    void Trace(string messageTemplate, params object?[] args);
    void Debug(string messageTemplate, params object?[] args);
    void Info(string messageTemplate, params object?[] args);
    void Warning(string messageTemplate, params object?[] args);
    void Error(Exception? exception, string messageTemplate, params object?[] args);
}