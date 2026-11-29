namespace NyangoPress.Api.Endpoints.Inventory;

/// <summary>
/// Traduit les erreurs des services Stocks / Fournisseurs en réponses HTTP propres (ProblemDetails) :
/// introuvable → 404, saisie invalide → 400, règle métier (stock insuffisant, statut...) → 409.
/// Toute autre erreur remonte normalement (500, journalisée par l'Api).
/// </summary>
internal static class ModuleErrors
{
    public static async Task<IResult> Run(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (KeyNotFoundException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (ArgumentException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }
}
