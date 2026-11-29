using NyangoPress.Web.Components.Pages.Pos;

namespace Microsoft.Extensions.DependencyInjection;

public static class PosModule
{
    /// <summary>Enregistre les services de la caisse. À remplacer par l'implémentation réelle plus tard.</summary>
    public static IServiceCollection AddPosModule(this IServiceCollection services)
    {
        services.AddScoped<IGarmentRecognizer, FakeGarmentRecognizer>();
        return services;
    }
}
