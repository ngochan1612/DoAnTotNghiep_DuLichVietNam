using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using TourV.Application.Common;
using TourV.Infrastructure.Identity;

namespace TourV.Api.Infrastructure;

/// <summary>Turns AppException (and unexpected errors) into ProblemDetails with a Vietnamese title.</summary>
public sealed class AppExceptionHandler(IProblemDetailsService problems, ILogger<AppExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var problem = new ProblemDetails();
        if (exception is AppException app)
        {
            problem.Status = app.StatusCode;
            problem.Title = app.Message;
            problem.Extensions["code"] = app.Code;
            if (app.Errors is not null) problem.Extensions["errors"] = app.Errors;
        }
        else if (exception is OperationCanceledException && http.RequestAborted.IsCancellationRequested)
        {
            return true; // client went away, nothing to answer
        }
        else
        {
            logger.LogError(exception, "Unhandled error on {Method} {Path}", http.Request.Method, http.Request.Path);
            problem.Status = StatusCodes.Status500InternalServerError;
            problem.Title = Messages.UnexpectedError;
            problem.Extensions["code"] = "unexpected_error";
        }

        http.Response.StatusCode = problem.Status.Value;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem, Exception = exception });
    }
}

/// <summary>Runs the FluentValidation validator registered for each action argument, if any.</summary>
public sealed class ValidationFilter(IServiceProvider services) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var errors = new Dictionary<string, string[]>();
        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null) continue;
            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (services.GetService(validatorType) is not IValidator validator) continue;

            var result = await validator.ValidateAsync(new ValidationContext<object>(argument), context.HttpContext.RequestAborted);
            foreach (var group in result.Errors.GroupBy(e => ToCamelCase(e.PropertyName)))
                errors[group.Key] = group.Select(e => e.ErrorMessage).Distinct().ToArray();
        }

        if (errors.Count > 0) throw AppException.Validation(errors);
        await next();
    }

    private static string ToCamelCase(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}

public static class ClaimsPrincipalExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        user.GetUserIdOrNull() ?? throw AppException.Unauthorized("not_authenticated", Messages.NotAuthenticated);

    /// <summary>Null for guests (endpoints with [AllowAnonymous]).</summary>
    public static Guid? GetUserIdOrNull(this ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true && Guid.TryParse(user.FindFirstValue(TourVClaims.UserId), out var id) ? id : null;
}
