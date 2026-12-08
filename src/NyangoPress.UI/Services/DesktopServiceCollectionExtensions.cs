using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MudBlazor;
using MudBlazor.Services;
using NyangoPress.UI.Components.Pages.Pos;
using NyangoPress.UI.Localization;

namespace NyangoPress.UI.Services;

public static class DesktopServiceCollectionExtensions
{
    public static IServiceCollection AddNyangoPressUi(
        this IServiceCollection services,
        string apiBaseUrl = "http://localhost:5059")
    {
        services.AddMudServices(cfg =>
        {
            cfg.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomRight;
            cfg.SnackbarConfiguration.PreventDuplicates = true;
            cfg.SnackbarConfiguration.VisibleStateDuration = 3800;
        });

        services.AddPosModule();
        services.TryAddSingleton<IDesktopHostBridge, DefaultDesktopHostBridge>();
        services.TryAddSingleton<AuthSessionService>();
        services.TryAddSingleton<LanguageService>();
        services.TryAddSingleton<PosDraftService>();
        services.TryAddSingleton(_ => new HttpClient
        {
            BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/")
        });
        services.TryAddSingleton<ApiClient>();
        services.TryAddSingleton<SignalRService>();

        return services;
    }
}
