using Microsoft.Extensions.Http;

namespace AIBookstore.Infrastructure.Logging;

// Adds the logging handler last, so it is innermost and each retry attempt is logged once.
public class OutboundLoggingFilter : IHttpMessageHandlerBuilderFilter
{
    private readonly IOutboundCallLogger _logger;

    public OutboundLoggingFilter(IOutboundCallLogger logger)
    {
        _logger = logger;
    }

    public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next) =>
        builder =>
        {
            next(builder);
            builder.AdditionalHandlers.Add(new OutboundHttpLoggingHandler(_logger));
        };
}
