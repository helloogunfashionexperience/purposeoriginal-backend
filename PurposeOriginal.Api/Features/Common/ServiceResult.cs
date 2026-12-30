using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace PurposeOriginal.Api.Features.Common;

public enum ServiceErrorKind { Validation, NotFound, Conflict, Forbidden, Unauthorized, TooManyRequests, PayloadTooLarge, UnsupportedMediaType, ServiceUnavailable }

/// <summary>
/// Why a service call failed. Field names in <see cref="Errors"/> use the JSON (camelCase) names.
/// <see cref="Extensions"/> are extra ProblemDetails members, e.g. <c>code</c>, <c>state</c>, <c>opensAt</c>.
/// </summary>
public sealed record ServiceError(
    ServiceErrorKind Kind,
    string Title,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    IReadOnlyDictionary<string, object?>? Extensions = null)
{
    public static ServiceError Validation(string field, string message) =>
        new(ServiceErrorKind.Validation, "One or more fields are invalid.", new Dictionary<string, string[]> { [field] = [message] });

    public static ServiceError Validation(IReadOnlyDictionary<string, string[]> errors) =>
        new(ServiceErrorKind.Validation, "One or more fields are invalid.", errors);

    public static ServiceError NotFound(string what) => new(ServiceErrorKind.NotFound, $"{what} not found.");
    public static ServiceError Conflict(string message, IReadOnlyDictionary<string, object?>? extensions = null) =>
        new(ServiceErrorKind.Conflict, message, Extensions: extensions);
    public static ServiceError Forbidden(string message, IReadOnlyDictionary<string, object?>? extensions = null) =>
        new(ServiceErrorKind.Forbidden, message, Extensions: extensions);
    public static ServiceError Unauthorized(string message) => new(ServiceErrorKind.Unauthorized, message);
    public static ServiceError TooManyRequests(string message) => new(ServiceErrorKind.TooManyRequests, message);
    public static ServiceError PayloadTooLarge(string message) => new(ServiceErrorKind.PayloadTooLarge, message);
    public static ServiceError UnsupportedMediaType(string message) => new(ServiceErrorKind.UnsupportedMediaType, message);
    /// <summary>503: an outside service we depend on (e.g. Paystack) is unavailable; the caller can try again.</summary>
    public static ServiceError ServiceUnavailable(string message) => new(ServiceErrorKind.ServiceUnavailable, message);
}

/// <summary>A value or a <see cref="ServiceError"/>. Services return this instead of throwing for expected failures.</summary>
public readonly struct ServiceResult<T>
{
    private ServiceResult(T? value, ServiceError? error) { Value = value; Error = error; }

    public T? Value { get; }
    public ServiceError? Error { get; }
    public bool IsSuccess => Error is null;

    public static implicit operator ServiceResult<T>(T value) => new(value, null);
    public static implicit operator ServiceResult<T>(ServiceError error) => new(default, error);
}

/// <summary>Marker for results with no value.</summary>
public readonly record struct Success
{
    public static readonly Success Value = new();
}

/// <summary>One page of a list. <see cref="Page"/> starts at 1.</summary>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public static class ServiceResultExtensions
{
    /// <summary>Maps a service error to a ProblemDetails response.</summary>
    public static ActionResult ToProblem(this ControllerBase controller, ServiceError error)
    {
        if (error.Kind == ServiceErrorKind.Validation)
        {
            var modelState = new ModelStateDictionary();
            foreach (var (field, messages) in error.Errors ?? new Dictionary<string, string[]>())
                foreach (var message in messages)
                    modelState.AddModelError(field, message);
            return controller.ValidationProblem(title: error.Title, modelStateDictionary: modelState);
        }

        var status = error.Kind switch
        {
            ServiceErrorKind.NotFound => StatusCodes.Status404NotFound,
            ServiceErrorKind.Conflict => StatusCodes.Status409Conflict,
            ServiceErrorKind.Forbidden => StatusCodes.Status403Forbidden,
            ServiceErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
            ServiceErrorKind.TooManyRequests => StatusCodes.Status429TooManyRequests,
            ServiceErrorKind.PayloadTooLarge => StatusCodes.Status413PayloadTooLarge,
            ServiceErrorKind.UnsupportedMediaType => StatusCodes.Status415UnsupportedMediaType,
            ServiceErrorKind.ServiceUnavailable => StatusCodes.Status503ServiceUnavailable,
            _ => throw new ArgumentOutOfRangeException(nameof(error)),
        };

        var result = (ObjectResult)controller.Problem(title: error.Title, statusCode: status);
        if (error.Extensions is not null && result.Value is ProblemDetails problem)
            foreach (var (key, value) in error.Extensions)
                problem.Extensions[key] = value;
        return result;
    }
}
