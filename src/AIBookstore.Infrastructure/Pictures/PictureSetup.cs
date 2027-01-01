using AIBookstore.Application.Pictures;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AIBookstore.Infrastructure.Pictures;

public static class PictureSetup
{
    /// <summary>A singleton, so that the limit of concurrent decodes holds for the whole process.</summary>
    public static IServiceCollection AddPictureProcessing(this IServiceCollection services) =>
        services.AddSingleton<IPictureProcessor, SkiaPictureProcessor>();

    /// <summary>
    /// The encrypted picture store. A bad <c>Storage:LocalRoot</c> throws here, which stops the startup.
    /// Needs Data Protection, whose key ring must be persisted and backed up apart from the files.
    /// </summary>
    public static IServiceCollection AddStorage(
        this IServiceCollection services, IConfiguration config, string contentRoot, string? webRoot)
    {
        var provider = config["Storage:Provider"];
        if (!string.IsNullOrWhiteSpace(provider) && !provider.Equals("Local", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Storage:Provider: only Local is available.");

        var root = StorageRoot.Resolve(config["Storage:LocalRoot"], contentRoot, webRoot);
        services.AddSingleton<IStorageService>(new LocalFileStorageService(root));
        services.AddSingleton<IPictureStore>(sp => new EncryptedPictureStore(
            sp.GetRequiredService<IStorageService>(), sp.GetRequiredService<IDataProtectionProvider>(),
            sp.GetRequiredService<ILogger<EncryptedPictureStore>>()));
        return services;
    }
}
