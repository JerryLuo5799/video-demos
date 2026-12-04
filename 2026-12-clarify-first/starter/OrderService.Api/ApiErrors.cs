using OrderService.Domain;

namespace OrderService.Api;

/// <summary>Maps domain outcomes to HTTP: business rule violations are 409 with a stable error code.</summary>
public static class ApiErrors
{
    public static IResult Conflict(DomainError error) =>
        Results.Conflict(new ErrorResponse(error.Code, error.Message));

    /// <summary>Order found and command succeeded → 200; rule violated → 409; order not found → 404.</summary>
    public static IResult ToResult<T>((T? Value, DomainError? Error) outcome)
        where T : class =>
        outcome switch
        {
            ({ } value, _) => Results.Ok(value),
            (null, { } error) => Conflict(error),
            _ => Results.NotFound(),
        };
}

public sealed record ErrorResponse(string Code, string Message);
