using NyangoPress.Web.Components.Pages.Pos;

namespace Microsoft.Extensions.DependencyInjection;

public static class PosModule
{
    public static IServiceCollection AddPosModule(this IServiceCollection services)
    {
        services.AddScoped<IGarmentRecognizer, ApiGarmentRecognizer>();
        return services;
    }
}
